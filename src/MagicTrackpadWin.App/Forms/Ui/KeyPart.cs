using MagicTrackpadWin.Core.Actions;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>割り当てたキーの表示（「Win+Tab」など）。押すと、その場で文字として打ち直せる。</summary>
internal sealed class KeyPart : Control, IPart
{
    private const string Empty = "キーを入れる";

    private readonly UiStyle _style;
    private readonly Func<string> _get;
    private readonly Action<string> _set;
    private readonly Func<bool>? _wanted;
    private readonly KeyCap _cap;
    private readonly EditBox _box;
    private bool _editing;

    /// <param name="name">読み上げるときの名前。</param>
    /// <param name="get">設定ファイルの書き方（"Alt+Right"）のキー。</param>
    /// <param name="set">打ち込んだ文字を設定に反映する。入れられない文字なら、呼ばれた側で理由を知らせる。</param>
    /// <param name="wanted">いま出すか（キーを送る動作を選んでいる間だけ出す）。</param>
    public KeyPart(UiStyle style, string name, Func<string> get, Action<string> set, Func<bool>? wanted = null)
    {
        (_style, _get, _set, _wanted) = (style, get, set, wanted);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Outset = new Size(style.Px(3), style.Px(3));
        _cap = new KeyCap(this) { AccessibleName = name };
        _cap.Click += (_, _) => Begin();
        _cap.GotFocus += (_, _) => BringToFront(); // 選んだ印が、隣の選択肢の余白に隠れないように
        _box = new EditBox(name, style.Font(13)) { Visible = false };
        _box.KeyDown += OnBoxKeyDown;
        _box.LostFocus += (_, _) => End(commit: true, keepFocus: false);
        Controls.Add(_cap);
        Controls.Add(_box);
    }

    public Size Extent => _editing
        ? new Size(_style.Px(150), _style.Px(27))
        : new Size(UiText.Width(Shown, CapFont) + (_style.Px(7) * 2) + (_style.Hairline * 2), _style.Px(20) + (_style.Hairline * 2) + _style.Px(0.6));

    public Size Outset { get; }

    public bool Wanted => _wanted?.Invoke() ?? true;

    private Font CapFont => _style.Font(12);

    private string Shown => ActionText.Keys(_get()) is { Length: > 0 } keys ? keys : Empty;

    public void Sync()
    {
        _cap.Text = Shown;
        _cap.Invalidate();
    }

    /// <summary>打ち直しを始める。</summary>
    public void Begin()
    {
        if (_editing)
        {
            return;
        }

        _editing = true;
        _box.Text = ActionText.Keys(_get());
        _box.Visible = true;
        this.Sheet()?.Arrange();
        _box.Focus();
        _box.SelectAll();
        _cap.Visible = false;
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        _cap.Bounds = ClientRectangle;
        var face = PartArt.Face(this, Outset);
        int side = _style.Px(8);
        _box.SetBounds(face.X + side, face.Y + ((face.Height - _box.Height) / 2), face.Width - (side * 2), _box.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (_editing)
        {
            e.Graphics.Smooth().DrawBox(_style, PartArt.Face(this, Outset), 5, UiStyle.Surface, _style.Accent);
        }
    }

    private void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Escape)
        {
            e.SuppressKeyPress = true;
            End(commit: e.KeyCode == Keys.Enter, keepFocus: true);
        }
    }

    private void End(bool commit, bool keepFocus)
    {
        if (!_editing)
        {
            return;
        }

        _editing = false;
        string typed = _box.Text;
        _cap.Visible = true;
        if (keepFocus)
        {
            _cap.Focus();
        }

        _box.Visible = false;
        this.Sheet()?.Arrange();
        Invalidate();
        if (commit && typed.Trim() != ActionText.Keys(_get()))
        {
            _set(typed);
        }
    }

    /// <summary>キーの形の絵。</summary>
    private sealed class KeyCap : Button
    {
        private readonly KeyPart _owner;
        private bool _hot;

        public KeyCap(KeyPart owner) => _owner = owner;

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
            var s = _owner._style;
            var face = PartArt.Face(this, _owner.Outset);
            int lower = s.Px(2) - s.Hairline;
            g.Clear(_owner.BackColor);
            var state = g.Save();
            g.Smooth();
            g.FillBox(s, face, 4, UiStyle.LineStrong); // 下の縁だけ太く見せるため、枠の色の上に地を重ねる
            g.DrawBox(s, new RectangleF(face.X, face.Y, face.Width, face.Height - lower), 4, _hot ? UiStyle.Surface : UiStyle.Face, UiStyle.LineStrong);
            if (Focused && s.ShowRing)
            {
                g.DrawRing(s, face, 4, _owner.Outset.Width);
            }

            g.Restore(state);
            UiText.Draw(g, Text, _owner.CapFont, new RectangleF(face.X, face.Y, face.Width, face.Height - lower), _hot ? UiStyle.Ink : UiStyle.Ink2, TextFormatFlags.HorizontalCenter);
        }
    }
}
