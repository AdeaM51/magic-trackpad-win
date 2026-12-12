namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>行に添える補足。</summary>
/// <param name="Warning">注意の色で出すか。</param>
internal sealed record Note(string Text, bool Warning = false)
{
    public Color Color => Warning ? UiStyle.Amber : UiStyle.Ink2;
}

/// <summary>白い箱の中の1行。</summary>
internal abstract class RowBlock(UiStyle style) : Block(style)
{
    /// <summary>上の区切りの線の太さ（画素）。いちばん上の行では 0。まとまりが決める。</summary>
    public float Border { get; set; }

    /// <summary>左から下げる量（拡大率100%のとき）。1つの操作に行がいくつもあるとき、2行目からを下げて、ひと組に見せる。</summary>
    public double Indent { get; set; }
}

/// <summary>ふつうの行。左に図、中央に名前と補足、右に操作の部品。</summary>
internal sealed class Row : RowBlock
{
    /// <summary>名前と補足の幅がこれより狭くなるときは、右の部品を下の段に送る（拡大率100%のとき）。</summary>
    private const int MinTextWidth = 140;

    private readonly string _label;
    private readonly Paragraph _name;
    private readonly Paragraph _noteLines;
    private readonly PieceLine _controls;
    private readonly PieceLine _under;
    private Note? _note;
    private PointF _nameAt;
    private RectangleF _figureAt;

    /// <param name="controls">右の端に並べるもの。</param>
    /// <param name="under">名前の下に並べるもの（文の中に選択肢などを置くとき）。</param>
    /// <param name="quiet">右の端の文を、補足と同じ小さい灰色の文字にするか。</param>
    public Row(UiStyle style, string label, IReadOnlyList<Piece>? controls = null, IReadOnlyList<Piece>? under = null, bool quiet = false)
        : base(style)
    {
        _label = label;
        _name = new Paragraph(style, 14, 21);
        _noteLines = new Paragraph(style, 12.5, 18.75);
        _controls = quiet ? new PieceLine(style, controls ?? [], px: 12.5, color: UiStyle.Ink2) : new PieceLine(style, controls ?? []);
        _under = new PieceLine(style, under ?? [], gap: 4, px: 12.5, color: UiStyle.Ink2);
    }

    /// <summary>左に描く図。なければ null。</summary>
    public GestureShape? Figure { get; set; }

    /// <summary>Windows が受け持つ操作の行か（低い行にして、図を小さく・灰色にする）。</summary>
    public bool ByWindows { get; init; }

    /// <summary>名前の下の補足。出さないときは null を返す。</summary>
    public Func<Note?>? Note { get; init; }

    protected override IEnumerable<IPart> Parts => _under.Parts.Concat(_controls.Parts);

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        var s = Style;
        float padY = s.Len(ByWindows ? 6 : 9), gap = s.Len(16), left = x + gap + s.Len(Indent), right = x + width - gap;
        float figure = Figure is null ? 0 : s.Len(ByWindows ? 48 : 84), textX = left + (figure > 0 ? figure + gap : 0);
        _note = Note?.Invoke();

        var controls = _controls.Fit(float.MaxValue);
        float textWidth = right - textX - (controls.Width > 0 ? controls.Width + gap : 0);
        float needed = Math.Min(s.Len(MinTextWidth), Math.Max(UiText.Width(_label, s.Font()), _note is null ? 0 : UiText.Width(_note.Text, s.Font(12.5))));
        bool stacked = controls.Width > 0 && textWidth < needed;
        if (stacked)
        {
            textWidth = right - textX;
            controls = _controls.Fit(textWidth);
        }

        float name = _name.Fit(_label, textWidth), under = _under.Fit(textWidth).Height;
        float text = name + under + (_note is { } note ? _noteLines.Fit(note.Text, textWidth) : 0);
        float inner = stacked ? text + s.Len(6) + controls.Height : Math.Max(text, controls.Height);
        float height = Math.Max(s.Len(ByWindows ? 44 : 50), Border + (padY * 2) + Math.Max(inner, figure * 2 / 3));

