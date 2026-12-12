using System.Collections.Concurrent;
using System.ComponentModel;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Connection;
using MagicTrackpadWin.Core.Input;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Hid;

namespace MagicTrackpadWin.Platform.Devices;

/// <summary>タッチデータの受け取り方。</summary>
public enum TouchInputMethod
{
    /// <summary>未接続。</summary>
    None,

    /// <summary>PTP ドライバー経由（Raw Input, UsagePage 0x0D / Usage 0x05）。Windows 自身もジェスチャを処理する。</summary>
    PrecisionTouchpad,

    /// <summary>独自用途コレクション（COL02）の直接読み取り（旧方式。Linux 形式 0x31 のレポートが届く環境向け）。</summary>
    HidDirect,
}

/// <summary>診断表示用の接続状況スナップショット。</summary>
public sealed record DeviceStatus(
    ConnectionState State,
    TouchInputMethod InputMethod,
    string? DeviceDescription,
    string? ModelName,
    TrackpadLink Link,
    bool MultitouchConfirmed,
    string? LastError,
    long ReportsReceived,
    long TouchFrames,
    long IgnoredReports,
    DateTime? LastReportAt,
    string? LastRawHex,
    IReadOnlyList<string> Collections,
    IReadOnlyList<string> EnableAttempts,
    int ModeLostRecoveries);

/// <summary>
/// 接続の監視役。ConnectionStateMachine（Core）が決めたコマンドを専用スレッドで実行し、
/// 切断・再接続・スリープ復帰・マルチタッチ解除からの自動復旧を行う。
/// <para>
/// 入力の取り方は2通り。PTP ドライバーの入口（Raw Input）が見つかればそれを優先し、
/// なければ旧方式（独自用途コレクションを CreateFile で直接読み取る）を試す。
/// </para>
/// </summary>
public sealed class DeviceSupervisor : IDisposable
{
    private const string Category = "Connection";

    /// <summary>状態機械に渡す「パス」のうち、PTP（Raw Input）の入口を表す接頭辞。</summary>
    private const string PtpPathPrefix = "rawinput:";
    private readonly ILog _log;
    private readonly Func<double> _clock;
    private readonly Func<AppSettings> _settings;
    private readonly ConnectionStateMachine _machine;
    private readonly BlockingCollection<ConnectionEvent> _queue = new();
    private readonly Thread _thread;
    private readonly System.Threading.Timer _retryTimer;
    private readonly System.Threading.Timer _heartbeat;
    private readonly SleepGapDetector _sleepGap = new(TimeSpan.FromSeconds(10));
    private readonly PtpUpgradeChecker _ptpUpgrade = new(TimeSpan.FromSeconds(10));
    private readonly object _statusGate = new();
    private readonly PtpRawInputReceiver _ptp;
    private AppleTrackpadDevice? _device;
    private volatile PtpDeviceInfo? _ptpDevice;
    private volatile PtpFrameAssembler? _ptpAssembler;
    private volatile bool _ptpForwarding;
    private IReadOnlyList<HidDeviceInfo> _ptpSiblings = Array.Empty<HidDeviceInfo>();
    private IReadOnlyList<string> _collections = Array.Empty<string>();
    private string? _modelName;
    private TrackpadLink _link;
    private IReadOnlyList<string> _enableAttempts = Array.Empty<string>();
    private long _reports;
    private long _frames;
    private long _ignored;
    private DateTime? _lastReportAt;
    private double _lastTouchReportMs = double.NegativeInfinity;
    private double _lastNativeMouseMs = double.NegativeInfinity;
    private double _lastModeLostMs = double.NegativeInfinity;
    private int _modeLostRecoveries;
    private byte[]? _lastRaw;
    private bool _disposed;

