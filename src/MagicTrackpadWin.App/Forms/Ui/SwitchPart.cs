namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>オンとオフを切り替えるスイッチ。</summary>
internal sealed class SwitchPart : CheckBox, IPart
{
    private readonly UiStyle _style;
    private readonly Func<bool> _get;
    private readonly SwitchMotion _motion;

    /// <param name="name">読み上げるときの名前。</param>
    public SwitchPart(UiStyle style, string name, Func<bool> get, Action<bool> set)
    {
        (_style, _get) = (style, get);
        _motion = new SwitchMotion(Invalidate);
        Extent = new Size(style.Px(SwitchArt.Width), style.Px(SwitchArt.Height));
        Outset = PartArt.OutsetOf(style);
        AccessibleName = name;
        AutoCheck = false; // 向きは設定に合わせて Sync で変える（保存できなかったときに、ずれないように）
        Click += (_, _) => set(!Checked);
    }

    public Size Extent { get; }

    public Size Outset { get; }

    public void Sync()
    {
        Checked = _get();
        _motion.Set(Checked, animate: Parent is not null && Visible && _style.Appearance.Animations); // 画面を開いたときは動かさない
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var face = PartArt.Face(this, Outset);
        g.Clear(BackColor);
        SwitchArt.Draw(g, _style, face.X, face.Y, _motion.Value);
        if (Focused && _style.ShowRing)
        {
            g.Smooth().DrawRing(_style, face, SwitchArt.Height / 2.0, Outset.Width);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _motion.Dispose();
        }

        base.Dispose(disposing);
    }
}
