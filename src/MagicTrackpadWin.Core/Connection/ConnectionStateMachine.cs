namespace MagicTrackpadWin.Core.Connection;

public enum ConnectionState
{
    /// <summary>停止中（アプリ終了・一時停止）。</summary>
    Stopped,

    /// <summary>デバイスを探している。</summary>
    Searching,

    /// <summary>HID を開いている。</summary>
    Opening,

    /// <summary>マルチタッチモードを有効にしている。</summary>
    Initializing,

    /// <summary>受信中。</summary>
    Active,

    /// <summary>Windows がスリープ中。</summary>
    Suspended,

    /// <summary>再試行の待ち時間中。</summary>
    WaitingRetry,
}

public abstract record ConnectionEvent
{
    public sealed record Start : ConnectionEvent;
    public sealed record Stop : ConnectionEvent;
    public sealed record DeviceFound(string Path, string Description) : ConnectionEvent;
    public sealed record DeviceNotFound : ConnectionEvent;
    public sealed record OpenSucceeded : ConnectionEvent;
    public sealed record OpenFailed(string Reason) : ConnectionEvent;
    public sealed record InitSucceeded : ConnectionEvent;
    public sealed record InitFailed(string Reason) : ConnectionEvent;
    public sealed record ReadFailed(string Reason) : ConnectionEvent;

    /// <summary>OS からのデバイス追加通知（Bluetooth 再接続など）。</summary>
    public sealed record DeviceArrived : ConnectionEvent;

    /// <summary>OS からのデバイス削除通知。</summary>
    public sealed record DeviceRemoved : ConnectionEvent;

    public sealed record SystemSuspending : ConnectionEvent;
    public sealed record SystemResumed : ConnectionEvent;

    /// <summary>マルチタッチモードが外れた（通常マウスとして動いている）と判断した。</summary>
    public sealed record ModeLost : ConnectionEvent;

    public sealed record RetryElapsed : ConnectionEvent;
    public sealed record ManualReconnect : ConnectionEvent;
}

public abstract record ConnectionCommand
{
    public sealed record Scan : ConnectionCommand;
    public sealed record Open(string Path) : ConnectionCommand;
    public sealed record EnableMultitouch : ConnectionCommand;
    public sealed record StartReading : ConnectionCommand;
    public sealed record Close : ConnectionCommand;
    public sealed record ScheduleRetry(TimeSpan Delay) : ConnectionCommand;
    public sealed record CancelRetry : ConnectionCommand;
}

public sealed record ConnectionPolicy(TimeSpan InitialRetry, TimeSpan MaxRetry, TimeSpan ResumeDelay, bool AutoReconnect)
{
    public static ConnectionPolicy Default { get; } = new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(2), true);
}

/// <summary>
/// Bluetooth 接続の状態遷移（副作用なし）。イベントを受けて次の状態と実行すべきコマンドを返す。
/// 実際の I/O は Platform の DeviceSupervisor がコマンドを実行して行う。
/// </summary>
public sealed class ConnectionStateMachine
{
    private bool _reading;

    public ConnectionStateMachine(ConnectionPolicy policy) => Policy = policy;

    public ConnectionPolicy Policy { get; set; }

    public ConnectionState State { get; private set; } = ConnectionState.Stopped;

    /// <summary>連続失敗回数（再試行間隔の計算に使う）。</summary>
    public int FailureCount { get; private set; }

    public string? DevicePath { get; private set; }

