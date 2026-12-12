namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>
/// 画面の中身を描く面。見える範囲の大きさのまま、縦にスクロールする。
/// 見出し・まとまり・行・文は面が自分で描き、操作の部品だけを子のコントロールにする。
/// </summary>
internal sealed class Sheet : ScrollableControl
{
    /// <summary>面がこれより狭いときは、中身を縮めずに右を切る（拡大率100%のとき）。</summary>
    private const int MinContentWidth = 160;

    private const int WmPaint = 0x000F;

    private readonly UiStyle _style;
    private readonly List<Block> _blocks = [];

    /// <summary>
    /// 組み替え（映し直しと並べ直し）の途中か。部品を捨てたり作ったりする間に、Windows がたまったメッセージを先に通すことがあり、
    /// 描き直しやタイマーが割り込む。途中では描かず、割り込んだ映し直しは、いまの組み替えのあとに回す。
    /// </summary>
    private bool _busy;

    /// <summary>映し直しを頼まれて、まだ済んでいないか。</summary>
    private bool _stale;

    public Sheet(UiStyle style)
    {
        _style = style;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = UiStyle.Face;
        AutoScroll = true;
    }

    /// <summary>中身のまわりの余白（拡大率100%のとき）。はじめは、窓の右側の余白。</summary>
    public Padding Room { get; set; } = new(30, 22, 30, 30);

    /// <summary>中身の高さ（画素。まわりの余白を含む）。</summary>
    public int ContentHeight => AutoScrollMinSize.Height;

    /// <summary>面の高さが余ったときに、その分だけ高くする行（ログ）。なければ null。</summary>
    public ListRow? Filler { get; set; }

    public void Add(params IReadOnlyList<Block> blocks) => _blocks.AddRange(blocks);

    /// <summary>いまの設定を映して並べ直す。キーボードの選択とスクロールの位置は変えない。</summary>
    public void Sync()
    {
        _stale = true;
        Arrange();
    }

    /// <summary>部品の大きさか、面の幅が変わったときに並べ直す。</summary>
    public void Arrange()
    {
        if (_busy)
        {
            return; // 途中で割り込んだ。映し直しなら、下の繰り返しが拾う
        }

        _busy = true;
        try
        {
            do
            {
                if (_stale)
                {
                    _stale = false;
                    foreach (var b in _blocks)
                    {
                        b.Sync();
                    }

                    AdoptParts();
                }

                PlaceParts();
            }
            while (_stale && !IsDisposed);
        }
        finally
        {
            _busy = false;
        }

        Invalidate();
    }

    /// <summary>中身の一部（場所は中身の左上が原点）を描き直す。</summary>
    public void Repaint(RectangleF area)
    {
        area.Offset(AutoScrollPosition);
        Invalidate(Rectangle.Inflate(Rectangle.Round(area), 2, 2));
    }

    /// <summary>ホイールで動かす。</summary>
    /// <param name="delta">ホイールの量（1ノッチ = 120）。</param>
    public void Wheel(int delta) =>
        OnMouseWheel(new HandledMouseEventArgs(MouseButtons.None, 0, 0, 0, delta));

    /// <summary>1画面ぶん動かす（PageUp・PageDown）。</summary>
    public void ScrollPage(bool down)
    {
        int step = Math.Max(1, ClientSize.Height - _style.Px(40));
        ScrollTo((down ? step : -step) - AutoScrollPosition.Y);
    }

    /// <summary>いちばん上まで戻す。</summary>
    public void ScrollToTop() => ScrollTo(0);

    /// <summary>部品が上の端に来るように動かす（下に開いたものを見せるとき）。</summary>
    public void ScrollTo(Control part) => ScrollTo(part.Top - AutoScrollPosition.Y - _style.Px(12));

    /// <summary>この面の部品が下の端に隠れていれば、見える所まで動かす。</summary>
    public void Reveal(Control part)
    {
        Control? own = part;
        while (own is not null && own.Parent != this)
        {
            own = own.Parent; // 入力欄のように、部品の中のコントロールを渡されたとき
        }

        if (own is not null && own.Bottom + _style.Px(12) - ClientSize.Height is > 0 and int hidden)
        {
            ScrollTo(hidden - AutoScrollPosition.Y);
        }
    }

