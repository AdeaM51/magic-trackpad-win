using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Connection;
using MagicTrackpadWin.Core.Gestures;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Devices;
using MagicTrackpadWin.Platform.Engine;
using MagicTrackpadWin.Platform.Input;
using MagicTrackpadWin.Platform.SystemIntegration;
using MagicTrackpadWin.Platform.Zoom;
using Microsoft.Win32;

namespace MagicTrackpadWin.App;

/// <summary>保存先のパス。</summary>
public sealed class AppPaths
{
    public AppPaths()
    {
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        SettingsDirectory = Path.Combine(roaming, "MagicTrackpadWin");
        SettingsPath = Path.Combine(SettingsDirectory, "settings.json");
        DataDirectory = Path.Combine(local, "MagicTrackpadWin");
        LogDirectory = Path.Combine(DataDirectory, "logs");
    }

    public string SettingsDirectory { get; }
    public string SettingsPath { get; }
    public string DataDirectory { get; }
    public string LogDirectory { get; }
}

/// <summary>
/// 各層の組み立て役（依存関係の配線はすべてここ）。
/// 入力取得（DeviceSupervisor）→ ジェスチャ認識（GestureEngine, EngineHost）→ 入力送出（ActionRouter, SendInputInjector, ズーム方式）。
/// </summary>
public sealed class AppHost : IDisposable
{
    private const string Category = "App";
    private readonly FileLog _fileLog;
    private readonly ScreenMagnificationBackend _screenZoom;
    private readonly TouchPinchBackend _touchPinch;
    private readonly TouchScrollBackend _touchScroll;
    private readonly PointerHold _pointerHold;
    private readonly SystemMessageWindow _messageWindow;
    private readonly SettingsHistory _history = new();
    private readonly GestureNarrator _narrator = new();
    private volatile string? _lastGesture;
    private long _gestureVersion;
    private volatile AppSettings _settings;
    private volatile bool _sharingWithWindows;
    private volatile WindowsTouchpadState _windows;
    private readonly System.Threading.Timer _windowsWatch;
    private readonly object _coordinationLock = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _gestureCounts = new();
    private readonly AppStatusTracker _statusTracker = new();
    private bool _disposed;

    public AppHost()
    {
        Paths = new AppPaths();
        Memory = new MemoryLog(2000);
        _fileLog = new FileLog(Paths.LogDirectory);
        Log = new CompositeLog(Memory, _fileLog);

        Store = new SettingsStore(Paths.SettingsPath, Log);
        var loaded = Store.Load();
        _settings = loaded.Settings;
        StartupMessages = loaded.Messages;
        Log.MinimumLevel = ToLogLevel(_settings.General.LogLevel);
        Log.Info(Category, $"起動しました（バージョン {typeof(AppHost).Assembly.GetName().Version}）。設定: {Paths.SettingsPath}");
        foreach (var m in loaded.Messages)
        {
            Log.Info("Settings", m);
        }

        Injector = new SendInputInjector(Log);
        // Windows と役割分担している間は、本アプリが出すポインタ移動・ボタンは 3本指ドラッグだけなので常に出す。
        Ownership = new PointerOwnershipMonitor(() => _sharingWithWindows ? PointerOwnership.App : _settings.General.PointerOwnership);
        _screenZoom = new ScreenMagnificationBackend(Log);
        _touchPinch = new TouchPinchBackend(Log);
        _touchScroll = new TouchScrollBackend(Log);
        _pointerHold = new PointerHold(Log);
        var zooms = new ZoomBackendProvider(StandardZoomBackends.Create(Injector).Append(_screenZoom).Append(_touchPinch));
        // Windows のタッチパッド設定は読むだけ。オンの操作は Windows、オフの操作は本アプリが処理する。
        _windows = WindowsTouchpadSettings.Read();
        // 接続前は受け取り方が未定なので、PTP 以外として実効設定を作る（接続済みになったら作り直す）。
        var initial = GestureCoordination.Apply(_settings, precisionTouchpad: false, _windows);
        Router = new ActionRouter(Injector, zooms, new ForegroundProcessProvider(), Ownership, initial, () => MonotonicClock.NowMs, Log, _touchScroll, new CursorProcessProvider(), _pointerHold);
        Router.GestureObserved += RecordGesture;
        Engine = new GestureEngine(Router, initial);
        EngineHost = new EngineHost(Engine, Router, Log);

        Supervisor = new DeviceSupervisor(Log, () => MonotonicClock.NowMs, () => _settings);
        Supervisor.FrameReceived += EngineHost.Enqueue;
        Supervisor.StateChanged += state =>
        {
            if (state != ConnectionState.Active)
            {
                // 切断時に押しっぱなしのボタンなどが残らないようにする。
                EngineHost.Invoke(EngineHost.ResetGestures);
            }
            else
            {
                // 入力の受け取り方（PTP / 旧方式）が決まったので、Windows との役割分担を反映する。
                RefreshCoordination(force: false);
            }
        };

        _messageWindow = new SystemMessageWindow(Log);
        _messageWindow.DeviceInterfaceChanged += Supervisor.NotifyDeviceInterfaceChange;
        _messageWindow.OtherMouseMoved += _pointerHold.Yield;
        _messageWindow.TrackpadMouseActivity += () =>
        {
            Ownership.ReportNativeMouseActivity();
            Supervisor.NotifyNativeMouseActivity();
        };
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        EngineHost.Paused = !_settings.General.Enabled;

        // Windows の設定画面で変えられたら、数秒以内に担当を切り替える（レジストリを読むだけ）。
        _windowsWatch = new System.Threading.Timer(_ => CheckWindowsSettings(), null, WindowsWatchIntervalMs, WindowsWatchIntervalMs);
    }

