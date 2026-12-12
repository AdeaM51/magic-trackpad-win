namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>記録の1行（ジェスチャの履歴・ログ）。</summary>
/// <param name="Warning">注意の色で出すか。</param>
internal sealed record ListLine(string Time, string Text, bool Warning = false)
{
    public override string ToString() => $"{Time} {Text}";
}

/// <summary>
/// 記録を1行ずつ並べた一覧。入りきらない分は、この中でスクロールする。
/// 矢印キーで行を選び、Ctrl+C でその行をコピーできる。
/// </summary>
internal sealed class LineList : ListBox, IPart
{
    private readonly UiStyle _style;
    private readonly double _px;
    private readonly int _gap;
    private readonly Color _color;

    /// <param name="px">文字の大きさ（拡大率100%のとき）。</param>
    /// <param name="lineHeight">行の高さ（拡大率100%のとき）。</param>
    /// <param name="gap">時刻と本文の間（拡大率100%のとき）。</param>
    /// <param name="color">本文の色。時刻はいつも薄い色。</param>
    public LineList(UiStyle style, string name, double px, double lineHeight, double gap, Color color)
    {
        (_style, _px, _gap, _color) = (style, px, style.Px(gap), color);
        AccessibleName = name;
        BorderStyle = BorderStyle.None;
        BackColor = UiStyle.Surface;
        Font = style.Font(px);
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = style.Px(lineHeight);
        IntegralHeight = false;
    }

    /// <summary>Ctrl+C を押したとき。選んでいる行の文字を渡す。</summary>
    public event Action<string>? CopyAsked;

    /// <summary>新しい行が下に増える一覧か。いちばん下を見ている間は、新しい行を追って動く。長い行は横にスクロールできる。</summary>
    public bool Follow
    {
        get => HorizontalScrollbar;
        init => HorizontalScrollbar = value;
    }

    public Size Extent => Size;

    public Size Outset => Size.Empty;

    /// <summary>いちばん下の行まで見えているか。</summary>
    private bool AtEnd => TopIndex + (ClientSize.Height / ItemHeight) >= Items.Count;

    public void Sync()
    {
    }

    /// <summary>行を入れ替える。見ている所と、選んでいる行は変えない。</summary>
    public void Show(IReadOnlyList<ListLine> lines)
    {
        bool stay = Follow ? AtEnd : TopIndex <= 0; // 新しい行が出る側の端を見ているか
        var (top, picked) = (Items.Count > 0 ? Items[TopIndex] : null, SelectedItem);
        BeginUpdate();
        Items.Clear();
        Items.AddRange([.. lines]);
        if (Follow)
        {
            HorizontalExtent = WidestOf(lines);
        }

        SelectedIndex = picked is null ? -1 : Items.IndexOf(picked);
        EndUpdate();
        TopIndex = stay || top is null ? (Follow ? Items.Count - 1 : 0) : Math.Max(0, Items.IndexOf(top));
    }

    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        bool end = Follow && AtEnd;
        base.SetBoundsCore(x, y, width, height, specified);
        if (end)
        {
            TopIndex = Items.Count - 1;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (Follow)
        {
            TopIndex = Items.Count - 1; // まだ画面に出ていないうちに入れた行でも、いちばん下から見せる
        }
    }

    protected override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        if (MouseButtons == MouseButtons.None && SelectedIndex < 0 && Items.Count > 0)
        {
            SelectedIndex = Follow ? Items.Count - 1 : 0; // キーボードで入ってきたとき、いまの場所が分かるように
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyData == (Keys.Control | Keys.C) && SelectedItem is ListLine line)
        {
            e.SuppressKeyPress = true;
            CopyAsked?.Invoke(line.ToString());
        }

        base.OnKeyDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        // 一覧の端まで来ていたら、画面のほうを動かす。
        if (e.Delta > 0 ? TopIndex <= 0 : AtEnd)
        {
            this.Sheet()?.Wheel(e.Delta);
            ((HandledMouseEventArgs)e).Handled = true;
            return;
        }

