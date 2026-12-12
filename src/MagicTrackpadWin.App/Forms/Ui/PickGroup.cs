namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>
/// どれか1つを選ぶ部品（区分ボタン・左の項目・本数の見出し・操作の一覧）の土台。
/// 中身はラジオボタンなので、Tab で1回で入り、矢印キーで選べて、読み上げにも対応する。
/// </summary>
internal abstract class PickGroup : Control, IPart
{
    private readonly Func<int> _get;
    private readonly Action<int> _set;
    private readonly List<PickItem> _items = [];
    private bool _syncing;

    /// <param name="name">読み上げるときの名前。</param>
    protected PickGroup(UiStyle style, string name, IReadOnlyList<string> items, Func<int> get, Action<int> set)
    {
        (Style, _get, _set) = (style, get, set);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        AccessibleName = name;
        AccessibleRole = AccessibleRole.Grouping;
        SuspendLayout(); // 項目を足すたびに場所を決めようとするが、派生した部品の準備がまだなので待たせる
        for (int i = 0; i < items.Count; i++)
        {
            var item = new PickItem(this, i) { Text = items[i], TabIndex = i };
            item.CheckedChanged += (_, _) =>
            {
                if (item.Checked && !_syncing)
                {
                    _set(item.Index);
                }
            };
            _items.Add(item);
            Controls.Add(item);
        }

        ResumeLayout(false);
    }

    public abstract Size Extent { get; }

    public virtual Size Outset => Size.Empty;

    protected UiStyle Style { get; }

    protected IReadOnlyList<PickItem> Items => _items;

    public void Sync()
    {
        int index = _get();
        _syncing = true;
        for (int i = 0; i < _items.Count; i++)
        {
            _items[i].Checked = i == index;
        }

        _syncing = false;
        // キーボードの選択は、いつも選んでいる項目に合わせる。マウスで押している間は、動かすと押したことが消えるので、離すまで待つ。
        if (index >= 0 && ContainsFocus && !_items[index].Focused && MouseButtons == MouseButtons.None)
        {
            _items[index].Focus();
        }

        OnSync();
    }

    /// <summary>キーボードの選択を、選ばれている項目に移す。</summary>
    public void FocusChecked() => _items.FirstOrDefault(i => i.Checked)?.Focus();

    protected virtual void OnSync()
    {
    }

    /// <summary>項目の場所（この部品の左上が原点）。</summary>
    protected abstract Rectangle AreaOf(int index);

    /// <summary>項目1つを描く（項目の左上が原点）。</summary>
    protected abstract void PaintItem(Graphics g, PickItem item);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        for (int i = 0; i < _items.Count; i++)
        {
            _items[i].Bounds = AreaOf(i);
        }
    }

    internal sealed class PickItem : RadioButton
    {
        private readonly PickGroup _owner;

        public PickItem(PickGroup owner, int index)
        {
            (_owner, Index) = (owner, index);
            AutoSize = false;
        }

        public int Index { get; }

        /// <summary>マウスが重なっているか。</summary>
        public bool Hot { get; private set; }

        /// <summary>キーボードで選んだ印を出すか。</summary>
        public bool Ring => Focused && _owner.Style.ShowRing;

        protected override void OnMouseEnter(EventArgs e)
        {
            Hot = true;
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            Hot = false;
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            _owner.Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            _owner.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            _owner.PaintItem(e.Graphics, this);
        }
    }
}

/// <summary>区分ボタン（横に並んだ選択肢）。</summary>
internal sealed class SegmentsPart : PickGroup
{
    private const int Radius = 6;

    private readonly bool _small;
    private readonly int[] _widths;

    /// <param name="small">小さいほう（見せ方の切り替え）にするか。</param>
    public SegmentsPart(UiStyle style, string name, IReadOnlyList<string> items, Func<int> get, Action<int> set, bool small = false)
        : base(style, name, items, get, set)
    {
        _small = small;
        Outset = PartArt.OutsetOf(style);
        int side = style.Px(small ? 11 : 14);
        // 選ぶと太字になる。選び直しても幅が変わらないように、広いほうに合わせる。
        _widths = items.Select(t => Math.Max(UiText.Width(t, TextFont(false)), UiText.Width(t, TextFont(true))) + (side * 2)).ToArray();
        int line = style.Hairline;
        Extent = new Size(_widths.Sum() + (line * (items.Count + 1)), (int)MathF.Round(style.Len(((small ? 12.5 : 13.5) * 1.5) + (small ? 8 : 12))) + (line * 2));
    }

    public override Size Extent { get; }

    public override Size Outset { get; }

    private Font TextFont(bool bold) => Style.Font(_small ? 12.5 : 13.5, bold);