    private const int WindowsWatchIntervalMs = 3000;

    public AppPaths Paths { get; }
    public CompositeLog Log { get; }
    public MemoryLog Memory { get; }
    public SettingsStore Store { get; }
    public IReadOnlyList<string> StartupMessages { get; }
    public SendInputInjector Injector { get; }
    public PointerOwnershipMonitor Ownership { get; }
    public ActionRouter Router { get; }
    public GestureEngine Engine { get; }
    public EngineHost EngineHost { get; }
    public DeviceSupervisor Supervisor { get; }

    /// <summary>認識したジェスチャの履歴（「診断とログ」に出す）。</summary>
    public RingBuffer<GestureHistoryEntry> GestureHistory { get; } = new(200);

    /// <summary>最後に認識したジェスチャの名前。まだなければ null。</summary>
    public string? LastGesture => _lastGesture;

    /// <summary>ジェスチャを認識するたびに増える番号。</summary>
    public long GestureVersion => Interlocked.Read(ref _gestureVersion);

    public AppSettings Settings => _settings;

    /// <summary>設定か一時停止の状態が変わった（変更を頼んだスレッド = UI スレッドで起こる）。</summary>
    public event Action? SettingsChanged;

    /// <summary>「元に戻す」で戻せる変更があるか。</summary>
    public bool CanUndo => _history.CanUndo;

    /// <summary>Windows とジェスチャを役割分担しているか（PTP 接続中）。</summary>
    public bool SharingWithWindows => _sharingWithWindows;

    /// <summary>最後に読んだ Windows のタッチパッド設定。</summary>
    public WindowsTouchpadState WindowsTouchpad => _windows;

    /// <summary>Windows のタッチパッド設定を読み直し、変わっていれば担当を切り替える。</summary>
    public void CheckWindowsSettings()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            var now = WindowsTouchpadSettings.Read();
            if (now.SameAs(_windows))
            {
                return;
            }