    public string? DeviceDescription { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>マルチタッチ有効化のフィーチャーレポートが成功したか。</summary>
    public bool MultitouchConfirmed { get; private set; }

    public event Action<ConnectionState, ConnectionState>? StateChanged;

    public IReadOnlyList<ConnectionCommand> Handle(ConnectionEvent e)
    {
        var before = State;
        var commands = new List<ConnectionCommand>();
        HandleCore(e, commands);
        if (before != State)
        {
            StateChanged?.Invoke(before, State);
        }

        return commands;
    }

    public TimeSpan CurrentBackoff()
    {
        int exponent = Math.Clamp(FailureCount - 1, 0, 16);
        double seconds = Policy.InitialRetry.TotalSeconds * Math.Pow(2, exponent);
        return TimeSpan.FromSeconds(Math.Min(seconds, Policy.MaxRetry.TotalSeconds));
    }

    private void HandleCore(ConnectionEvent e, List<ConnectionCommand> cmd)
    {
        if (e is ConnectionEvent.Stop)
        {
            CloseAll(cmd);
            cmd.Add(new ConnectionCommand.CancelRetry());
            State = ConnectionState.Stopped;
            return;
        }

        if (State == ConnectionState.Stopped)
        {
            if (e is ConnectionEvent.Start or ConnectionEvent.ManualReconnect)
            {
                FailureCount = 0;
                BeginScan(cmd);
            }

            return;
        }

        switch (e)
        {
            case ConnectionEvent.SystemSuspending:
                CloseAll(cmd);
                cmd.Add(new ConnectionCommand.CancelRetry());
                State = ConnectionState.Suspended;
                return;

            case ConnectionEvent.SystemResumed:
                // スリープ復帰。状態にかかわらず一度閉じ、少し待ってから開き直す。
                CloseAll(cmd);
                cmd.Add(new ConnectionCommand.CancelRetry());
                FailureCount = 0;
                State = ConnectionState.WaitingRetry;
                cmd.Add(new ConnectionCommand.ScheduleRetry(Policy.ResumeDelay));
                return;

            case ConnectionEvent.ManualReconnect:
                CloseAll(cmd);
                cmd.Add(new ConnectionCommand.CancelRetry());
                FailureCount = 0;
                BeginScan(cmd);
                return;
        }

        switch (State)
        {
            case ConnectionState.Suspended:
                // 復帰通知を待つ（復帰通知が来ない環境でも、デバイス追加通知で再開する）。
                if (e is ConnectionEvent.DeviceArrived)
                {
                    FailureCount = 0;
                    BeginScan(cmd);
                }

                break;

            case ConnectionState.Searching:
                if (e is ConnectionEvent.DeviceFound found)
                {
                    DevicePath = found.Path;
                    DeviceDescription = found.Description;
                    State = ConnectionState.Opening;
                    cmd.Add(new ConnectionCommand.Open(found.Path));
                }
                else if (e is ConnectionEvent.DeviceNotFound)
                {
                    LastError = "トラックパッドが見つかりません（電源・Bluetooth のペアリングを確認してください）。";
                    Fail(cmd);
                }
                else if (e is ConnectionEvent.DeviceArrived)
                {
                    BeginScan(cmd);
                }

                break;

            case ConnectionState.Opening:
                if (e is ConnectionEvent.OpenSucceeded)
                {
                    State = ConnectionState.Initializing;
                    cmd.Add(new ConnectionCommand.EnableMultitouch());
                }
                else if (e is ConnectionEvent.OpenFailed of)
                {
                    LastError = of.Reason;
                    CloseAll(cmd);
                    Fail(cmd);
                }
                else if (e is ConnectionEvent.DeviceRemoved)
                {
                    CloseAll(cmd);
                    Fail(cmd);
                }

                break;

            case ConnectionState.Initializing:
                if (e is ConnectionEvent.InitSucceeded or ConnectionEvent.InitFailed)
                {
                    if (e is ConnectionEvent.InitFailed f)
                    {
                        // 有効化に失敗しても、すでにマルチタッチで動いている可能性があるので受信は始める。
                        LastError = f.Reason;
                        MultitouchConfirmed = false;
                    }
                    else
                    {
                        MultitouchConfirmed = true;
                        LastError = null;
                    }

                    FailureCount = 0;
                    State = ConnectionState.Active;
                    if (!_reading)
                    {
                        _reading = true;
                        cmd.Add(new ConnectionCommand.StartReading());
                    }
                }
                else if (e is ConnectionEvent.ReadFailed or ConnectionEvent.DeviceRemoved)
                {
                    LastError = e is ConnectionEvent.ReadFailed rf ? rf.Reason : "デバイスが切断されました。";
                    CloseAll(cmd);
                    Fail(cmd, quick: true);
                }

                break;

            case ConnectionState.Active:
                if (e is ConnectionEvent.ReadFailed rf2)
                {
                    LastError = rf2.Reason;
                    CloseAll(cmd);
                    Fail(cmd, quick: true);
                }
                else if (e is ConnectionEvent.DeviceRemoved)
                {
                    LastError = "デバイスが切断されました（スリープまたは電源オフ）。";
                    CloseAll(cmd);
                    Fail(cmd, quick: true);
                }
                else if (e is ConnectionEvent.ModeLost)
                {
                    State = ConnectionState.Initializing;
                    cmd.Add(new ConnectionCommand.EnableMultitouch());
                }

                break;

            case ConnectionState.WaitingRetry:
                if (e is ConnectionEvent.RetryElapsed)
                {
                    BeginScan(cmd);
                }
                else if (e is ConnectionEvent.DeviceArrived)
                {
                    cmd.Add(new ConnectionCommand.CancelRetry());
                    FailureCount = 0;
                    BeginScan(cmd);
                }

                break;
        }
    }

    private void BeginScan(List<ConnectionCommand> cmd)
    {
        State = ConnectionState.Searching;
        cmd.Add(new ConnectionCommand.Scan());
    }

    private void CloseAll(List<ConnectionCommand> cmd)
    {
        if (State is ConnectionState.Opening or ConnectionState.Initializing or ConnectionState.Active || _reading)
        {
            cmd.Add(new ConnectionCommand.Close());
        }

        _reading = false;
        MultitouchConfirmed = false;
    }

    private void Fail(List<ConnectionCommand> cmd, bool quick = false)
    {
        FailureCount = quick ? 1 : FailureCount + 1;
        State = ConnectionState.WaitingRetry;
        if (Policy.AutoReconnect)
        {
            cmd.Add(new ConnectionCommand.ScheduleRetry(CurrentBackoff()));
        }
    }
}

/// <summary>
/// 定期タイマーの間隔が大きく空いたら「スリープから復帰した」とみなす。
/// モダンスタンバイ環境などで電源通知が来ない場合の保険。
/// </summary>
public sealed class SleepGapDetector
{
    private readonly TimeSpan _threshold;
    private DateTime? _last;

