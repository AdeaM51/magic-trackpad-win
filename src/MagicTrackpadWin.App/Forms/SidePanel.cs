using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Connection;
using MagicTrackpadWin.Core.Gestures;

namespace MagicTrackpadWin.App.Forms;

/// <summary>窓の左の欄。指を映す板・いまの状態・最後のジェスチャと、画面を切り替える項目。</summary>
internal sealed class SidePanel : Control
{
    /// <summary>幅（拡大率100%のとき）。</summary>
    public const int PanelWidth = 212;

    private static readonly (WindowPage Page, Glyph Glyph)[] Pages =
    [
        (WindowPage.Gestures, Glyph.Gestures),
        (WindowPage.Apps, Glyph.Apps),
        (WindowPage.General, Glyph.Sliders),
        (WindowPage.Diagnostics, Glyph.Pulse),
        (WindowPage.AllSettings, Glyph.List),
    ];

    private readonly AppHost _host;
    private readonly UiStyle _style;
    private readonly LivePadView _pad;
    private readonly NavList _nav;
    private readonly LinkRow _windows;
    private readonly LiveGestureText _live = new();
    private string _gesture = string.Empty;
    private AppStatus _status;

    public SidePanel(AppHost host, UiStyle style, Func<WindowPage> current, Action<WindowPage> open)
    {
        (_host, _style, _status) = (host, style, host.Status);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = UiStyle.Shade;
        _pad = new LivePadView(style, 184);
        _nav = new NavList(
            style,
            [.. Pages.Select(p => (SettingSections.Title(p.Page), p.Glyph))],
            () => Array.FindIndex(Pages, p => p.Page == current()),
            i => open(Pages[i].Page));
        _windows = new LinkRow(style, "Windows のタッチパッド設定", Dialogs.OpenWindowsTouchpadSettings);
        Controls.AddRange([_pad, _nav, _windows]);
        Sync();
    }

    /// <summary>選んでいる項目の印を合わせる。</summary>
    public void Sync() => _nav.Sync();

    /// <summary>触れている指と、最後のジェスチャを映す（こまめに呼ぶ）。</summary>
    public void ShowTouch()
    {
        _pad.Show(_host.EngineHost.LastFrame, _host.Status.Kind != AppStatusKind.Paused);
        string now = _host.Status.Kind == AppStatusKind.Connected
            ? _live.Update(_pad.Fingers, _host.LastGesture, _host.GestureVersion)
            : string.Empty; // 止まっている・つながっていない間は、前のジェスチャを出さない
        if (now != _gesture || _host.Status != _status)
        {
            (_gesture, _status) = (now, _host.Status);
            Invalidate(Rectangle.Round(CaptionArea));
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        _pad.SetBounds(_style.Px(14), _style.Px(14), _pad.Extent.Width, _pad.Extent.Height);
        _nav.SetBounds(_style.Px(10), _style.Px(186.75), _nav.Extent.Width, _nav.Extent.Height);
        _windows.SetBounds(_style.Px(10), Height - _style.Px(12 + 38), _nav.Extent.Width, _style.Px(38));
        // 窓を低くして項目と重なるときは、下のリンクを出さない（メニューからも開ける）。
        _windows.Visible = _windows.Top >= _nav.Bottom;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var area = CaptionArea;
        var bold = _style.Font(12.5, bold: true);
        var color = _status.Kind == AppStatusKind.Attention ? UiStyle.Amber : UiStyle.Ink;
        UiText.Draw(g, _status.Title, bold, area, color);
        float left = UiText.Width(_status.Title, bold) + _style.Len(10);
        UiText.Draw(g, _gesture, _style.Font(12.5), new RectangleF(area.X + left, area.Y, area.Width - left, area.Height), UiStyle.Ink2, TextFormatFlags.Right);
    }

    /// <summary>板の下の1行。</summary>
    private RectangleF CaptionArea => new(_style.Len(16), _style.Len(14 + 132.25 + 7), _style.Len(180), _style.Len(17.5));

    /// <summary>左の欄のいちばん下のリンク。</summary>
    private sealed class LinkRow : Button
    {
        private readonly UiStyle _style;
        private bool _hot;

        public LinkRow(UiStyle style, string text, Action run)
        {
            _style = style;
            Text = text;
            Click += (_, _) => run();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hot = true;
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hot = false;
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(UiStyle.Shade);
            var state = g.Save();
            g.Smooth();
            if (_hot)
            {
                g.FillBox(_style, ClientRectangle, 5, NavList.HotBack);
            }

            if (Focused && _style.ShowRing)
            {
                g.DrawRing(_style, ClientRectangle, 5, 0);
            }

            g.Restore(state);
            Glyphs.Draw(g, Glyph.External, _style.Px(8), (Height - _style.Len(14)) / 2, _style.Scale, UiStyle.Ink2);
            int text = _style.Px(8 + 14 + 8);
            UiText.Draw(g, Text, _style.Font(12.5), new RectangleF(text, 0, Width - text, Height), UiStyle.Ink2);
        }
    }
}
