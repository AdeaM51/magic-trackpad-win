using System.Drawing.Drawing2D;
using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Ui;
using MagicTrackpadWin.Platform.SystemIntegration;

namespace MagicTrackpadWin.App.Forms.Tray;

/// <summary>メニューの箱（主メニューと「困ったとき」の中で共通）の見た目をそろえる。</summary>
internal static class MenuBox
{
    private static readonly Color Back = UiStyle.Hex("#FCFCFD");
    private static readonly Rgb Border = Rgb.FromHex("#CFD5DB");

    public static void Prepare(ToolStripDropDownMenu menu)
    {
        var renderer = new Renderer();
        menu.Renderer = renderer;
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = false;
        menu.BackColor = Back;
        menu.HandleCreated += (_, _) => renderer.Rounded = WindowChrome.RoundCorners(menu.Handle, Border);
    }

    /// <summary>箱と項目の大きさを、今の拡大率に合わせる（自動の大きさは文字の長さから決まり、見本の幅にならない）。</summary>
    /// <param name="width">箱の幅（枠を含む。拡大率100%のとき）。</param>
    public static void Resize<T>(T menu, UiStyle style, int width)
        where T : ToolStripDropDownMenu, IMenuBox
    {
        int inset = style.Hairline + style.Px(5), outer = style.Px(width), height = inset * 2;
        menu.SuspendLayout();
        menu.AutoSize = false;
        menu.Inset = inset;
        menu.Padding = new Padding(inset);
        foreach (ToolStripItem item in menu.Items)
        {
            item.AutoSize = false;
            item.Margin = Padding.Empty;
            item.Padding = Padding.Empty;
            item.Size = new Size(outer - (inset * 2), ((IMenuPart)item).Restyle(style));
            height += item.Height;
        }

        menu.Size = new Size(outer, height);
        menu.ResumeLayout(true);
    }

    private sealed class Renderer : ToolStripRenderer
    {
        /// <summary>角丸と枠を Windows が描いているか。描けないときだけ、自分で四角い枠を描く。</summary>
        public bool Rounded { get; set; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Back);

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (!Rounded)
            {
                using var pen = new Pen(UiStyle.ToColor(Border));
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
        }
    }
}

/// <summary>メニューの箱。余白は、WinForms が既定値（DefaultPadding）に戻してしまうので、その既定値のほうを替える。</summary>
internal interface IMenuBox
{
    /// <summary>枠と内側の余白（画素）。</summary>
    int Inset { get; set; }
}

/// <summary>「困ったとき」の中の箱。</summary>
internal sealed class MenuPanel : ToolStripDropDownMenu, IMenuBox
{
    public int Inset { get; set; }

    protected override Padding DefaultPadding => new(Inset);
}

internal interface IMenuPart
{
    /// <summary>押しても、メニューを閉じないか。</summary>
    bool KeepsOpen { get; }

    /// <summary>見た目を替えて、高さ（画素）を返す。</summary>
    int Restyle(UiStyle style);
}

/// <summary>メニューのいちばん上の見出し（アプリの絵・状態・トラックパッドの名前）。押せない。</summary>
internal sealed class MenuHeader : ToolStripLabel, IMenuPart
{
    private UiStyle? _style;
    private Bitmap? _art;
    private string _title = string.Empty;
    private string _detail = string.Empty;

    public bool KeepsOpen => true;

    public void Show(string title, string detail)
    {
        if (title != _title || detail != _detail)
        {
            (_title, _detail) = (title, detail);
            Text = $"{title} {detail}";
            Invalidate();
        }
    }

    public int Restyle(UiStyle style)
    {
        _style = style;
        _art?.Dispose();
        _art = IconArt.App(style.Px(40), detailed: true);
        return style.Px(58.5);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_style is not { } s || _art is null)
        {
            return;
        }

        int left = s.Px(10), top = s.Px(8), x = left + s.Px(40 + 10), width = Width - x - left;
        e.Graphics.DrawImageUnscaled(_art, left, top);
        TextRenderer.DrawText(e.Graphics, _title, s.Font(15, bold: true), new Rectangle(x, top, width, s.Px(21)), UiStyle.Ink, UiText.Flags);
        TextRenderer.DrawText(e.Graphics, _detail, s.Font(12.5), new Rectangle(x, top + s.Px(23), width, s.Px(17.5)), UiStyle.Ink2, UiText.Flags);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _art?.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>区切りの線（ToolStripSeparator は、置く場所と幅を自分で決めてしまうので使わない）。</summary>
internal sealed class MenuLine : ToolStripLabel, IMenuPart
{
    private UiStyle? _style;

    public MenuLine() => AccessibleRole = AccessibleRole.Separator;

    public bool KeepsOpen => true;

    public int Restyle(UiStyle style)
    {
        _style = style;
        return (style.Px(4) * 2) + style.Hairline;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_style is { } s)
        {
            using var brush = new SolidBrush(UiStyle.Line);
            e.Graphics.FillRectangle(brush, 0, s.Px(4), Width, s.Hairline);
        }
    }
}

