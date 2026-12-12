using System.Runtime.InteropServices;
using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Connection;
using MagicTrackpadWin.Platform.SystemIntegration;

namespace MagicTrackpadWin.App.Forms.Pages;

/// <summary>「診断とログ」の画面。触れている指・認識したジェスチャ・接続・ログを映す。</summary>
internal sealed class DiagnosticsPage : Page
{
    private const int LogLines = 400;
    private const int ReportLogLines = 80;

    private readonly LivePadView _pad;
    private readonly LineList _gestures;
    private readonly LineList _log;
    private AppStatus _status;
    private long _gesturesShown = -1;
    private long _logShown = -1;

    public DiagnosticsPage(IShell shell)
        : base(shell)
    {
        var style = shell.Style;
        _status = Host.Status;
        _pad = new LivePadView(style, 364);
        _gestures = new LineList(style, "認識したジェスチャ", 13, 25.35, 10, UiStyle.Ink);
        _log = new LineList(style, "ログ", 12, 21.6, 4, UiStyle.Ink2) { Follow = true };
        var logRow = new ListRow(style, _log);
        _gestures.CopyAsked += CopyLine;
        _log.CopyAsked += CopyLine;
        Main.Add(
            Kit.Title("診断とログ", new ButtonPart(style, "レポートをコピー", CopyReport), new ButtonPart(style, "ログの場所を開く", () => Dialogs.OpenFolder(Host.Paths.LogDirectory))),
            new PadAndList(style, _pad, "認識したジェスチャ", _gestures),
            Kit.Group(
                "接続",
                new Row(style, "状態", [new Piece(() => _status.Line) { Color = () => _status.Kind == AppStatusKind.Attention ? UiStyle.Amber : UiStyle.Ink }]),
                Kit.Button("つなぎ直す", "つなぎ直す", () => Host.Supervisor.Reconnect(), "指の動きが届いていないときに使います。"),
                Kit.Button("画面全体のズームを解除", "解除する", () => Host.ResetScreenZoom()),
                Kit.Switch(
                    "生データをログに残す",
                    s => s.Connection.LogRawReports,
                    (s, on) => s.Connection.LogRawReports = on,
                    () => new Note("不具合を調べるときだけオンにします。"))),
            Kit.Group("ログ", logRow));
        Main.Filler = logRow;
    }

    public override void Sync()
    {
        _status = Host.Status;
        base.Sync();
        ShowTouch();
        ShowLog();
    }

    public override void ShowTouch()
    {
        _pad.Show(Host.EngineHost.LastFrame, Host.Status.Kind != AppStatusKind.Paused);
        var history = Host.GestureHistory;
        if (history.TotalAdded != _gesturesShown)
        {
            _gesturesShown = history.TotalAdded;
            _gestures.Show([.. history.Snapshot().Reverse().Select(g => new ListLine($"{g.Time:HH:mm:ss}", g.Text))]);
        }
    }

    public override void ShowStatus()
    {
        ShowLog();
        if (Host.Status != _status)
        {
            Sync(); // 「状態」の文の幅が変わる
        }
    }

    private void ShowLog()
    {
        var entries = Host.Memory.Entries;
        if (entries.TotalAdded != _logShown)
        {
            _logShown = entries.TotalAdded;
            var now = DateTime.Now;
            _log.Show([.. entries.Snapshot().TakeLast(LogLines).Select(e => new ListLine(e.Clock(now), e.OneLine, e.IsProblem))]);
        }
    }

    private void CopyLine(string line) => Copy(line, "この行をクリップボードにコピーしました。");

    /// <summary>不具合を調べるための情報をまとめてコピーする。画面に出していない細かい値も、ここに入れる。</summary>
    private void CopyReport()
    {
        var log = Host.Memory.Entries.Snapshot().TakeLast(ReportLogLines).Select(e => e.ToString());
        string report = DiagnosticReport.Build(
            Host.Supervisor.GetStatus(),
            Host.Paths.SettingsPath,
            Host.Paths.LogDirectory,
            Host.EngineHost.StateName,
            [
                "--- 動作 ---",
                $"アプリの状態: {Host.Status.Line}",
                $"Windows との役割分担: {(Host.SharingWithWindows ? "あり" : "なし")}",
                $"担当: {GestureCoordination.Describe(Host.Settings, Host.SharingWithWindows, Host.WindowsTouchpad)}",
                $"ポインタの担当: {(Host.Ownership.AppControlsPointer ? "本アプリ" : "デバイス（通常マウス入力を検出中）")}",
                $"入力送信の失敗: {Host.Injector.FailureCount}",
                $"捨てたフレーム: {Host.EngineHost.DroppedFrames}",
                string.Empty,
                $"--- ログ（最後の{ReportLogLines}行） ---",
                .. log,
            ]);
        Copy(report, "診断レポートをクリップボードにコピーしました。");
    }

    private void Copy(string text, string done)
    {
        try
        {
            Clipboard.SetText(text);
            Shell.Say(done);
        }
        catch (ExternalException ex)
        {
            Host.Log.Write(Core.Logging.LogLevel.Warning, "App", "クリップボードにコピーできませんでした。", ex);
            Shell.Say("クリップボードにコピーできませんでした（他のアプリが使用中の可能性）。", warning: true);
        }
    }
}