        base.OnMouseWheel(e);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count)
        {
            return;
        }

        var line = (ListLine)Items[e.Index];
        var ground = !e.State.HasFlag(DrawItemState.Selected) ? BackColor : Focused ? _style.AccentWeak : UiStyle.Shade;
        using (var brush = new SolidBrush(ground))
        {
            e.Graphics.FillRectangle(brush, e.Bounds);
        }

        var font = _style.Font(_px);
        int left = UiText.Width(line.Time, font) + _gap;
        var text = Rectangle.FromLTRB(e.Bounds.Left + left, e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom);
        UiText.Draw(e.Graphics, line.Time, font, e.Bounds, line.Warning ? UiStyle.Amber : UiStyle.Ink2);
        UiText.Draw(e.Graphics, line.Text, font, text, line.Warning ? UiStyle.Amber : _color);
    }

    /// <summary>いちばん長い行の幅（画素）。文字の数（全角は2つ分）で見当をつけて、長そうな行だけを測る。</summary>
    private int WidestOf(IReadOnlyList<ListLine> lines)
    {
        var font = _style.Font(_px);
        return _style.Px(4) + lines
            .OrderByDescending(l => l.Text.Sum(c => c < 128 ? 1 : 2))
            .Take(8)
            .Select(l => UiText.Width(l.Time, font) + _gap + UiText.Width(l.Text, font))
            .DefaultIfEmpty(0)
            .Max();
    }
}

/// <summary>一覧だけを入れた行（ログ）。</summary>
internal sealed class ListRow(UiStyle style, LineList list) : RowBlock(style)
{
    /// <summary>いちばん低いときの高さ（拡大率100%のとき）。</summary>
    private const int MinHeight = 240;

    /// <summary>面に余った高さ（画素）。この分だけ高くする。面が並べるときに決める。</summary>
    public int Extra { get; set; }

    protected override IEnumerable<IPart> Parts => [list];

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        float height = Style.Len(MinHeight) + Extra;
        // 右の余白は、スクロールバーが箱の端に寄るように狭くする。
        a.Place(list, x + Style.Len(14), y + Border + Style.Len(10), width - Style.Len(14 + 5), height - Style.Len(10 + 8));
        return Border + height;
    }

    public override void Paint(Graphics g)
    {
    }
}

/// <summary>左右に並べた2つの白い箱。左は触れている指を大きく映す板、右は見出しつきの一覧（「診断とログ」の上段）。</summary>
internal sealed class PadAndList : Block
{
    /// <summary>板の箱のいちばん広い幅（拡大率100%のとき）。窓を広げても、板ばかりが大きくならないように。</summary>
    private const int MaxPadBox = 440;

    /// <summary>一覧の箱のいちばん狭い幅（拡大率100%のとき）。</summary>
    private const int MinListBox = 232;

    private readonly LivePadView _pad;
    private readonly LineList _list;
    private readonly string _title;
    private readonly Paragraph _titleLines;
    private RectangleF _padBox;
    private RectangleF _listBox;

    public PadAndList(UiStyle style, LivePadView pad, string title, LineList list)
        : base(style)
    {
        (_pad, _title, _list) = (pad, title, list);
        _titleLines = new Paragraph(style, 14, 21, bold: true);
        After = 18;
    }

    protected override IEnumerable<IPart> Parts => [_pad, _list];

    protected override float OnArrange(Arranger a, float x, float y, float width)
    {
        var s = Style;
        float room = s.Hairline + s.Len(14), gap = s.Len(18);
        float left = Math.Min(Math.Min((width - gap) * 1.25f / 2.25f, width - gap - s.Len(MinListBox)), s.Len(MaxPadBox)), right = width - gap - left;
        int plate = (int)MathF.Round(left - (room * 2)), tall = LivePadView.HeightFor(plate);
        float height = tall + (room * 2), listTop = y + room + _titleLines.Fit(_title, right - (room * 2));
        _padBox = new RectangleF(x, y, left, height);
        _listBox = new RectangleF(x + left + gap, y, right, height);
        var outside = a.Ground;
        a.Ground = UiStyle.Surface;
        a.Place(_pad, x + room, y + room, plate, tall);
        a.Place(_list, _listBox.X + room, listTop, right - room - s.Len(5), y + height - s.Len(8) - listTop);
        a.Ground = outside;
        return height;
    }

    public override void Paint(Graphics g)
    {
        var state = g.Save();
        g.Smooth().DrawBox(Style, Rectangle.Round(_padBox), 7, UiStyle.Surface, UiStyle.Line);
        g.DrawBox(Style, Rectangle.Round(_listBox), 7, UiStyle.Surface, UiStyle.Line);
        g.Restore(state);
        float room = Style.Hairline + Style.Len(14);
        _titleLines.Draw(g, _listBox.X + room, _listBox.Y + room, UiStyle.Ink);
    }
}