/// <summary>メニューの1行。左に絵、右にスイッチか、中に続く印を置ける。</summary>
internal sealed class MenuRow : ToolStripMenuItem, IMenuPart
{
    private static readonly Color Hot = UiStyle.Hex("#E9ECEF");

    private readonly SwitchMotion? _motion;
    private readonly bool _hasSub;
    private Glyph? _glyph;
    private UiStyle? _style;

    /// <param name="sub">2行目の補足があるか（中身は <see cref="Sub"/>）。</param>
    public MenuRow(string text, Glyph? glyph, Action run, bool isSwitch = false, bool sub = false)
        : base(text)
    {
        _glyph = glyph;
        _hasSub = sub;
        Click += (_, _) => run();
        if (isSwitch)
        {
            _motion = new SwitchMotion(Invalidate);
            AccessibleRole = AccessibleRole.CheckButton;
        }
    }

    /// <summary>スイッチを押したときは閉じない（続けてほかのスイッチも変えられるように）。</summary>
    public bool KeepsOpen => _motion is not null;

    /// <summary>中に続くメニューは、間を 4 あけて横に並べ、最後の項目をこの行にそろえる（既定では、重なって下へ伸びる）。</summary>
    protected override Point DropDownLocation
    {
        get
        {
            var p = base.DropDownLocation;
            if (_style is not { } s || Owner is not { } owner || p.IsEmpty)
            {
                return p;
            }

            var (box, gap) = (owner.PointToScreen(Point.Empty), s.Px(4));
            return new Point(
                p.X < box.X ? box.X - DropDown.Width - gap : box.X + owner.Width + gap,
                box.Y + Bounds.Bottom + DropDown.Padding.Bottom - DropDown.Height);
        }
    }

    /// <summary>Space でも Enter と同じに動くようにする（既定では Enter だけ。スイッチは Space で切り替えられると思われやすい）。</summary>
    protected override bool ProcessDialogKey(Keys keyData) => base.ProcessDialogKey(keyData == Keys.Space ? Keys.Enter : keyData);

    /// <summary>メニューの項目は、置くときに左の余白ぶん左へ戻される（ToolStripMenuItem の決まり）。その分を足しておく。</summary>
    protected override void SetBounds(Rectangle rect)
    {
        if (Owner is ToolStripDropDownMenu menu)
        {
            rect.X += menu.Padding.Left;
        }

        base.SetBounds(rect);
    }

    public Glyph? Picture
    {
        get => _glyph;
        set
        {
            _glyph = value;
            Invalidate();
        }
    }

    public string Sub
    {
        get => AccessibleDescription ?? string.Empty;
        set
        {
            AccessibleDescription = value;
            Invalidate();
        }
    }

    /// <summary>スイッチの向きを合わせる。</summary>
    public void SetOn(bool on)
    {
        Checked = on;
        _motion?.Set(on, animate: Visible && Owner is { Visible: true } && _style is { Appearance.Animations: true });
    }

    public int Restyle(UiStyle style)
    {
        _style = style;
        return _hasSub ? style.Px(6) + style.Px(20) + style.Px(2) + style.Px(16.8) + style.Px(6) : style.Px(34);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_style is not { } s)
        {
            return;
        }

        var g = e.Graphics;
        if (Selected || (HasDropDownItems && DropDown.Visible))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using var hot = new SolidBrush(Hot);
            using var area = Shapes.Rounded(0, 0, Width, Height, s.Px(5));
            g.FillPath(hot, area);
        }

        // 補足のある項目は、絵とスイッチを1行目にそろえる。
        int line = _hasSub ? s.Px(20) : Height, top = _hasSub ? s.Px(6) : 0, side = s.Px(10), x = side, right = Width - side;
        if (_glyph is { } glyph)
        {
            Glyphs.Draw(g, glyph, x, top + ((line - s.Px(18)) / 2f), s.Scale, UiStyle.Ink);
            x += s.Px(18) + s.Px(11);
        }

        if (_motion is not null)
        {
            right -= s.Px(SwitchArt.Width);
            SwitchArt.Draw(g, s, right, top + ((line - s.Px(SwitchArt.Height)) / 2), _motion.Value);
            right -= s.Px(11);
        }
        else if (HasDropDownItems)
        {
            right -= s.Px(12);
            Glyphs.Draw(g, Glyph.ChevronRight, right, top + ((line - s.Px(12)) / 2f), s.Scale, UiStyle.Ink);
            right -= s.Px(11);
        }

        TextRenderer.DrawText(g, Text, s.Font(), new Rectangle(x, top, right - x, line), UiStyle.Ink, UiText.Flags);
        if (_hasSub)
        {
            var sub = new Rectangle(x, top + line + s.Px(2), Width - side - x, s.Px(16.8));
            TextRenderer.DrawText(g, Sub, s.Font(12), sub, UiStyle.Ink2, UiText.Flags);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _motion?.Dispose();
        }

        base.Dispose(disposing);
    }
}