    /// <summary>
    /// 捨てている途中は、ハンドルを作り直さない。読み上げソフトなどが、ちょうどそのとき中身を聞くと、WinForms は答えるために
    /// 消えたハンドルを作り直し、もう捨てた部品まで画面に出そうとしてエラーになる。
    /// </summary>
    protected override void CreateHandle()
    {
        if (!Disposing)
        {
            base.CreateHandle();
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmPaint && _busy)
        {
            DefWndProc(ref m); // 途中の姿は描かずに、前の絵を残す。終われば全体を描き直す
            return;
        }

        base.WndProc(ref m);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!VerticalScroll.Visible)
        {
            base.OnMouseWheel(e); // 動かす余地がない面（「一覧」の見出しなど）の上では、窓に渡して中身のほうを動かす
            return;
        }

        // 1ノッチで動く量は画素で決まっているので、拡大率を掛けて見た目の量をそろえる。
        int delta = (int)Math.Round(e.Delta * _style.Scale);
        base.OnMouseWheel(new HandledMouseEventArgs(e.Button, e.Clicks, e.X, e.Y, delta));
        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        Arrange(); // スクロールバーの要否が決まる前に、新しい幅で置き直しておく
        base.OnSizeChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        if (_busy)
        {
            return; // 場所の決まっていないものがある（ほかのアプリが、この窓を写し取ろうとしたとき）
        }

        var scrolled = AutoScrollPosition;
        g.TranslateTransform(scrolled.X, scrolled.Y);
        var clip = e.ClipRectangle;
        clip.Offset(-scrolled.X, -scrolled.Y);
        foreach (var b in _blocks.Where(b => b.Shown && b.Area.IntersectsWith(clip)))
        {
            b.Paint(g);
        }
    }

    /// <summary>中身の場所を決めて、部品を置く。</summary>
    private void PlaceParts()
    {
        if (Width == 0 || IsDisposed)
        {
            return;
        }

        SuspendLayout();
        var (a, height) = Stack();
        if (Filler is not null && height + 1 < Height)
        {
            Filler.Extra = (int)(Height - height - 1);
            (a, height) = Stack();
            Filler.Extra = 0; // 次に並べるときは、もとの高さから
        }

        var scrolled = AutoScrollPosition;
        foreach (Control c in Controls)
        {
            var place = a.Find((IPart)c);
            if (place is { } at)
            {
                at.Area.Offset(scrolled);
                c.Bounds = at.Area;
                c.BackColor = at.Ground;
            }

            c.Visible = place is not null;
            if (IsDisposed)
            {
                return; // 途中で窓が閉じた
            }
        }

        ResumeLayout(false);
        // 部品を置き終えてから決める。先に決めると、前の幅の場所にある部品のせいで、横のスクロールバーが出てしまう。
        AutoScrollMinSize = new Size(1, (int)MathF.Ceiling(height));
    }

    /// <summary>中身の場所を上から順に決める。</summary>
    /// <returns>部品の場所と、中身の高さ（画素。まわりの余白を含む）。</returns>
    private (Arranger Places, float Height) Stack()
    {
        var a = new Arranger(BackColor);
        // スクロールバーは右の余白に収まるので、出ていても中身の幅は変えない。
        float left = _style.Len(Room.Left), y = _style.Len(Room.Top), width = Math.Max(_style.Len(MinContentWidth), Width - left - _style.Len(Room.Right));
        foreach (var b in _blocks.Where(b => b.Shown))
        {
            y += b.Arrange(a, left, y, width) + _style.Len(b.After);
        }

        return (a, y + _style.Len(Room.Bottom));
    }

    private void ScrollTo(int top)
    {
        AutoScrollPosition = new Point(0, top);
        Invalidate();
    }

    /// <summary>増えた部品を子に加え、なくなった部品を捨てて、Tab の順番を付け直す。</summary>
    private void AdoptParts()
    {
        var wanted = _blocks.SelectMany(b => b.AllParts()).Cast<Control>().ToList();
        foreach (var gone in Controls.Cast<Control>().Except(wanted).ToList())
        {
            Controls.Remove(gone);
            gone.Dispose();
        }

        for (int i = 0; i < wanted.Count && !IsDisposed; i++) // 途中で窓が閉じたら、もう加えない
        {
            wanted[i].TabIndex = i;
            if (wanted[i].Parent != this)
            {
                wanted[i].Visible = false;
                Controls.Add(wanted[i]);
            }
        }
    }
}

internal static class SheetExtensions
{
    /// <summary>この部品が載っている面。まだ載っていなければ null。</summary>
    public static Sheet? Sheet(this Control control)
    {
        for (var c = control.Parent; c is not null; c = c.Parent)
        {
            if (c is Sheet sheet)
            {
                return sheet;
            }
        }

        return null;
    }
}
