namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>白い箱に、見出し・文・入力欄・ボタンを縦に並べたもの（登録がないときの案内や、名前を入れてもらうとき）。</summary>
internal sealed class CardBlock : Block
{
    private readonly string? _title;
    private readonly string _text;
    private readonly PieceLine _buttons;
    private readonly Paragraph _titleLines;
    private readonly Paragraph _textLines;
    private readonly Paragraph _exampleLines;
    private PointF _titleAt;
    private float _textTop;
    private float _exampleTop;

    /// <param name="title">太字の見出し。なければ null（文をふつうの色で出す）。</param>
    public CardBlock(UiStyle style, string? title, string text, params IReadOnlyList<ButtonPart> buttons)
        : base(style)
    {
        (_title, _text) = (title, text);
        _buttons = new PieceLine(style, [.. buttons.Select(b => new Piece(b))], gap: 8);
        _titleLines = new Paragraph(style, 14, 21, bold: true);
        _textLines = new Paragraph(style, 14, 21);
        _exampleLines = new Paragraph(style, 12.5, 18.75);
        After = 20;
    }

    /// <summary>文の下に置く、幅いっぱいの入力欄。</summary>
    public InputPart? Input { get; init; }

    /// <summary>入力欄の下に小さく添える例。</summary>
    public string Example { get; init; } = string.Empty;

    protected override IEnumerable<IPart> Parts => Input is null ? _buttons.Parts : _buttons.Parts.Prepend(Input);

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        var s = Style;
        float side = s.Hairline + s.Len(24), end = s.Hairline + s.Len(26), left = x + side, inner = width - (side * 2);
        var outside = a.Ground;
        a.Ground = UiStyle.Surface;
        _titleAt = new PointF(left, y + end);
        _textTop = _titleAt.Y + (_title is null ? 0 : _titleLines.Fit(_title, inner) + s.Len(4));
        float bottom = _textTop + _textLines.Fit(_text, inner);
        if (Input is not null)
        {
            a.Place(Input, left, bottom + s.Len(12), inner);
            _exampleTop = bottom + s.Len(12 + 6) + Input.Extent.Height;
            bottom = _exampleTop + _exampleLines.Fit(Example, inner);
        }

        float buttons = _buttons.Fit(inner).Height;
        _buttons.Arrange(a, left, bottom + s.Len(16));
        a.Ground = outside;
        return bottom + s.Len(16) + buttons + end - y;
    }

    public override void Paint(Graphics g)
    {
        var state = g.Save();
        g.Smooth().DrawBox(Style, Rectangle.Round(Area), 7, UiStyle.Surface, UiStyle.Line);
        g.Restore(state);
        _titleLines.Draw(g, _titleAt.X, _titleAt.Y, UiStyle.Ink);
        _textLines.Draw(g, _titleAt.X, _textTop, _title is null ? UiStyle.Ink : UiStyle.Ink2);
        _exampleLines.Draw(g, _titleAt.X, _exampleTop, UiStyle.Ink2);
    }
}
