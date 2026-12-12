using MagicTrackpadWin.App.Forms;
using MagicTrackpadWin.App.Forms.Tray;
using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Connection;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.SystemIntegration;

namespace MagicTrackpadWin.App;

/// <summary>常駐の本体。通知領域のアイコンとメニュー、状態の見張り、知らせを担当する。</summary>
public sealed class TrayApplicationContext : ApplicationContext
{
    private readonly AppHost _host;
    private readonly NotifyIcon _tray;
    private readonly TrayMenu _menu;
    private readonly TrayIconSet _icons = new();
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 1000 };
    private WindowsAppearance _appearance = WindowsAppearance.Read();
    private MainForm? _window;
    private ConnectionState _lastState = ConnectionState.Stopped;
    private bool _noDataWarned;

    public TrayApplicationContext(AppHost host, bool startMinimized)
    {
        _host = host;
        _menu = new TrayMenu(host, _appearance, new TrayMenuActions(
            Change: TryChange,
            TogglePause: () => _host.SetPaused(!_host.Paused),
            OpenSettings: ShowSettings,
            OpenDiagnostics: ShowDiagnostics,
            OpenWindowsSettings: Dialogs.OpenWindowsTouchpadSettings,
            Reconnect: _host.Supervisor.Reconnect,
            ResetZoom: _host.ResetScreenZoom,
            Exit: ExitThread));
        _tray = new NotifyIcon
        {
            Icon = _icons.Get(_host.Status.Kind, _appearance.LightTaskbar),
            Text = "MagicTrackpadWin",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowSettings();
            }
        };
        _host.SettingsChanged += RefreshStatus;
        _statusTimer.Tick += (_, _) => RefreshStatus();
        _statusTimer.Start();

        _host.Start();
        RefreshStatus();

        var conflict = OtherDriverDetector.BuildWarning();
        if (conflict is not null)
        {
            _host.Log.Warn("App", conflict);
            Notify("他社ソフトが動作中です", conflict + " 詳しくは「診断とログ」を確認してください。", ToolTipIcon.Warning);
        }

        foreach (var m in _host.StartupMessages.Where(m => m.Contains("壊れ", StringComparison.Ordinal)))
        {
            Notify("設定ファイル", m, ToolTipIcon.Warning);
        }

        if (!startMinimized && !_host.Settings.General.StartWithWindows)
        {
            Notify("MagicTrackpadWin を起動しました", "通知領域のアイコンを、左クリックすると設定、右クリックするとメニューが開きます。", ToolTipIcon.Info);
        }
    }

    /// <summary>起動オプション --open / --exit-after の処理（動作確認の自動化用）。</summary>
    public void ApplyStartupOptions(string? open, int? exitAfterSeconds)
    {
        if (open is not null && open.StartsWith("settings", StringComparison.OrdinalIgnoreCase))
        {
            // "settings:全般" のように、開く画面の名前を付けられる。
            int colon = open.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                Window().Open(open[(colon + 1)..]);
            }

            ShowSettings();
        }
        else if (string.Equals(open, "diagnostics", StringComparison.OrdinalIgnoreCase))
        {
            ShowDiagnostics();
        }

        if (exitAfterSeconds is > 0)
        {
            var timer = new System.Windows.Forms.Timer { Interval = exitAfterSeconds.Value * 1000 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                _host.Log.Info("App", $"--exit-after {exitAfterSeconds} により終了します。");
                ExitThread();
            };
            timer.Start();
        }
    }

    /// <summary>窓を前に出す。すでに開いていれば、見ている画面は変えない。</summary>
    private void ShowSettings() => Window().BringUp();

    private void ShowDiagnostics()
    {
        Window().Open(WindowPage.Diagnostics);
        Window().BringUp();
    }

    /// <summary>アプリの窓。なければ作る（閉じると捨てられるので、次に要るときに作り直す）。</summary>
    private MainForm Window()
    {
        if (_window is null)
        {
            _window = new MainForm(_host, _appearance);
            _window.FormClosed += (_, _) => _window = null;
        }

        return _window;
    }

    /// <summary>メニューのスイッチから設定を変える。</summary>
    private void TryChange(Action<AppSettings> change)
    {
        if (!Dialogs.ChangeOrWarn(_host, () => _host.Change(change)))
        {
            RefreshStatus(); // 変わらなかったときは、スイッチを元の向きに戻す
        }
    }

    private void RefreshStatus()
    {
        var connection = _host.Supervisor.GetStatus();
        var shown = _host.RefreshStatus();
        var appearance = WindowsAppearance.Read();
        if (appearance != _appearance)
        {
            _appearance = appearance;
            _menu.SetAppearance(appearance);
            _window?.SetAppearance(appearance);
        }

        _menu.ShowState();
        _tray.Icon = _icons.Get(shown.Kind, _appearance.LightTaskbar);
        var tip = $"MagicTrackpadWin - {shown.Line}";
        _tray.Text = tip.Length > 63 ? tip[..63] : tip;

        if (connection.State != _lastState)
        {
            if (connection.State == ConnectionState.Active && _lastState is ConnectionState.WaitingRetry or ConnectionState.Suspended)
            {
                Notify("トラックパッドに再接続しました", AppStatusTracker.DeviceName(connection.ModelName, connection.Link), ToolTipIcon.Info);
            }
            else if (_lastState == ConnectionState.Active && connection.State == ConnectionState.WaitingRetry)
            {
                Notify("トラックパッドが切断されました", AppStatusTracker.LostNotice(connection.Link), ToolTipIcon.Info);
            }

            _lastState = connection.State;
        }

        // つながっているのに指の動きが届かないときの案内（起動中に1回だけ）。
        if (!_noDataWarned && shown.Kind == AppStatusKind.Attention)
        {
            _noDataWarned = true;
            const string Message = "トラックパッドは使われていますが、指の動きが本アプリに届いていません。このアイコンのメニューの「困ったとき」→「トラックパッドにつなぎ直す」を試してください。";
            _host.Log.Warn("App", Message);
            Notify("指の動きが届いていません", Message, ToolTipIcon.Warning);
        }
    }

    private void Notify(string title, string text, ToolTipIcon icon)
    {
        if (!_host.Settings.General.ShowNotifications || string.IsNullOrEmpty(text))
        {
            return;
        }

        _tray.ShowBalloonTip(5000, title, text, icon);
    }

    protected override void ExitThreadCore()
    {
        _statusTimer.Stop();
        _host.SettingsChanged -= RefreshStatus;
        _window?.Close();
        _tray.Visible = false;
        _host.Dispose();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _statusTimer.Dispose();
            _tray.Dispose();
            _menu.Dispose();
            _icons.Dispose();
        }

        base.Dispose(disposing);
    }
}