    protected override Rectangle AreaOf(int index)
    {
        var face = PartArt.Face(this, Outset);
        int line = Style.Hairline, left = face.X + (index == 0 ? 0 : line + _widths.Take(index).Sum() + (line * index));
        int right = index == _widths.Length - 1 ? face.Right : left + _widths[index] + (index == 0 ? line : 0) + line;
        return new Rectangle(left, face.Y, right - left, face.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (Items.Any(i => i.Ring))
        {
            e.Graphics.Smooth().DrawRing(Style, PartArt.Face(this, Outset), Radius, Outset.Width);
        }
    }

    protected override void PaintItem(Graphics g, PickItem item)
    {
        // 角が丸いのは両端だけなので、全体を描いて、この項目の分だけを見せる。
        var face = PartArt.Face(this, Outset);
        var state = g.Save();
        g.Smooth().TranslateTransform(face.X - item.Left, 0);
        var all = new RectangleF(0, 0, face.Width, face.Height);
        var fill = item.Checked ? Style.AccentWeak : item.Hot ? UiStyle.Face : UiStyle.Surface;
        g.DrawBox(Style, all, Radius, fill, UiStyle.LineStrong);
        g.Restore(state);
        int line = Style.Hairline, left = item.Index == 0 ? line : 0, right = item.Width - line;
        if (item.Index < _widths.Length - 1)
        {
            using var divider = new SolidBrush(UiStyle.Line);
            g.FillRectangle(divider, right, line, line, item.Height - (line * 2));
        }

        UiText.Draw(g, item.Text, TextFont(item.Checked), new RectangleF(left, 0, right - left, item.Height), item.Checked ? Style.AccentText : UiStyle.Ink, TextFormatFlags.HorizontalCenter);
    }
}

/// <summary>指の本数の見出し（●1本指 ●●2本指 …）。</summary>
internal sealed class FingerTabs : PickGroup
{
    public FingerTabs(UiStyle style, Func<int> get, Action<int> set)
        : base(style, "指の本数", ["1本指", "2本指", "3本指", "4本指"], get, set)
    {
        Extent = new Size(0, style.Px(42));
    }

    /// <summary>幅は置く場所に合わせる。</summary>
    public override Size Extent { get; }

    protected override Rectangle AreaOf(int index)
    {
        int left = Width * index / Items.Count, right = Width * (index + 1) / Items.Count;
        return new Rectangle(left, 0, right - left, Height);
    }

    protected override void PaintItem(Graphics g, PickItem item)
    {
        var s = Style;
        if (item.Hot && !item.Checked)
        {
            g.Clear(UiStyle.Shade);
        }

        var color = item.Checked || item.Hot ? UiStyle.Ink : UiStyle.Ink2;
        var font = s.Font(14, bold: item.Checked);
        int fingers = item.Index + 1;
        float dot = s.Len(8), gap = s.Len(3), dots = (dot * fingers) + (gap * (fingers - 1)), text = UiText.Width(item.Text, font);
        float x = (item.Width - dots - s.Len(9) - text) / 2, middle = (item.Height - s.Len(3)) / 2;
        using (var line = new SolidBrush(UiStyle.LineStrong))
        {
            g.FillRectangle(line, 0, item.Height - s.Hairline, item.Width, s.Hairline);
        }

        if (item.Checked)
        {
            using var mark = new SolidBrush(s.Accent);
            g.FillRectangle(mark, 0, item.Height - s.Px(3), item.Width, s.Px(3));
        }

        var state = g.Save();
        g.Smooth();
        using (var brush = new SolidBrush(color))
        {
            for (int i = 0; i < fingers; i++)
            {
                g.FillCircle(brush, x + (dot / 2) + (i * (dot + gap)), middle, dot / 2);
            }
        }

        if (item.Ring)
        {
            g.DrawRing(s, new RectangleF(0, 0, item.Width, item.Height - s.Px(3)), 5, -s.Px(1));
        }

        g.Restore(state);
        UiText.Draw(g, item.Text, font, new RectangleF(x + dots + s.Len(9), 0, text + 2, middle * 2), color);
    }
}

/// <summary>窓の左の項目。</summary>
internal sealed class NavList : PickGroup
{
    /// <summary>マウスを重ねたときの地。</summary>
    public static readonly Color HotBack = UiStyle.Hex("#E1E4E8");

    private readonly IReadOnlyList<Glyph> _glyphs;

    /// <param name="items">項目の名前と絵。</param>
    public NavList(UiStyle style, IReadOnlyList<(string Text, Glyph Glyph)> items, Func<int> get, Action<int> set)
        : base(style, "項目", [.. items.Select(i => i.Text)], get, set)
    {
        _glyphs = [.. items.Select(i => i.Glyph)];
        Extent = new Size(style.Px(192), AreaOf(items.Count - 1).Bottom);
    }

    public override Size Extent { get; }

    protected override Rectangle AreaOf(int index)
    {
        int top = Style.Px(index * 40), bottom = Style.Px((index * 40) + 38);
        return new Rectangle(0, top, Width, bottom - top);
    }

    protected override void PaintItem(Graphics g, PickItem item)
    {
        var s = Style;
        var state = g.Save();
        g.Smooth();
        var all = new RectangleF(0, 0, item.Width, item.Height);
        if (item.Checked || item.Hot)
        {
            g.FillBox(s, all, 5, item.Checked ? UiStyle.Surface : HotBack);
        }

        if (item.Checked)
        {
            g.FillBox(s, new RectangleF(0, s.Len(11), s.Len(3), s.Len(16)), 2, s.Accent);
        }

        if (item.Ring)
        {
            g.DrawRing(s, all, 5, 0);
        }

        g.Restore(state);
        Glyphs.Draw(g, _glyphs[item.Index], s.Px(12), (item.Height - s.Len(18)) / 2, s.Scale, UiStyle.Ink);
        int text = s.Px(12 + 18 + 11);
        UiText.Draw(g, item.Text, s.Font(14, bold: item.Checked), new RectangleF(text, 0, item.Width - text - s.Px(8), item.Height), UiStyle.Ink);
    }
}
