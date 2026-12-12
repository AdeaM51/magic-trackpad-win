using MagicTrackpadWin.App.Forms.Ui;

namespace MagicTrackpadWin.App.Forms;

/// <summary>窓の下に出る細長い帯。変更を反映したことを知らせて、「元に戻す」を置く。</summary>
internal sealed class ChangeBand : Control
{
    private const int SideMargin = 30;
    private const int TopMargin = 8;
    private const int BottomMargin = 16;

    private readonly UiStyle _style;
    private readonly ButtonPart _undo;
    private readonly Paragraph _lines;
    private string _text = string.Empty;
    private bool _warning;
    private bool _wanted;

    public ChangeBand(UiStyle style, Action undo)
    {
        _style = style;
        _lines = new Paragraph(style, 13.5, 20.25);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = UiStyle.Face;
        Visible = false;
        AccessibleRole = AccessibleRole.Alert;
        _undo = new ButtonPart(style, "元に戻す", undo, ButtonLook.OnBand) { BackColor = UiStyle.Ink };
        Controls.Add(_undo);
    }

    /// <summary>知らせを出す。</summary>
    /// <param name="undo">「元に戻す」のボタンの文字。出さないときは null。</param>
    public void Tell(string text, string? undo = null, bool warning = false)
    {
        (_text, _warning) = (text, warning);
        AccessibleName = text;
        _undo.Visible = undo is not null;
        _undo.Text = undo ?? _undo.Text;
        Wanted = true;
        PerformLayout();
        Invalidate();
    }

    /// <summary>帯を出すか。</summary>
    public bool Wanted
    {
        get => _wanted;
        set
        {
            _wanted = value;
            Visible = value;
            Parent?.PerformLayout();
        }
    }

    /// <summary>幅に合わせた高さ（画素。まわりの余白を含む）。</summary>
    public int HeightFor(int width)
    {
        float text = _lines.Fit(_text, TextWidth(width));
        return _style.Px(TopMargin) + BoxHeight(text) + _style.Px(BottomMargin);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var box = Box;
        var size = _undo.Extent;
        var at = new Rectangle(box.Right - _style.Px(10) - size.Width, box.Y + ((box.Height - size.Height) / 2), size.Width, size.Height);
        at.Inflate(_undo.Outset);
        _undo.Bounds = at;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var box = Box;
        g.Clear(BackColor);
        g.Smooth().FillBox(_style, box, 6, _warning ? UiStyle.AmberWeak : UiStyle.Ink);
        float text = _lines.Fit(_text, TextWidth(Width));
        _lines.Draw(g, box.X + _style.Px(16), box.Y + ((box.Height - text) / 2), _warning ? UiStyle.Amber : Color.White);
    }

    private Rectangle Box
    {
        get
        {
            int side = _style.Px(SideMargin), top = _style.Px(TopMargin);
            return new Rectangle(side, top, Width - (side * 2), Height - top - _style.Px(BottomMargin));
        }
    }

    private int BoxHeight(float text) => Math.Max(_undo.Extent.Height, (int)MathF.Ceiling(text)) + (_style.Px(8) * 2);

    private float TextWidth(int width) =>
        width - (_style.Px(SideMargin) * 2) - _style.Px(16 + 10) - (_undo.Visible ? _undo.Extent.Width + _style.Px(16) : 0);
}