        float middle = y + Border + ((height - Border) / 2);
        _figureAt = new RectangleF(left, middle - (figure / 3), figure, figure * 2 / 3);
        _nameAt = new PointF(textX, stacked ? middle - (inner / 2) : middle - (text / 2));
        _under.Arrange(a, textX, _nameAt.Y + name);
        _controls.Arrange(a, stacked ? textX : right - controls.Width, stacked ? _nameAt.Y + text + s.Len(6) : middle - (controls.Height / 2));
        return height;
    }

    public override void Paint(Graphics g)
    {
        if (Figure is { } shape)
        {
            GestureFigure.Draw(g, shape, _figureAt, ByWindows ? GestureFigure.Gray : Style.Accent);
        }

        _name.Draw(g, _nameAt.X, _nameAt.Y, UiStyle.Ink);
        float noteTop = _nameAt.Y + _name.Height;
        if (_under.Size.Height > 0)
        {
            _under.Paint(g);
            noteTop += _under.Size.Height;
        }

        if (_note is { } note)
        {
            _noteLines.Draw(g, _nameAt.X, noteTop, note.Color);
        }

        _controls.Paint(g);
    }
}

/// <summary>スライダーの行。名前・スライダー・値を横に並べる。</summary>
internal sealed class SlideRow : RowBlock
{
    /// <summary>スライダーがこれより短くなるときは、下の段に送る（拡大率100%のとき）。</summary>
    private const int MinSlider = 120;

    private readonly string _label;
    private readonly SliderPart _slider;
    private readonly string? _help;
    private readonly Paragraph _name;
    private readonly Paragraph _helpLines;
    private RectangleF _valueAt;
    private float _helpTop;

    /// <param name="help">下に添える補足。なければ null。</param>
    public SlideRow(UiStyle style, string label, SliderPart slider, string? help = null)
        : base(style)
    {
        (_label, _slider, _help) = (label, slider, help);
        _name = new Paragraph(style, 14, 21);
        _helpLines = new Paragraph(style, 12.5, 18.75);
        slider.Moved += () => slider.Sheet()?.Repaint(_valueAt);
    }

    protected override IEnumerable<IPart> Parts => [_slider];

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        var s = Style;
        float gap = s.Len(16), left = x + gap + s.Len(Indent), inner = x + width - gap - left, names = s.Len(8.5 * 14), values = Math.Max(s.Len(2.6 * 14), _slider.ValueWidth(s.Font(14, bold: true)));
        float room = inner - names - values - (gap * 2), top = y + Border + s.Len(10);
        bool stacked = room < s.Len(MinSlider);
        float line = Math.Max(_name.Fit(_label, stacked ? inner - values - gap : names), s.Len(21)), bottom = top + line;
        if (stacked)
        {
            a.Place(_slider, left, bottom + s.Len(4), inner);
            bottom += s.Len(4) + _slider.Extent.Height;
        }
        else
        {
            a.Place(_slider, left + names + gap, top + ((line - _slider.Extent.Height) / 2), room);
        }

        _valueAt = new RectangleF(left + inner - values, top, values, line);
        _helpTop = bottom + s.Len(2);
        return bottom + (_help is null ? 0 : s.Len(2) + _helpLines.Fit(_help, inner)) + s.Len(10) - y;
    }

    public override void Paint(Graphics g)
    {
        float left = Area.X + Style.Len(16 + Indent);
        _name.Draw(g, left, _valueAt.Y, UiStyle.Ink);
        UiText.Draw(g, _slider.ValueText, Style.Font(14, bold: true), _valueAt, UiStyle.Ink, TextFormatFlags.Right);
        if (_help is not null)
        {
            _helpLines.Draw(g, left, _helpTop, UiStyle.Ink2);
        }
    }
}

/// <summary>名前と補足の下に、幅いっぱいの入力欄を置く行（長い文字を入れる項目）。</summary>
internal sealed class WideRow : RowBlock
{
    private readonly string _label;
    private readonly InputPart _input;
    private readonly string? _help;
    private readonly Paragraph _name;
    private readonly Paragraph _helpLines;

    public WideRow(UiStyle style, string label, InputPart input, string? help = null)
        : base(style)
    {
        (_label, _input, _help) = (label, input, help);
        _name = new Paragraph(style, 14, 21);
        _helpLines = new Paragraph(style, 12.5, 18.75);
    }

