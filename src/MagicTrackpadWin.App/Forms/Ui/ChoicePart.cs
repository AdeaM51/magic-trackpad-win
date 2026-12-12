using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>選択肢の1つ。閉じた箱には短い名前、開いた一覧には説明つきの長い名前を出す。</summary>
internal readonly record struct Choice(string Short, string Long)
{
    public static Choice Of(Enum value) => new(JapaneseEnumConverter.GetShortLabel(value), JapaneseEnumConverter.GetLabel(value));
}

internal enum ChoiceLook
{
    /// <summary>枠つきの箱。</summary>
    Box,

    /// <summary>ふだんは文字だけ。マウスを重ねるか、キーボードで選ぶと枠が出る。</summary>
    Quiet,

    /// <summary><see cref="Quiet"/> の、補足の文の中に置く小さいほう。</summary>
    QuietSmall,
}

/// <summary>選択肢（押すと一覧が開く）。</summary>
internal sealed class ChoicePart : Control, IPart
{
    private const int TextLeft = 13;
    private const int ArrowRight = 8;

    private readonly UiStyle _style;
    private readonly IReadOnlyList<Choice> _choices;
    private readonly Func<int> _get;
    private readonly Action<int> _set;
    private readonly ChoiceLook _look;
    private readonly Func<string>? _caption;
    private readonly DropList _list;

    /// <param name="name">読み上げるときの名前。</param>
    /// <param name="get">いま選んでいるものの番号。どれでもなければ -1。</param>
    /// <param name="caption">閉じているときに出す文字。決めなければ、選んでいるものの短い名前。</param>
    public ChoicePart(UiStyle style, string name, IReadOnlyList<Choice> choices, Func<int> get, Action<int> set, ChoiceLook look = ChoiceLook.Box, Func<string>? caption = null)
    {
        (_style, _choices, _get, _set, _look, _caption) = (style, choices, get, set, look, caption);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        // 枠が出る部品は、枠の分を外側の余白として持つ（文字の位置をふつうの文とそろえるため）。
        // 補足の文の中では、すぐ右にキーの表示が続くので、その間隔（4）より広くしない。
        Outset = look switch
        {
            ChoiceLook.Box => PartArt.OutsetOf(style),
            ChoiceLook.Quiet => new Size(style.Px(7), style.Px(4)),
            _ => new Size(style.Px(4), style.Px(2)),
        };
        _list = new DropList(this) { AccessibleName = name, Font = TextFont, ItemHeight = style.Px(29) };
        _list.Items.AddRange([.. choices.Select(c => c.Long)]);
        _list.DropDownWidth = Math.Max(style.Px(190), choices.Max(c => UiText.Width(c.Long, style.Font(13.5, bold: true))) + style.Px(TextLeft * 2));
        Controls.Add(_list);
    }

    public Size Extent => _look == ChoiceLook.Box
        ? new Size(Math.Max(_style.Px(190), _choices.Max(c => UiText.Width(c.Short, TextFont)) + _style.Px(TextLeft + ArrowRight + 14)), _style.Px(29.7))
        : new Size(UiText.Width(Caption, TextFont), _style.Px(_look == ChoiceLook.Quiet ? 21 : 18.75));

    public Size Outset { get; }

    private string Caption => _caption?.Invoke() ?? (_get() is >= 0 and var i ? _choices[i].Short : string.Empty);

    private Font TextFont => _style.Font(_look switch { ChoiceLook.Box => 13.5, ChoiceLook.Quiet => 14, _ => 12.5 });

    public void Sync()
    {
        _list.Show(_get());
        _list.Invalidate();
    }

    /// <summary>キーボードの選択を、この選択肢へ移す。</summary>
    public void Begin() => _list.Focus();

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        _list.Fit(_look == ChoiceLook.Box ? PartArt.Face(this, Outset) : ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (_look == ChoiceLook.Box && _list.Ring)
        {
            e.Graphics.Smooth().DrawRing(_style, PartArt.Face(this, Outset), 5, Outset.Width);
        }
    }

    /// <summary>閉じているときの箱を描く。</summary>
    private void PaintClosed(Graphics g)
    {
        var all = _list.ClientRectangle;
        bool lit = _list.Hot || _list.Focused || _list.DroppedDown;
        g.Clear(BackColor);
        var state = g.Save();
        g.Smooth();
        if (_look == ChoiceLook.Box)
        {
            g.DrawBox(_style, all, 5, _list.Hot ? UiStyle.Face : UiStyle.Surface, UiStyle.LineStrong);
        }
        else if (_list.Ring)
        {
            g.DrawRing(_style, all, 5, 0);
        }
        else if (lit)
        {
            g.DrawBox(_style, all, 5, UiStyle.Surface, UiStyle.LineStrong);
        }

        g.Restore(state);
        if (_look == ChoiceLook.Box)
        {
            float arrow = all.Right - _style.Len(ArrowRight + 6);
            Glyphs.Draw(g, Glyph.ChevronDown, arrow, all.Y + ((all.Height - _style.Len(12)) / 2), _style.Scale, UiStyle.Ink);
            int left = _style.Px(TextLeft);
            UiText.Draw(g, Caption, TextFont, new RectangleF(left, 0, arrow - left, all.Height), UiStyle.Ink);
        }
        else
        {
            UiText.Draw(g, Caption, TextFont, new RectangleF(Outset.Width, 0, all.Width - Outset.Width, all.Height), _look == ChoiceLook.Quiet || lit ? UiStyle.Ink : UiStyle.Ink2);
        }
    }