            _windows = now;
            Log.Info(Category, "Windows のタッチパッド設定の変更を検知しました。");
            RefreshCoordination(force: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ObjectDisposedException)
        {
            Log.Warn(Category, "Windows のタッチパッド設定を読み直せませんでした。", ex);
        }
    }

    public bool Paused => EngineHost.Paused;

    /// <summary>利用者に見せる状態（トレイの絵・メニュー・画面で共通）。</summary>
    public AppStatus Status { get; private set; } = AppStatus.Starting;

    /// <summary>接続の様子を読んで、利用者に見せる状態を決め直す（UI スレッドから1秒ごとに呼ぶ）。</summary>
    public AppStatus RefreshStatus()
    {
        var s = Supervisor.GetStatus();
        Status = _statusTracker.Update(new AppStatusInput(
            s.State, Paused, s.ModelName, s.Link, s.TouchFrames, Ownership.NativeMouseRecentlyActive, _settings.Connection.AutoReconnect, MonotonicClock.NowMs));
        return Status;
    }

    public void Start()
    {
        RegisterStartupIfMissing();
        Supervisor.Start();
    }

    private static string ExePath => Environment.ProcessPath ?? Application.ExecutablePath;

    /// <summary>
    /// 自動起動がオンなのに Windows に登録されていなければ、登録し直す。
    /// 登録は設定を変えたときに行うため、設定ファイルを別の PC に写しただけ・exe の置き場所を変えただけでは登録されない。
    /// </summary>
    private void RegisterStartupIfMissing()
    {
        try
        {
            if (StartupEntry.NeedsRegistration(_settings.General.StartWithWindows, StartupRegistration.Read(), File.Exists))
            {
                StartupRegistration.Set(true, ExePath);
                Log.Info(Category, "自動起動がオンなのに Windows に登録されていなかったため、登録し直しました。");
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Warn(Category, "自動起動の登録を確かめられませんでした。", ex);
        }
    }

    /// <summary>
    /// 設定を変えて、すぐに保存・反映する。中身が変わらなければ何もしない。
    /// 保存に失敗したら例外を投げ、設定は変わる前のまま。
    /// </summary>
    /// <param name="undoable">「元に戻す」の対象にするか。対象にしない変更は、ほかの変更を戻しても残る。</param>
    public bool Change(Action<AppSettings> change, bool undoable = true)
    {
        var before = _settings;
        if (SettingsHistory.Change(before, change) is not { } next)
        {
            return false;
        }

        ApplySettings(next);
        if (undoable)
        {
            _history.Push(before);
        }
        else
        {
            _history.Rewrite(change);
        }

        SettingsChanged?.Invoke();
        return true;
    }

    /// <summary>直前の変更を1つ戻す。戻せる変更がなければ false。保存に失敗したら例外を投げ、履歴は残す。</summary>
    public bool UndoChange()
    {
        if (_history.Pop() is not { } before)
        {
            return false;
        }

        try
        {
            ApplySettings(before);
        }
        catch
        {
            _history.Push(before);
            throw;
        }

        SettingsChanged?.Invoke();
        return true;
    }

    /// <summary>設定を保存して反映する。保存に失敗したら例外を投げる。</summary>
    private void ApplySettings(AppSettings settings)
    {
        var warnings = SettingsValidator.Normalize(settings);
        Store.Save(settings);
        _settings = settings;
        Log.MinimumLevel = ToLogLevel(settings.General.LogLevel);
        RefreshCoordination(force: true);
        Supervisor.ApplySettings();
        EngineHost.Paused = !settings.General.Enabled;
        try
        {
            StartupRegistration.Set(settings.General.StartWithWindows, ExePath);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Warn(Category, "自動起動の設定を変更できませんでした。", ex);
        }

        Log.Info(Category, "設定を保存して反映しました。");
        foreach (var w in warnings)
        {
            Log.Warn("Settings", w);
        }
    }

    /// <summary>
    /// Windows のタッチパッド設定と今の受け取り方から、ジェスチャ処理に渡す実効設定を作り直す。
    /// 保存済みの設定は変えない。PTP 接続中は Windows 側でオンの機能を本アプリから出さない。
    /// （UI スレッド・接続監視・Windows 設定の監視から呼ばれるため、作り直しは1つずつ行う。）
    /// </summary>
    private void RefreshCoordination(bool force)
    {
        lock (_coordinationLock)
        {
            var settings = _settings;
            var windows = _windows;
            bool ptp = Supervisor.InputMethod == TouchInputMethod.PrecisionTouchpad;
            if (!force && ptp == _sharingWithWindows)
            {
                return;
            }

            _sharingWithWindows = ptp;
            var effective = GestureCoordination.Apply(settings, ptp, windows);
            EngineHost.Invoke(() =>
            {
                Engine.UpdateSettings(effective);
                Router.UpdateSettings(effective);
            });
            Log.Info(Category, $"ジェスチャの担当（{(ptp ? "PTP 接続中" : "PTP 以外")}）: " + GestureCoordination.Describe(settings, ptp, windows));
        }
    }

    public void SetPaused(bool paused)
    {
        try
        {
            Change(s => s.General.Enabled = !paused, undoable: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 保存できなくても動作は切り替える。
            EngineHost.Paused = paused;
            Log.Warn(Category, "一時停止状態を保存できませんでした。", ex);
            SettingsChanged?.Invoke(); // 画面のスイッチを、いまの状態に合わせる
        }

        Log.Info(Category, paused ? "一時停止しました。" : "再開しました。");
    }

    public void ResetScreenZoom() => EngineHost.Invoke(Router.ResetZoomViews);

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        switch (e.Mode)
        {
            case PowerModes.Suspend:
                Log.Info(Category, "Windows がスリープに入ります。");
                EngineHost.Invoke(EngineHost.ResetGestures);
                Supervisor.NotifySuspend();
                break;
            case PowerModes.Resume:
                Log.Info(Category, "Windows がスリープから復帰しました。");
                Supervisor.NotifyResume();
                break;
        }
    }

    private void RecordGesture(GestureEvent e)
    {
        if (_narrator.Describe(e) is not { } note)
        {
            return;
        }

        _lastGesture = note.Name;
        Interlocked.Increment(ref _gestureVersion);
        if (note.History is { } text)
        {
            GestureHistory.Add(new GestureHistoryEntry(DateTime.Now, text));
            Log.Debug("Gesture", text);
            _gestureCounts.AddOrUpdate(text.Split('（')[0], 1, (_, n) => n + 1);
        }
    }

    public static LogLevel ToLogLevel(LogLevelSetting s) => s switch
    {
        LogLevelSetting.Trace => LogLevel.Trace,
        LogLevelSetting.Debug => LogLevel.Debug,
        LogLevelSetting.Warning => LogLevel.Warning,
        LogLevelSetting.Error => LogLevel.Error,
        _ => LogLevel.Info,
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _windowsWatch.Dispose();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        if (!_gestureCounts.IsEmpty)
        {
            Log.Info(Category, "今回認識したジェスチャ: " + string.Join(" / ", _gestureCounts.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}回")));
        }

        Supervisor.Dispose();
        EngineHost.InvokeAndWait(
            () =>
            {
                _screenZoom.Dispose();
                _touchPinch.Dispose();
                _touchScroll.Dispose();
            },
            TimeSpan.FromSeconds(2));
        EngineHost.Dispose();
        _messageWindow.Dispose();
        _pointerHold.Dispose();
        Log.Info(Category, "終了しました。");
        _fileLog.Dispose();
    }
}
