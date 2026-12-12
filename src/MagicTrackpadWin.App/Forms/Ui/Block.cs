namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>並べる作業の1回分。どの部品をどこに置くかを集める。</summary>
/// <param name="ground">面の地の色。</param>
internal sealed class Arranger(Color ground)
{
    private readonly Dictionary<IPart, (Rectangle Area, Color Ground)> _places = [];

    /// <summary>いま並べている所の地の色（白い箱の中では白）。置いた部品の、外側の余白の色になる。</summary>
    public Color Ground { get; set; } = ground;

    /// <summary>見える部分の左上を決めて置く。大きさを省くと、部品が決めた大きさ。</summary>
    public void Place(IPart part, float x, float y, float? width = null, float? height = null)
    {
        int w = width is { } ww ? (int)MathF.Round(ww) : part.Extent.Width;
        int h = height is { } hh ? (int)MathF.Round(hh) : part.Extent.Height;
        var area = new Rectangle((int)MathF.Round(x), (int)MathF.Round(y), w, h);
        area.Inflate(part.Outset);
        _places[part] = (area, Ground);
    }

    /// <summary>部品を置く場所（外側の余白を含む）と、そこの地の色。置かないものは null。</summary>
    public (Rectangle Area, Color Ground)? Find(IPart part) => _places.TryGetValue(part, out var place) ? place : null;
}

/// <summary>
/// 面に並べる、窓を持たない軽い部品（見出し・まとまり・行・文）。
/// 場所は画素で、小数のまま積み重ね、描くときに丸める。
/// </summary>
internal abstract class Block(UiStyle style)
{
    protected UiStyle Style { get; } = style;

    /// <summary>出す条件。なければ、いつも出す。</summary>
    public Func<bool>? When { get; set; }

    /// <summary>下との間（拡大率100%のとき）。</summary>
    public double After { get; init; }

    public bool Shown { get; private set; }

    public RectangleF Area { get; private set; }

    /// <summary>この中に並べるもの。</summary>
    public virtual IEnumerable<Block> Children => [];

    /// <summary>この中に直接置く、操作の部品。</summary>
    protected virtual IEnumerable<IPart> Parts => [];

    /// <summary>この中の操作の部品すべて（Tab で進む順）。</summary>
    public IEnumerable<IPart> AllParts() => Parts.Concat(Children.SelectMany(c => c.AllParts()));

    /// <summary>いまの設定を映して、出すかどうかを決める。</summary>
    public void Sync() => Shown = (When?.Invoke() ?? true) && OnSync();

    /// <summary>場所を決めて、高さ（画素）を返す。</summary>
    public float Arrange(Arranger a, float x, float y, float width)
    {
        float height = OnArrange(a, x, y, width);
        Area = new RectangleF(x, y, width, height);
        return height;
    }

    public virtual void Paint(Graphics g)
    {
        foreach (var c in Children.Where(c => c.Shown))
        {
            c.Paint(g);
        }
    }

    /// <summary>中のものにいまの設定を映す。出すものがなければ false。</summary>
    protected virtual bool OnSync()
    {
        foreach (var p in Parts)
        {
            p.Sync();
        }

        foreach (var c in Children)
        {
            c.Sync();
        }

        return true;
    }

    protected abstract float OnArrange(Arranger a, float x, float y, float width);

    /// <summary>出すものを上から順に並べて、全体の高さを返す。</summary>
    protected float Stack(Arranger a, IEnumerable<Block> blocks, float x, float y, float width)
    {
        float top = y;
        foreach (var b in blocks.Where(b => b.Shown))
        {
            y += b.Arrange(a, x, y, width) + Style.Len(b.After);
        }

        return y - top;
    }
}

/// <summary>画面のいちばん上の見出し。右の端に、ボタンや区分ボタンを置ける。</summary>
internal sealed class TitleBlock : Block
{
    private readonly Paragraph _title;
    private readonly string _text;
    private readonly PieceLine _side;
    private float _titleTop;

    public TitleBlock(UiStyle style, string text, params IPart[] side)
        : base(style)
    {
        _text = text;
        _title = new Paragraph(style, 22, 28.6, bold: true);
        _side = new PieceLine(style, [.. side.Select(p => new Piece(p))], gap: 8);
        After = 14;
    }

    protected override IEnumerable<IPart> Parts => _side.Parts;

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        var side = _side.Fit(float.MaxValue);
        float title = _title.Fit(_text, width - side.Width - Style.Len(16)), height = Math.Max(title, side.Height);
        _titleTop = y + ((height - title) / 2);
        _side.Arrange(a, x + width - side.Width, y + ((height - side.Height) / 2));
        return height;
    }

    public override void Paint(Graphics g) => _title.Draw(g, Area.X, _titleTop, UiStyle.Ink);
}