    protected override IEnumerable<IPart> Parts => [_input];

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        var s = Style;
        float left = x + s.Len(16 + Indent), inner = x + width - s.Len(16) - left;
        float text = _name.Fit(_label, inner) + _helpLines.Fit(_help ?? string.Empty, inner);
        a.Place(_input, left, y + Border + s.Len(9) + text + s.Len(6), inner);
        return Border + s.Len(9 + 6 + 12) + text + _input.Extent.Height;
    }

    public override void Paint(Graphics g)
    {
        float left = Area.X + Style.Len(16 + Indent), top = Area.Y + Border + Style.Len(9);
        _name.Draw(g, left, top, UiStyle.Ink);
        _helpLines.Draw(g, left, top + _name.Height, UiStyle.Ink2);
    }
}

/// <summary>どれか1つを選ぶ行（「3本指で動かす」）。左に図、右に区分ボタンと説明を縦に置く。</summary>
internal sealed class PickRow : RowBlock
{
    private readonly PickGroup _pick;
    private readonly Func<string> _help;
    private readonly Func<Note?> _hint;
    private readonly ButtonPart _link;
    private readonly Paragraph _name;
    private readonly Paragraph _helpLines;
    private readonly Paragraph _hintLines;
    private (GestureShape Shape, bool Gray)? _figure;
    private Note? _shownHint;
    private RectangleF _figureAt;
    private PointF _textAt;
    private float _helpTop;

    /// <param name="help">選んだものの説明。</param>
    /// <param name="hint">説明の下に出す注意。出さないときは null を返す。</param>
    /// <param name="link">注意の下に置くボタン。注意が出ている間だけ出す。</param>
    public PickRow(UiStyle style, PickGroup pick, Func<string> help, Func<Note?> hint, ButtonPart link)
        : base(style)
    {
        (_pick, _help, _hint, _link) = (pick, help, hint, link);
        _name = new Paragraph(style, 14, 21);
        _helpLines = new Paragraph(style, 12.5, 18.75);
        _hintLines = new Paragraph(style, 12.5, 18.75);
    }

    /// <summary>区分ボタンの上に出す名前。まとまりの見出しと同じときは付けない。</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>左に描く図と、指を灰色にするか。図を出さないときは null。</summary>
    public Func<(GestureShape Shape, bool Gray)>? Figure { get; init; }

    /// <summary>図を大きく出すか。</summary>
    public bool Large { get; init; }

    protected override IEnumerable<IPart> Parts => [_pick, _link];

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        var s = Style;
        _figure = Figure?.Invoke();
        _shownHint = _hint();
        float pad = s.Len(Large ? 16 : 9), figure = _figure is null ? 0 : s.Len(Large ? 150 : 84), left = x + s.Len(16 + Indent);
        float textX = left + (figure > 0 ? figure + s.Len(Large ? 22 : 16) : 0), inner = x + width - s.Len(16) - textX;

        float name = _name.Fit(Label, inner), pickTop = name + (name > 0 ? s.Len(6) : 0), helpTop = pickTop + _pick.Extent.Height + s.Len(9);
        float hintTop = helpTop + _helpLines.Fit(_help(), inner), text = hintTop + _hintLines.Fit(_shownHint?.Text ?? string.Empty, inner);
        float linkTop = text + s.Len(2);
        text = _shownHint is null ? text : linkTop + _link.Extent.Height;

        float content = Math.Max(text, figure * 2 / 3), middle = y + Border + pad + (content / 2);
        _figureAt = new RectangleF(left, middle - (figure / 3), figure, figure * 2 / 3);
        _textAt = new PointF(textX, middle - (text / 2));
        _helpTop = _textAt.Y + helpTop;
        a.Place(_pick, textX, _textAt.Y + pickTop);
        if (_shownHint is not null)
        {
            a.Place(_link, textX - s.Len(2), _textAt.Y + linkTop);
        }

        return Border + (pad * 2) + content;
    }

    public override void Paint(Graphics g)
    {
        if (_figure is { } figure)
        {
            GestureFigure.Draw(g, figure.Shape, _figureAt, figure.Gray ? GestureFigure.Gray : Style.Accent);
        }

        _name.Draw(g, _textAt.X, _textAt.Y, UiStyle.Ink);
        _helpLines.Draw(g, _textAt.X, _helpTop, UiStyle.Ink2);
        _hintLines.Draw(g, _textAt.X, _helpTop + _helpLines.Height, _shownHint?.Color ?? UiStyle.Ink2);
    }
}

