using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Platform.SystemIntegration;

namespace MagicTrackpadWin.App.Forms.Tray;

/// <summary>メニューから呼び出す、アプリ側の動き。</summary>
/// <param name="Change">設定を1か所変える（保存できなかったときの知らせも含む）。</param>
/// <param name="TogglePause">一時停止と再開を切り替える。</param>
/// <param name="OpenSettings">設定の画面を開く。</param>
/// <param name="OpenDiagnostics">「診断とログ」の画面を開く。</param>
/// <param name="OpenWindowsSettings">Windows のタッチパッド設定を開く。</param>
/// <param name="Reconnect">トラックパッドにつなぎ直す。</param>
/// <param name="ResetZoom">画面全体のズームを解除する。</param>
/// <param name="Exit">アプリを終了する。</param>
public sealed record TrayMenuActions(
    Action<Action<AppSettings>> Change,
    Action TogglePause,
    Action OpenSettings,
    Action OpenDiagnostics,
    Action OpenWindowsSettings,
    Action Reconnect,
    Action ResetZoom,
    Action Exit);

/// <summary>通知領域のアイコンを右クリックしたときのメニュー。</summary>
public sealed class TrayMenu : ContextMenuStrip, IMenuBox
{
    private const int MainWidth = 288;
    private const int HelpWidth = 208;

    private readonly AppHost _host;
    private readonly MenuHeader _header = new();
    private readonly MenuRow _pause;
    private readonly MenuRow _drag;
    private readonly MenuRow _autoStart;
    private readonly MenuRow _help;
    private readonly MenuPanel _helpMenu = new();
    private WindowsAppearance _appearance;
    private UiStyle? _style;
    private IMenuPart? _clicked;

    public TrayMenu(AppHost host, WindowsAppearance appearance, TrayMenuActions actions)
    {
        _host = host;
        _appearance = appearance;
        _pause = new MenuRow("一時停止", Glyph.Pause, actions.TogglePause);
        _drag = new MenuRow("3本指ドラッグ", Glyph.ThreeFingerDrag, () => actions.Change(ToggleDrag), isSwitch: true, sub: true);
        _autoStart = new MenuRow("PC の起動時に自動で始める", Glyph.Power, () => actions.Change(s => s.General.StartWithWindows = !s.General.StartWithWindows), isSwitch: true);
        _help = new MenuRow("困ったとき", Glyph.Help, () => { });
        MenuBox.Prepare(this);
        Items.AddRange(
        [
            _header,
            new MenuLine(),
            _pause,
            _drag,
            _autoStart,
            new MenuLine(),
            new MenuRow("設定", Glyph.Sliders, actions.OpenSettings),
            new MenuRow("Windows のタッチパッド設定", Glyph.Touchpad, actions.OpenWindowsSettings),
            _help,
            new MenuLine(),
            new MenuRow("終了", Glyph.Exit, actions.Exit),
        ]);
        _help.DropDown = _helpMenu;
        MenuBox.Prepare(_helpMenu);
        _helpMenu.Items.AddRange(
        [
            new MenuRow("トラックパッドにつなぎ直す", null, actions.Reconnect),
            new MenuRow("画面全体のズームを解除", null, actions.ResetZoom),
            new MenuRow("診断とログを見る", null, actions.OpenDiagnostics),
        ]);
        Fit(); // 開く場所は大きさから決まるので、先に大きさを決めておく
        Opening += (_, _) => Fit();
    }

    /// <summary>「困ったとき」の中のメニュー。</summary>
    public ToolStripDropDownMenu HelpMenu => _helpMenu;

    int IMenuBox.Inset { get; set; }

    protected override Padding DefaultPadding => new(((IMenuBox)this).Inset);

    /// <summary>Windows の見た目の設定（アクセント色など）が変わったら渡す。次に開くときから使う。</summary>
    public void SetAppearance(WindowsAppearance appearance) => _appearance = appearance;

    /// <summary>状態と設定に合わせて、文言とスイッチを替える。</summary>
    public void ShowState()
    {
        var status = _host.Status;
        var settings = _host.Settings;
        _header.Show(status.Title, status.Detail);
        string pause = _host.Paused ? "再開" : "一時停止";
        if (_pause.Text != pause)
        {
            _pause.Text = pause;
            _pause.Picture = _host.Paused ? Glyph.Resume : Glyph.Pause;
        }

        _drag.SetOn(ThreeFingerMoves.Get(settings) == ThreeFingerMove.Drag);
        _drag.Sub = ThreeFingerMoves.MenuHelp(settings);
        _autoStart.SetOn(settings.General.StartWithWindows);
    }

    /// <summary>開く直前に、今の拡大率とアクセント色に合わせる。</summary>
    public void Fit()
    {
        if (_style is null || !_style.Matches(DeviceDpi, _appearance))
        {
            var old = _style;
            _style = new UiStyle(DeviceDpi, _appearance);
            MenuBox.Resize(this, _style, MainWidth);
            MenuBox.Resize(_helpMenu, _style, HelpWidth);
            old?.Dispose();
        }

        ShowState();
    }

    /// <summary>タスクバーの手前に置く（既定では、押した場所のすぐ左上でタスクバーに重なり、「終了」がポインタの隣に来る）。</summary>
    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if (TopLevel && _style is { } style)
        {
            var room = Screen.FromRectangle(new Rectangle(x, y, width, height)).WorkingArea;
            y = Math.Max(room.Top, Math.Min(y, room.Bottom - style.Px(10) - height));
        }

        base.SetBoundsCore(x, y, width, height, specified);
    }

    protected override void OnItemClicked(ToolStripItemClickedEventArgs e)
    {
        _clicked = e.ClickedItem as IMenuPart;
        base.OnItemClicked(e);
    }

    protected override void OnClosing(ToolStripDropDownClosingEventArgs e)
    {
        if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && _clicked is { KeepsOpen: true })
        {
            e.Cancel = true;
        }

        _clicked = null;
        base.OnClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _style?.Dispose();
        }
    }

    /// <summary>オフにしたときは、3本指スワイプが使えるようにする。</summary>
    private static void ToggleDrag(AppSettings s) =>
        ThreeFingerMoves.Set(s, ThreeFingerMoves.Get(s) == ThreeFingerMove.Drag ? ThreeFingerMove.Swipe : ThreeFingerMove.Drag);
}
