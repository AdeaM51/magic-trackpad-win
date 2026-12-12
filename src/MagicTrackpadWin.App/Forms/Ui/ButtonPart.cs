namespace MagicTrackpadWin.App.Forms.Ui;

internal enum ButtonLook
{
    /// <summary>白地に枠。</summary>
    Plain,

    /// <summary>主ボタン（アクセント色の地）。</summary>
    Main,

    /// <summary>下線つきの文字だけ。</summary>
    Link,

    /// <summary>反映の帯の上（濃い地に枠だけ）。</summary>
    OnBand,
}

/// <summary>押すボタン。</summary>
internal sealed class ButtonPart : Button, IPart
{
    private static readonly Color BandEdge = UiStyle.Hex("#77818D");

    private readonly UiStyle _style;
    private readonly ButtonLook _look;
    private readonly bool _bold;
    private bool _hot;

    public ButtonPart(UiStyle style, string text, Action run, ButtonLook look = ButtonLook.Plain, bool bold = false)
    {
        (_style, _look, _bold) = (style, look, bold);
        Text = text;
        Outset = PartArt.OutsetOf(style);
        Click += (_, _) => run();
    }

    public Size Extent
    {
        get
        {
            var (side, height) = _look switch
            {
                ButtonLook.Link => (2.0, (13 * 1.5) + 8),
                ButtonLook.OnBand => (14.0, (13.5 * 1.5) + 8),
                _ => (14.0, (13.5 * 1.5) + 12),
            };
            int line = _look == ButtonLook.Link ? 0 : _style.Hairline;
            return new Size(UiText.Width(Text, TextFont) + ((_style.Px(side) + line) * 2), (int)MathF.Round(_style.Len(height)) + (line * 2));
        }
    }

    public Size Outset { get; }

    /// <summary>設定によって変わる、ボタンの文字。決めなければ、作ったときのまま。</summary>
    public Func<string>? Caption { get; init; }

    /// <summary>設定によって変わる、読み上げるときの名前。決めなければ、ボタンの文字。</summary>
    public Func<string>? Spoken { get; init; }

    /// <summary>出す条件。決めなければ、いつも出す。</summary>
    public Func<bool>? When { get; init; }

    public bool Wanted => When?.Invoke() ?? true;

    private Font TextFont => _style.Font(_look == ButtonLook.Link ? 13 : 13.5, _bold);

    public void Sync()
    {
        Text = Caption?.Invoke() ?? Text;
        AccessibleName = Spoken?.Invoke() ?? AccessibleName;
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
        var face = PartArt.Face(this, Outset);
        g.Clear(BackColor);
        var state = g.Save();
        g.Smooth();
        var text = UiStyle.Ink;
        switch (_look)
        {
            case ButtonLook.Main:
                text = _style.OnAccent;
                g.FillBox(_style, face, 5, _hot ? _style.AccentHover : _style.Accent);
                break;
            case ButtonLook.OnBand:
                text = Color.White;
                g.DrawBox(_style, face, 5, _hot ? UiStyle.Mix(UiStyle.Ink, Color.White, 0.12) : UiStyle.Ink, BandEdge);
                break;
            case ButtonLook.Link:
                text = _hot ? UiStyle.Ink : UiStyle.Ink2;
                int side = _style.Px(2), y = face.Y + (face.Height / 2) + _style.Px(8);
                using (var line = new SolidBrush(text))
                {
                    g.FillRectangle(line, face.X + side, y, face.Width - (side * 2), _style.Hairline);
                }

                break;
            default:
                g.DrawBox(_style, face, 5, _hot ? UiStyle.Face : UiStyle.Surface, UiStyle.LineStrong);
                break;
        }

        if (Focused && _style.ShowRing)
        {
            g.DrawRing(_style, face, 5, Outset.Width, _look == ButtonLook.OnBand ? Color.White : null);
        }

        g.Restore(state);
        UiText.Draw(g, Text, TextFont, face, text, TextFormatFlags.HorizontalCenter);
    }
}