/// <summary>見出しと、行を入れる白い箱。出す行が1つもなければ、見出しごと出さない。</summary>
internal sealed class Group : Block
{
    private readonly string? _title;
    private readonly IReadOnlyList<Block> _rows;
    private readonly Paragraph _titleLines;
    private readonly Paragraph _noteLines;
    private RectangleF _box;
    private float _headerTop;

    /// <param name="title">見出し。なければ null。</param>
    /// <param name="rows">行（<see cref="RowBlock"/>）と、中身が入れ替わる場所。</param>
    public Group(UiStyle style, string? title, params IReadOnlyList<Block> rows)
        : base(style)
    {
        (_title, _rows) = (title, rows);
        _titleLines = new Paragraph(style, 14, 21, bold: true);
        _noteLines = new Paragraph(style, 12.5, 18.75);
        After = 20;
    }

    /// <summary>設定によって変わる見出し。決めなければ、作ったときのまま。</summary>
    public Func<string>? Caption { get; init; }

    /// <summary>見出しの下の補足。出さないときは null を返す。</summary>
    public Func<string?>? Note { get; init; }

    /// <summary>見出しの右の端に置く部品。</summary>
    public IPart? Side { get; init; }

    private string? Title => Caption?.Invoke() ?? _title;

    public override IEnumerable<Block> Children => _rows;

    protected override IEnumerable<IPart> Parts => Side is null ? [] : [Side];

    protected override bool OnSync()
    {
        base.OnSync();
        return ShownRows().Any();
    }

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        int edge = Style.Hairline;
        float top = y + (Title is { } title ? ArrangeHeader(a, title, x, y, width) : 0), bottom = top + edge;
        bool first = true;
        var outside = a.Ground;
        a.Ground = UiStyle.Surface;
        foreach (var row in ShownRows())
        {
            row.Border = first ? 0 : edge;
            bottom += row.Arrange(a, x + edge, bottom, width - (edge * 2));
            first = false;
        }

        a.Ground = outside;
        _box = new RectangleF(x, top, width, bottom + edge - top);
        return _box.Bottom - y;
    }

    public override void Paint(Graphics g)
    {
        if (Title is not null)
        {
            float left = Area.X + Style.Len(2);
            _titleLines.Draw(g, left, _headerTop, UiStyle.Ink);
            _noteLines.Draw(g, left, _headerTop + _titleLines.Height, UiStyle.Ink2);
        }

        var state = g.Save();
        g.Smooth().DrawBox(Style, Rectangle.Round(_box), 7, UiStyle.Surface, UiStyle.Line);
        g.Restore(state);
        using var line = new SolidBrush(UiStyle.Line);
        foreach (var row in ShownRows())
        {
            if (row.Border > 0)
            {
                float from = row.Indent > 0 ? Style.Len(16 + row.Indent) : 0; // 下げた行の線は、名前の左にそろえる
                g.FillRectangle(line, MathF.Round(row.Area.X + from), MathF.Round(row.Area.Y), MathF.Round(row.Area.Width - from), row.Border);
            }

            row.Paint(g);
        }
    }

    /// <summary>見出しを置いて、箱までの高さを返す。右の部品とは下の端をそろえる。</summary>
    private float ArrangeHeader(Arranger a, string title, float x, float y, float width)
    {
        float side = Side is null ? 0 : Side.Extent.Width + Style.Len(16), inner = width - Style.Len(4) - side;
        float text = _titleLines.Fit(title, inner) + _noteLines.Fit(Note?.Invoke() ?? string.Empty, inner);
        float height = Math.Max(text, Side?.Extent.Height ?? 0);
        _headerTop = y + height - text;
        if (Side is not null)
        {
            a.Place(Side, x + width - Style.Len(2) - Side.Extent.Width, y + height - Side.Extent.Height);
        }

        return height + Style.Len(7);
    }

    private IEnumerable<RowBlock> ShownRows() => RowsIn(_rows);

    private static IEnumerable<RowBlock> RowsIn(IEnumerable<Block> blocks) =>
        blocks.Where(b => b.Shown).SelectMany(b => b is RowBlock row ? [row] : RowsIn(b.Children));
}