    /// <summary>Windows の選択欄。見た目だけを自分で描く。</summary>
    private sealed class DropList : ComboBox
    {
        private const int WmMouseWheel = 0x020A;
        private const int WmReflectCommand = 0x2111;
        private const int CbSetItemHeight = 0x0153;
        private const int CbnSelEndCancel = 10;

        private readonly ChoicePart _owner;
        private int _shown = -1;
        private bool _showing;
        private bool _canceled;

        public DropList(ChoicePart owner)
        {
            _owner = owner;
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            MaxDropDownItems = 20;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public bool Hot { get; private set; }

        public bool Ring => Focused && _owner._style.ShowRing && !DroppedDown;

        /// <summary>設定の値を映す（変わったことにはしない）。</summary>
        public void Show(int index)
        {
            _showing = true;
            SelectedIndex = _shown = index;
            _showing = false;
        }

        /// <summary>閉じた箱を、四角にぴったり合わせる。高さは Windows が「選択欄の高さ＋枠」で決めるので、枠の分を見て直す。</summary>
        public void Fit(Rectangle area)
        {
            SetBounds(area.X, area.Y, area.Width, area.Height);
            if (IsHandleCreated && Height != area.Height)
            {
                SetClosedHeight(area.Height);
                SetClosedHeight(area.Height - (Height - area.Height));
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Parent is not null) // 文字の大きさを決めただけで作られることがある。まだ載せていなければ、載せたときに合わせる。
            {
                _owner.PerformLayout();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            Hot = true;
            _owner.BringToFront(); // 枠が、隣のキーの表示の余白に隠れないように
            base.OnMouseEnter(e);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            Hot = false;
            base.OnMouseLeave(e);
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            _owner.BringToFront();
            base.OnGotFocus(e);
            _owner.Invalidate(true);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            _owner.Invalidate(true);
        }

        protected override void OnDropDown(EventArgs e)
        {
            _canceled = false;
            base.OnDropDown(e);
            _owner.Invalidate(true);
        }

        protected override void OnDropDownClosed(EventArgs e)
        {
            base.OnDropDownClosed(e);
            if (_canceled)
            {
                Show(_shown); // 一覧の中で動かしただけ（Esc や、外を押して閉じた）なら、元のまま
            }

            Choose();
            _owner.Invalidate(true);
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            Invalidate();
            if (!DroppedDown)
            {
                Choose();
            }
        }

        protected override void OnPaint(PaintEventArgs e) => _owner.PaintClosed(e.Graphics);

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if ((e.State & DrawItemState.ComboBoxEdit) != 0)
            {
                Invalidate(); // 閉じた箱は OnPaint で描く
                return;
            }

            if (e.Index < 0)
            {
                return;
            }

            var s = _owner._style;
            bool hot = (e.State & DrawItemState.Selected) != 0, now = e.Index == _shown;
            using (var back = new SolidBrush(hot ? UiStyle.Shade : UiStyle.Surface))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }

            if (now)
            {
                using var mark = new SolidBrush(s.Accent);
                e.Graphics.FillRectangle(mark, e.Bounds.X, e.Bounds.Y + s.Px(7), s.Px(3), e.Bounds.Height - s.Px(14));
            }

            var text = e.Bounds with { X = e.Bounds.X + s.Px(TextLeft), Width = e.Bounds.Width - s.Px(TextLeft) };
            UiText.Draw(e.Graphics, _owner._choices[e.Index].Long, s.Font(13.5, bold: now), text, UiStyle.Ink);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmMouseWheel && !DroppedDown)
            {
                // ホイールで値を変えない。画面をスクロールする。
                _owner.Sheet()?.Wheel((short)(m.WParam.ToInt64() >> 16));
                return;
            }

            if (m.Msg == WmReflectCommand && ((m.WParam.ToInt64() >> 16) & 0xFFFF) == CbnSelEndCancel)
            {
                _canceled = true;
            }

            base.WndProc(ref m);
        }

        /// <summary>選んだものを確定する。一覧を閉じる途中で画面を作り直さないように、少しあとで知らせる。</summary>
        private void Choose()
        {
            if (_showing || SelectedIndex == _shown)
            {
                return;
            }

            int index = _shown = SelectedIndex;
            BeginInvoke(() => _owner._set(index));
        }

        private void SetClosedHeight(int height)
        {
            var m = Message.Create(Handle, CbSetItemHeight, -1, height);
            DefWndProc(ref m);
            UpdateBounds();
        }
    }
}