/// <summary>図・名前・説明を並べた見出し（「一覧」の右側）。狭いときは、文を図の下へ送る。</summary>
/// <param name="figure">図と、指を灰色にするか。</param>
internal sealed class FigureHead(UiStyle style, Func<(GestureShape Shape, bool Gray)> figure, string name, Func<string> help) : Block(style)
{
    /// <summary>文の幅がこれより狭くなるときは、図の下に置く（拡大率100%のとき）。</summary>
    private const int MinTextWidth = 170;

    private readonly Paragraph _name = new(style, 18, 27, bold: true);
    private readonly Paragraph _help = new(style, 12.5, 18.75);
    private RectangleF _figureAt;
    private PointF _textAt;

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        var s = Style;
        float w = s.Len(GestureFigure.Width), h = s.Len(GestureFigure.Height), side = width - w - s.Len(16);
        bool below = side < s.Len(MinTextWidth);
        float inner = below ? width : side, text = _name.Fit(name, inner) + s.Len(3) + _help.Fit(help(), inner);
        float height = below ? h + s.Len(10) + text : Math.Max(h, text);
        _figureAt = new RectangleF(x, below ? y : y + ((height - h) / 2), w, h);
        _textAt = below ? new PointF(x, y + h + s.Len(10)) : new PointF(x + w + s.Len(16), y + ((height - text) / 2));
        return height;
    }

    public override void Paint(Graphics g)
    {
        var (shape, gray) = figure();
        GestureFigure.Draw(g, shape, _figureAt, gray ? GestureFigure.Gray : Style.Accent);
        _name.Draw(g, _textAt.X, _textAt.Y, UiStyle.Ink);
        _help.Draw(g, _textAt.X, _textAt.Y + _name.Height + Style.Len(3), UiStyle.Ink2);
    }
}

/// <summary>面に直接書く文（画面の説明など）。</summary>
internal sealed class TextBlock : Block
{
    private readonly Paragraph _lines;
    private readonly Func<string> _text;
    private readonly double _before;
    private readonly double _left;

    /// <param name="before">上との間（負なら上に寄せる）。</param>
    /// <param name="left">左から下げる量（まとまりの見出しとそろえるとき）。</param>
    public TextBlock(UiStyle style, Func<string> text, double px = 14, double lineHeight = 21, double before = 0, double left = 0)
        : base(style)
    {
        (_text, _before, _left) = (text, before, left);
        _lines = new Paragraph(style, px, lineHeight);
    }

    protected override float OnArrange(Arranger a, float x, float y, float width) =>
        Style.Len(_before) + _lines.Fit(_text(), width - Style.Len(_left));

    public override void Paint(Graphics g) => _lines.Draw(g, Area.X + Style.Len(_left), Area.Y + Style.Len(_before), UiStyle.Ink2);
}

/// <summary>面に直接置く、操作の部品1つ。</summary>
/// <param name="wide">幅いっぱいに伸ばすか。</param>
internal sealed class PartBlock(UiStyle style, IPart part, bool wide = false) : Block(style)
{
    protected override IEnumerable<IPart> Parts => [part];

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        a.Place(part, x, y, wide ? width : null);
        return part.Extent.Height;
    }

    public override void Paint(Graphics g)
    {
    }
}

/// <summary>出す条件が同じ行のまとまり（1つの操作の行など）。白い箱に入れると、1行ずつ並べたのと同じに見える。</summary>
internal sealed class RowSet(UiStyle style, params IReadOnlyList<Block> rows) : Block(style)
{
    public override IEnumerable<Block> Children => rows;

    protected override float OnArrange(Arranger a, float x, float y, float width) => Stack(a, rows, x, y, width);
}

/// <summary>設定によって中身が入れ替わる場所。鍵が変わったときだけ作り直す（キーボードの選択を失わないように）。</summary>
/// <param name="key">中身を決める鍵。</param>
/// <param name="build">鍵が変わったときに中身を作る。</param>
internal sealed class SlotBlock(UiStyle style, Func<string> key, Func<IReadOnlyList<Block>> build) : Block(style)
{
    private string? _built;
    private IReadOnlyList<Block> _blocks = [];

    public override IEnumerable<Block> Children => _blocks;

    protected override bool OnSync()
    {
        string now = key();
        if (now != _built)
        {
            (_built, _blocks) = (now, build());
        }

        base.OnSync();
        return _blocks.Any(b => b.Shown);
    }

    protected override float OnArrange(Arranger a, float x, float y, float width) => Stack(a, _blocks, x, y, width);
}