    public DeviceSupervisor(ILog log, Func<double> clock, Func<AppSettings> settings)
    {
        _log = log;
        _clock = clock;
        _settings = settings;
        _machine = new ConnectionStateMachine(BuildPolicy());
        _machine.StateChanged += (from, to) =>
        {
            _log.Info(Category, $"接続状態: {Describe(from)} → {Describe(to)}");
            StateChanged?.Invoke(to);
        };
        _retryTimer = new System.Threading.Timer(_ => Post(new ConnectionEvent.RetryElapsed()), null, Timeout.Infinite, Timeout.Infinite);
        _heartbeat = new System.Threading.Timer(_ => OnHeartbeat(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
        _ptp = new PtpRawInputReceiver(log);
        _ptp.ReportReceived += OnPtpReport;
        _ptp.DeviceChanged += OnPtpDeviceChanged;
        _thread = new Thread(Run) { IsBackground = true, Name = "DeviceSupervisor" };
        _thread.Start();
    }

    /// <summary>解析済みのタッチフレーム（読み取りスレッドから呼ばれる）。</summary>
    public event Action<TouchFrame>? FrameReceived;

    public event Action<ConnectionState>? StateChanged;

    public ConnectionState State => _machine.State;

    /// <summary>今のタッチデータの受け取り方。</summary>
    public TouchInputMethod InputMethod =>
        _ptpDevice is not null ? TouchInputMethod.PrecisionTouchpad :
        _device is not null ? TouchInputMethod.HidDirect : TouchInputMethod.None;

    /// <summary>旧方式（HID 直接読み取り）で接続済みか。</summary>
    private bool IsActiveOnHidDirect =>
        _machine.State == ConnectionState.Active && _device is not null && _ptpDevice is null;

    public static string Describe(TouchInputMethod method) => method switch
    {
        TouchInputMethod.PrecisionTouchpad => "PTP ドライバー経由（Raw Input）",
        TouchInputMethod.HidDirect => "HID 直接読み取り（旧方式）",
        _ => "未接続",
    };

    public static string Describe(ConnectionState state) => state switch
    {
        ConnectionState.Stopped => "停止中",
        ConnectionState.Searching => "トラックパッドを検索中",
        ConnectionState.Opening => "接続中",
        ConnectionState.Initializing => "マルチタッチを初期化中",
        ConnectionState.Active => "接続済み",
        ConnectionState.Suspended => "スリープ中",
        ConnectionState.WaitingRetry => "再接続を待機中",
        _ => state.ToString(),
    };

    public void Start() => Post(new ConnectionEvent.Start());

    public void Stop() => Post(new ConnectionEvent.Stop());

    public void Reconnect() => Post(new ConnectionEvent.ManualReconnect());

    public void NotifySuspend() => Post(new ConnectionEvent.SystemSuspending());

    public void NotifyResume() => Post(new ConnectionEvent.SystemResumed());

    /// <summary>OS からのデバイス変化通知。対象のトラックパッドに関係するものだけ扱う。</summary>
    public void NotifyDeviceInterfaceChange(bool arrival, string devicePath)
    {
        var (vid, pid) = HidEnumerator.ParseIds(devicePath);
        if (!SupportedDevices.IsAppleTrackpad(vid, pid))
        {
            return;
        }

        _log.Debug(Category, $"デバイス{(arrival ? "追加" : "削除")}通知: {devicePath}");
        if (arrival)
        {
            Post(new ConnectionEvent.DeviceArrived());
        }
        else
        {
            string key = HidEnumerator.InstanceKeyOf(devicePath);
            if ((_device is { } d && string.Equals(key, d.Info.InstanceKey, StringComparison.OrdinalIgnoreCase)) ||
                (_ptpDevice is { } p && string.Equals(key, p.InstanceKey, StringComparison.OrdinalIgnoreCase)))
            {
                Post(new ConnectionEvent.DeviceRemoved());
            }
        }
    }

    /// <summary>トラックパッドが通常のマウス入力を出したことを通知する（Raw Input 監視から）。</summary>
    public void NotifyNativeMouseActivity() => Volatile.Write(ref _lastNativeMouseMs, _clock());

    public void ApplySettings()
    {
        _machine.Policy = BuildPolicy();
        Post(new ApplyDeviceSettingsRequest());
    }

    /// <summary>接続状態は変えずに、デバイスへの設定（クリックの感触）だけを送り直す要求。</summary>
    private sealed record ApplyDeviceSettingsRequest : ConnectionEvent;

    /// <summary>旧方式で接続中に、PTP の入口が現れていれば切り替える要求（監視スレッドで処理）。</summary>
    private sealed record PtpUpgradeRequest : ConnectionEvent;

    public DeviceStatus GetStatus()
    {
        lock (_statusGate)
        {
            return new DeviceStatus(
                _machine.State,
                InputMethod,
                _machine.DeviceDescription,
                _modelName,
                _link,
                _machine.MultitouchConfirmed,
                _machine.LastError,
                Interlocked.Read(ref _reports),
                Interlocked.Read(ref _frames),
                Interlocked.Read(ref _ignored),
                _lastReportAt,
                _lastRaw is null ? null : Convert.ToHexString(_lastRaw),
                _collections,
                _enableAttempts,
                _modeLostRecoveries);
        }
    }

    public void Post(ConnectionEvent e)
    {
        if (!_disposed && !_queue.IsAddingCompleted)
        {
            try
            {
                _queue.Add(e);
            }
            catch (InvalidOperationException)
            {
                // 終了処理中。
            }
        }
    }

    private ConnectionPolicy BuildPolicy()
    {
        var c = _settings().Connection;
        return new ConnectionPolicy(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(c.RetryMaxIntervalSec), TimeSpan.FromMilliseconds(c.ResumeDelayMs), c.AutoReconnect);
    }

    private void Run()
    {
        foreach (var e in _queue.GetConsumingEnumerable())
        {
            try
            {
                if (e is ApplyDeviceSettingsRequest)
                {
                    ApplyClickFeel();
                    continue;
                }

                if (e is PtpUpgradeRequest)
                {
                    TryUpgradeToPtp();
                    continue;
                }

                var commands = _machine.Handle(e);
                foreach (var c in commands)
                {
                    Execute(c);
                }
            }
            catch (Exception ex)
            {
                _log.Error(Category, $"接続処理（{e.GetType().Name}）で予期しないエラーが発生しました。", ex);
            }
        }
    }

    private void Execute(ConnectionCommand command)
    {
        switch (command)
        {
            case ConnectionCommand.Scan:
                Scan();
                break;
            case ConnectionCommand.Open open:
                OpenDevice(open.Path);
                break;
            case ConnectionCommand.EnableMultitouch:
                EnableMultitouch();
                break;
            case ConnectionCommand.StartReading:
                if (_ptpDevice is not null)
                {
                    _ptpForwarding = true;
                }

                _device?.StartReading();
                break;
            case ConnectionCommand.Close:
                CloseDevice();
                break;
            case ConnectionCommand.ScheduleRetry retry:
                _log.Debug(Category, $"{retry.Delay.TotalSeconds:0.#} 秒後に再試行します。");
                _retryTimer.Change(retry.Delay, Timeout.InfiniteTimeSpan);
                break;
            case ConnectionCommand.CancelRetry:
                _retryTimer.Change(Timeout.Infinite, Timeout.Infinite);
                break;
        }
    }

    private void Scan()
    {
        if (ScanPrecisionTouchpad())
        {
            return;
        }

        IReadOnlyList<HidDeviceInfo> collections;
        try
        {
            collections = HidEnumerator.EnumerateTrackpadCollections();
        }
        catch (Win32Exception ex)
        {
            _log.Error(Category, "HID デバイスの列挙に失敗しました。", ex);
            Post(new ConnectionEvent.DeviceNotFound());
            return;
        }

        lock (_statusGate)
        {
            _collections = collections.Select(c => c.Describe()).ToArray();
        }

        // Bluetooth 接続を優先し、読み取れるタッチ用コレクションを選ぶ。
        var candidate = collections
            .Where(SupportedDevices.IsTouchCollection)
            .Where(c => c.CanOpenForRead)
            .OrderBy(c => c.IsBluetooth ? 0 : 1)
            .ThenByDescending(c => c.InputReportLength)
            .FirstOrDefault();

        if (candidate is null)
        {
            if (collections.Count > 0)
            {
                _log.Warn(Category, "トラックパッドは見つかりましたが、タッチデータ用の入力口が読み取れません: " + string.Join(" / ", _collections));
            }

            Post(new ConnectionEvent.DeviceNotFound());
            return;
        }

        RememberDevice(candidate.ProductId, candidate.IsBluetooth);
        var desc = $"{SupportedDevices.ModelName(candidate.ProductId)}（{(candidate.IsBluetooth ? "Bluetooth" : "USB")}）";
        _log.Info(Category, $"トラックパッドを検出: {desc} / {candidate.Describe()}");
        Post(new ConnectionEvent.DeviceFound(candidate.Path, desc));
    }

    /// <summary>見つけたトラックパッドの機種とつながり方を、画面の表示用に覚える（切れたあとの知らせにも使う）。</summary>
    private void RememberDevice(int productId, bool bluetooth)
    {
        lock (_statusGate)
        {
            _modelName = SupportedDevices.ShortModelName(productId);
            _link = bluetooth ? TrackpadLink.Bluetooth : TrackpadLink.Usb;
        }
    }

    /// <summary>
    /// 旧方式（HID 直接読み取り）で接続中に PTP の入口が現れていたら、接続し直して PTP 経由に切り替える。
    /// 検索では PTP の入口が優先されるため、再接続すれば PTP 経由になる。
    /// </summary>
    private void TryUpgradeToPtp()
    {
        if (_machine.State != ConnectionState.Active || _device is null || _ptpDevice is not null || !_ptp.IsRegistered)
        {
            return;
        }

        var found = PtpRawInputReceiver.EnumerateTrackpads(_log);
        if (found.Count == 0)
        {
            return;
        }

        _log.Info(Category, $"PTP ドライバーの入口が見つかったため、旧方式（HID 直接読み取り）から切り替えます: {found[0].Description}");
        foreach (var c in _machine.Handle(new ConnectionEvent.ManualReconnect()))
        {
            Execute(c);
        }
    }

    /// <summary>PTP ドライバーの入口を探す。見つかれば DeviceFound を出して true。</summary>
    private bool ScanPrecisionTouchpad()
    {
        if (!_ptp.IsRegistered)
        {
            _log.Warn(Category, "Raw Input が使えないため、PTP ドライバー経由の受信は行いません: " + (_ptp.RegistrationError ?? "不明な理由"));
            return false;
        }

        var found = PtpRawInputReceiver.EnumerateTrackpads(_log);
        var candidate = found.OrderBy(p => p.IsBluetooth ? 0 : 1).FirstOrDefault();
        if (candidate is null)
        {
            return false;
        }

        IReadOnlyList<HidDeviceInfo> collections = Array.Empty<HidDeviceInfo>();
        try
        {
            collections = HidEnumerator.EnumerateTrackpadCollections();
        }
        catch (Win32Exception ex)
        {
            _log.Debug(Category, $"HID コレクションの一覧を取得できませんでした（表示用のみ）: {ex.Message}");
        }

        lock (_statusGate)
        {
            _collections = found.Select(p => $"PTP 入口（Raw Input）: {p.Description}")
                .Concat(collections.Select(c => c.Describe()))
                .ToArray();
        }

        RememberDevice(candidate.ProductId, candidate.IsBluetooth);
        var desc = $"{SupportedDevices.ModelName(candidate.ProductId)}（{(candidate.IsBluetooth ? "Bluetooth" : "USB")}・PTP ドライバー経由）";
        _log.Info(Category, $"トラックパッドを検出: {desc} / {candidate.Description}");
        Post(new ConnectionEvent.DeviceFound(PtpPathPrefix + candidate.Name, desc));
        return true;
    }

    private void OpenPrecisionTouchpad(string name)
    {
        var info = PtpRawInputReceiver.EnumerateTrackpads(_log)
            .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (info is null)
        {
            Post(new ConnectionEvent.OpenFailed("トラックパッドの PTP 入口が見つからなくなりました。"));
            return;
        }

        // クリックの感触のフィーチャーレポートは、同じ機器の HID コレクションへ送る。
        IReadOnlyList<HidDeviceInfo> siblings = Array.Empty<HidDeviceInfo>();
        try
        {
            var all = HidEnumerator.EnumerateTrackpadCollections();
            var same = all.Where(c => string.Equals(c.InstanceKey, info.InstanceKey, StringComparison.OrdinalIgnoreCase)).ToArray();
            siblings = same.Length > 0 ? same : all;
        }
        catch (Win32Exception ex)
        {
            _log.Debug(Category, $"HID コレクションを列挙できませんでした（クリックの感触の送信先なし）: {ex.Message}");
        }

        _ptpSiblings = siblings;
        _ptpAssembler = new PtpFrameAssembler(info.Geometry);
        _ptpForwarding = false;
        _ptpDevice = info;
        Interlocked.Exchange(ref _modeLostRecoveries, 0);
        Post(new ConnectionEvent.OpenSucceeded());
    }

    private void OpenDevice(string path)
    {
        CloseDevice();
        if (path.StartsWith(PtpPathPrefix, StringComparison.Ordinal))
        {
            OpenPrecisionTouchpad(path[PtpPathPrefix.Length..]);
            return;
        }

        try
        {
            var all = HidEnumerator.EnumerateTrackpadCollections();
            var info = all.FirstOrDefault(c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase));
            if (info is null)
            {
                Post(new ConnectionEvent.OpenFailed("デバイスが見つからなくなりました。"));
                return;
            }

            var siblings = all.Where(c => c.InstanceKey == info.InstanceKey).ToArray();
            var device = AppleTrackpadDevice.Open(info, siblings, _log);
            device.ReportReceived += OnReport;
            device.ReadFailed += ex => Post(new ConnectionEvent.ReadFailed($"読み取りが中断されました: {ex.Message}"));
            _device = device;
            Interlocked.Exchange(ref _modeLostRecoveries, 0);
            Post(new ConnectionEvent.OpenSucceeded());
        }
        catch (Win32Exception ex)
        {
            Post(new ConnectionEvent.OpenFailed(ex.Message));
        }
        catch (IOException ex)
        {
            Post(new ConnectionEvent.OpenFailed(ex.Message));
        }
    }

    private void EnableMultitouch()
    {
        if (_ptpDevice is not null)
        {
            // PTP ドライバーが Windows の Precision Touchpad としてマルチタッチを有効にしているため、要求は不要。
            lock (_statusGate)
            {
                _enableAttempts = ["PTP ドライバー経由のため不要（ドライバーが有効化済み）"];
            }

            ApplyClickFeel();
            Post(new ConnectionEvent.InitSucceeded());
            return;
        }

        if (_device is null)
        {
            Post(new ConnectionEvent.InitFailed("デバイスが開かれていません。"));
            return;
        }

        var result = _device.EnableMultitouch();
        lock (_statusGate)
        {
            _enableAttempts = result.Attempts;
        }

        ApplyClickFeel();
        Post(result.Success
            ? new ConnectionEvent.InitSucceeded()
            : new ConnectionEvent.InitFailed("マルチタッチ有効化の要求が受け付けられませんでした（他社ドライバーが制御している可能性があります）。"));
    }

    /// <summary>クリックの感触のレポートを送る。レポートが未設定（既定）なら何もしない。</summary>
    private void ApplyClickFeel()
    {
        var targets = _device?.Siblings ?? (_ptpDevice is not null ? _ptpSiblings : null);
        if (targets is null)
        {
            return;
        }

        var reports = Core.Actions.HapticReports.Build(_settings().ClickFeel);
        if (reports.Count == 0)
        {
            _log.Debug(Category, "クリックの感触: 送信するレポートが設定されていないため送りません。");
            return;
        }

        foreach (var r in AppleTrackpadDevice.SendFeatureReports(targets, reports))
        {
            _log.Info(Category, "クリックの感触: " + r);
        }
    }

    private void CloseDevice()
    {
        if (_ptpDevice is not null)
        {
            _ptpForwarding = false;
            _ptpDevice = null;
            _ptpAssembler = null;
            _ptpSiblings = Array.Empty<HidDeviceInfo>();
            _log.Debug(Category, "PTP 入口からの受信を止めました。");
        }

        var d = _device;
        _device = null;
        if (d is not null)
        {
            d.ReportReceived -= OnReport;
            d.Dispose();
            _log.Debug(Category, "デバイスを閉じました。");
        }
    }

    /// <summary>PTP レポートの受信（Raw Input の受信スレッドから呼ばれる）。</summary>
    private void OnPtpReport(PtpDeviceInfo source, PtpRawReport report, byte[] raw)
    {
        var active = _ptpDevice;
        var assembler = _ptpAssembler;
        if (!_ptpForwarding || active is null || assembler is null ||
            !string.Equals(active.Name, source.Name, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Interlocked.Increment(ref _reports);
        lock (_statusGate)
        {
            _lastRaw = raw;
            _lastReportAt = DateTime.Now;
        }

        if (_settings().Connection.LogRawReports)
        {
            _log.Write(LogLevel.Info, "Raw", Convert.ToHexString(raw));
        }

        double now = _clock();
        Volatile.Write(ref _lastTouchReportMs, now);
        if (assembler.TryAdd(report, now, out var frame) && frame is not null)
        {
            Interlocked.Increment(ref _frames);
            FrameReceived?.Invoke(frame);
        }
    }

    /// <summary>Raw Input のデバイス追加・取り外し通知（受信スレッドから呼ばれる）。</summary>
    private void OnPtpDeviceChanged(bool arrival, IntPtr handle)
    {
        if (arrival)
        {
            // 追加されたのが対応トラックパッドかは、再検索のときに確かめる。接続済みなら状態機械が無視する。
            Post(new ConnectionEvent.DeviceArrived());

            // 旧方式で接続済みのときは、PTP の入口が遅れて現れた可能性があるので、すぐ確かめる。
            _ptpUpgrade.RequestCheck();
            if (_ptpUpgrade.ShouldCheck(IsActiveOnHidDirect, _clock()))
            {
                Post(new PtpUpgradeRequest());
            }
        }
        else if (_ptpDevice is { } p && p.Handle == handle)
        {
            _log.Info(Category, "トラックパッドの PTP 入口が取り外されました。");
            Post(new ConnectionEvent.ReadFailed("トラックパッドが切断されました。"));
        }
    }

    private void OnReport(byte[] report)
    {
        Interlocked.Increment(ref _reports);
        var settings = _settings();
        lock (_statusGate)
        {
            _lastRaw = report;
            _lastReportAt = DateTime.Now;
        }

        if (settings.Connection.LogRawReports)
        {
            _log.Write(LogLevel.Info, "Raw", Convert.ToHexString(report));
        }

        double now = _clock();
        if (AppleTrackpadReportParser.TryParse(report, now, DeviceGeometry.MagicTrackpad2, out var frame, settings.Connection.ReportHeaderBytes) && frame is not null)
        {
            Interlocked.Increment(ref _frames);
            Volatile.Write(ref _lastTouchReportMs, now);
            FrameReceived?.Invoke(frame);
        }
        else
        {
            Interlocked.Increment(ref _ignored);
        }
    }

    private void OnHeartbeat()
    {
        if (_sleepGap.Observe(DateTime.UtcNow))
        {
            _log.Info(Category, "タイマーの間隔が大きく空いたため、スリープからの復帰とみなして再初期化します。");
            Post(new ConnectionEvent.SystemResumed());
            return;
        }

        double now = _clock();
        if (_ptpUpgrade.ShouldCheck(IsActiveOnHidDirect, now))
        {
            Post(new PtpUpgradeRequest());
        }

        // マルチタッチ解除の検出: デバイスが通常マウスとして動いているのにタッチレポートが来ない。
        var s = _settings().Connection;
        // PTP 経由ではドライバーがマルチタッチを管理しており、通常マウス入力は Windows 自身が出すため判定しない。
        if (s.ReenableOnModeLost && _machine.State == ConnectionState.Active && _ptpDevice is null &&
            now - Volatile.Read(ref _lastNativeMouseMs) < 2000 &&
            now - Volatile.Read(ref _lastTouchReportMs) > 2000 &&
            now - _lastModeLostMs > 10000 &&
            _modeLostRecoveries < 5)
        {
            _lastModeLostMs = now;
            Interlocked.Increment(ref _modeLostRecoveries);
            _log.Warn(Category, "デバイスが通常マウスとして動作しています。マルチタッチを有効にし直します。");
            Post(new ConnectionEvent.ModeLost());
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _log.Info(Category, $"受信の集計: レポート {Interlocked.Read(ref _reports)} 件 / タッチフレーム {Interlocked.Read(ref _frames)} 件 / 対象外 {Interlocked.Read(ref _ignored)} 件（受け取り方: {Describe(InputMethod)}）");
        Post(new ConnectionEvent.Stop());
        _queue.CompleteAdding();
        _thread.Join(TimeSpan.FromSeconds(3));
        _disposed = true;
        _retryTimer.Dispose();
        _heartbeat.Dispose();
        CloseDevice();
        _ptp.Dispose();
        _queue.Dispose();
    }
}
