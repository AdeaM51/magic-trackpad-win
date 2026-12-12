namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>「一覧」の左に並ぶ操作1つ。</summary>
/// <param name="Section">小見出し（指の本数）。前の項目と同じなら、続けて並べる。</param>
internal sealed record GestureListItem(string Section, string Name);

/// <summary>操作の一覧（「ジェスチャ」の「一覧」の左側）。本数ごとの小見出しと、操作の名前・要約を縦に並べる。</summary>
internal sealed class GestureList : PickGroup
{
    private const int Edge = 7;
    private const int SectionHeight = 32;
    private const int ItemHeight = 48;

    private readonly IReadOnlyList<GestureListItem> _items;
    private readonly Func<int, (string Summary, bool ByWindows)> _state;
    private readonly int[] _tops;

    /// <param name="state">操作の番号から、いまの要約と、Windows が受け持っているかを返す関数。</param>
    public GestureList(UiStyle style, IReadOnlyList<GestureListItem> items, Func<int, (string Summary, bool ByWindows)> state, Func<int> get, Action<int> set)
        : base(style, "操作", [.. items.Select(i => i.Name)], get, set)
    {
        (_items, _state) = (items, state);
        _tops = new int[items.Count];
        int y = Edge;
        for (int i = 0; i < items.Count; i++)
        {
            y += StartsSection(i) ? SectionHeight : 0;
            _tops[i] = y;
            y += ItemHeight;
        }

        Extent = new Size(0, style.Px(y + Edge));
    }

    /// <summary>幅は置く場所に合わせる。</summary>
    public override Size Extent { get; }

    protected override void OnSync()
    {
        foreach (var item in Items)
        {
            item.AccessibleDescription = _state(item.Index).Summary;
        }

        Invalidate(true);
    }

    protected override Rectangle AreaOf(int index)
    {
        int side = Style.Px(Edge), top = Style.Px(_tops[index]);
        return new Rectangle(side, top, Width - (side * 2), Style.Px(_tops[index] + ItemHeight) - top);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var state = g.Save();
        g.Smooth().DrawBox(Style, ClientRectangle, 7, UiStyle.Surface, UiStyle.Line);
        g.Restore(state);
        for (int i = 0; i < _items.Count; i++)
        {
            if (StartsSection(i))
            {
                var at = new RectangleF(Style.Len(Edge + 10), Style.Len(_tops[i] - SectionHeight + 6), Width, Style.Len(SectionHeight - 6));
                UiText.Draw(g, _items[i].Section, Style.Font(12.5, bold: true), at, UiStyle.Ink2);
            }
        }
    }

    protected override void PaintItem(Graphics g, PickItem item)
    {
        var s = Style;
        var all = new RectangleF(0, 0, item.Width, item.Height);
        var state = g.Save();
        g.Clear(UiStyle.Surface);
        g.Smooth();
        if (item.Checked || item.Hot)
        {
            g.FillBox(s, all, 5, item.Checked ? s.AccentWeak : UiStyle.Face);
        }

        if (item.Checked)
        {
            g.FillBox(s, new RectangleF(0, (item.Height - s.Len(20)) / 2, s.Len(3), s.Len(20)), 2, s.Accent);
        }

        if (item.Ring)
        {
            g.DrawRing(s, all, 5, 0);
        }

        g.Restore(state);
        var (summary, byWindows) = _state(item.Index);
        float left = s.Len(10), width = item.Width - (left * 2), top = (item.Height - s.Len(21 + 18)) / 2;
        UiText.Draw(g, item.Text, s.Font(14, bold: item.Checked), new RectangleF(left, top, width, s.Len(21)), byWindows ? UiStyle.Ink2 : UiStyle.Ink);
        UiText.Draw(g, summary, s.Font(12), new RectangleF(left, top + s.Len(21), width, s.Len(18)), UiStyle.Ink2);
    }

    private bool StartsSection(int index) => index == 0 || _items[index].Section != _items[index - 1].Section;
}