    public SleepGapDetector(TimeSpan threshold) => _threshold = threshold;

    public bool Observe(DateTime utcNow)
    {
        if (_last is null)
        {
            _last = utcNow;
            return false;
        }

        var gap = utcNow - _last.Value;
        _last = utcNow;
        return gap > _threshold;
    }
}

/// <summary>
/// 旧方式（HID 直接読み取り）で接続中に、PTP ドライバーの入口が後から現れていないかを確かめる時期を決める。
/// USB を挿した直後は PTP の入口が少し遅れて現れるため、先に見つかった旧方式の入口に固定されるのを防ぐ。
/// 入口の追加通知があればすぐ、それ以外は一定間隔で確かめる。どのスレッドから呼んでもよい。
/// </summary>
public sealed class PtpUpgradeChecker
{
    private readonly double _intervalMs;
    private readonly object _gate = new();
    private double _lastCheckMs = double.NegativeInfinity;
    private bool _requested;

    public PtpUpgradeChecker(TimeSpan interval) => _intervalMs = interval.TotalMilliseconds;

    /// <summary>入口の追加通知を受けた。次の判定ですぐ確かめる。</summary>
    public void RequestCheck()
    {
        lock (_gate)
        {
            _requested = true;
        }
    }

    /// <summary>
    /// 今確かめるべきなら true を返し、確かめた時刻を記録する。
    /// 旧方式で接続済みでないとき（PTP 接続中・未接続など）は常に false で、記録も消す。
    /// </summary>
    public bool ShouldCheck(bool activeOnHidDirect, double nowMs)
    {
        lock (_gate)
        {
            if (!activeOnHidDirect)
            {
                _requested = false;
                _lastCheckMs = double.NegativeInfinity;
                return false;
            }

            if (!_requested && nowMs - _lastCheckMs < _intervalMs)
            {
                return false;
            }

            _requested = false;
            _lastCheckMs = nowMs;
            return true;
        }
    }
}
