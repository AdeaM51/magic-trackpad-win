namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>横に並べるもの1つ。操作の部品か、短い文。</summary>
internal sealed class Piece
{
    private readonly Func<string>? _text;

    public Piece(IPart part) => Part = part;

    public Piece(Func<string> text) => _text = text;

    public Piece(string text)
        : this(() => text)
    {
    }

    public IPart? Part { get; }

    /// <summary>左のものとの間（拡大率100%のとき）。決めなければ、並べる側の間隔。</summary>
    public double? Before { get; init; }

    /// <summary>文の色。決めなければ、並べる側の色。</summary>
    public Func<Color>? Color { get; init; }

    /// <summary>いちばん狭いときの幅（画素）。上下の行で文の幅をそろえるときに使う。決めると、文が空でも場所を空ける。</summary>
    public int MinWidth { get; init; }

    public bool Wanted => Part?.Wanted ?? (Text.Length > 0 || MinWidth > 0);

    public string Text => _text?.Invoke() ?? string.Empty;
}

/// <summary>部品と短い文を横に並べる。幅に入らなければ、次の行へ送る。</summary>
/// <param name="gap">間隔（拡大率100%のとき）。</param>
/// <param name="px">文の文字の大きさ（拡大率100%のとき）。</param>
/// <param name="color">文の色。</param>
internal sealed class PieceLine(UiStyle style, IReadOnlyList<Piece> pieces, double gap = 10, double px = 14, Color? color = null)
{
    private readonly List<(Piece Piece, string Text, RectangleF Area)> _items = [];

    public IEnumerable<IPart> Parts => pieces.Select(p => p.Part).OfType<IPart>();

    /// <summary>並べたときの大きさ。出すものがなければ 0。</summary>
    public SizeF Size { get; private set; }

    /// <summary>幅に合わせて並べ方を決める。</summary>
    public SizeF Fit(float width)
    {
        _items.Clear();
        float x = 0, y = 0, right = 0, rowHeight = 0;
        int rowStart = 0;
        foreach (var piece in pieces.Where(p => p.Wanted))
        {
            string text = piece.Part is null ? piece.Text : string.Empty;
            SizeF size = piece.Part is { } part ? part.Extent : new SizeF(Math.Max(piece.MinWidth, UiText.Width(text, style.Font(px))), style.Len(px * 1.5));
            float space = _items.Count == rowStart ? 0 : style.Len(piece.Before ?? gap);
            if (space > 0 && x + space + size.Width > width)
            {
                CenterRow(rowStart, y, rowHeight);
                y += rowHeight + style.Len(4);
                (x, space, rowHeight, rowStart) = (0, 0, 0, _items.Count);
            }

            _items.Add((piece, text, new RectangleF(x + space, y, size.Width, size.Height)));
            x += space + size.Width;
            right = Math.Max(right, x);
            rowHeight = Math.Max(rowHeight, size.Height);
        }

        CenterRow(rowStart, y, rowHeight);
        return Size = new SizeF(right, y + rowHeight);
    }

    /// <summary>最後に <see cref="Fit"/> した形で置く。</summary>
    public void Arrange(Arranger a, float x, float y)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            var (piece, text, area) = _items[i];
            area.Offset(x, y);
            _items[i] = (piece, text, area);
            if (piece.Part is { } part)
            {
                a.Place(part, area.X, area.Y);
            }
        }
    }

    public void Paint(Graphics g)
    {
        foreach (var (piece, text, area) in _items)
        {
            if (piece.Part is null)
            {
                UiText.Draw(g, text, style.Font(px), area with { Width = area.Width + 2 }, piece.Color?.Invoke() ?? color ?? UiStyle.Ink);
            }
        }
    }

    private void CenterRow(int from, float y, float height)
    {
        for (int i = from; i < _items.Count; i++)
        {
            var (piece, text, area) = _items[i];
            _items[i] = (piece, text, area with { Y = y + ((height - area.Height) / 2) });
        }
    }
}
