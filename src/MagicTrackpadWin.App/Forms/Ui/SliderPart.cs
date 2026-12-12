using MagicTrackpadWin.Core.Ui;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>
/// スライダー。動かしている間は横の数字だけを変え、離したとき（キーでは少し止まったとき）に設定へ反映する。
/// 反映のたびにファイルへ保存するので、動かしている間は何度も書かないようにするため。
/// </summary>
internal sealed class SliderPart : TrackBar, IPart
{
    private const int Knob = 20;
    private const int KeyCommitMs = 500;

    private static readonly Color Rest = UiStyle.Hex("#A6AEB8");

    private readonly UiStyle _style;
    private readonly SliderScale _scale;
    private readonly Func<double> _get;
    private readonly Action<double> _set;
    private readonly System.Windows.Forms.Timer _keyCommit = new() { Interval = KeyCommitMs };
    private bool _dragging;
    private bool _pending;

    /// <param name="name">読み上げるときの名前。</param>
    public SliderPart(UiStyle style, string name, SliderScale scale, Func<double> get, Action<double> set)
    {
        (_style, _scale, _get, _set) = (style, scale, get, set);
        SetStyle(ControlStyles.UserPaint | ControlStyles.UserMouse | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = false;
        TickStyle = TickStyle.None;
        Minimum = 0;
        Maximum = scale.Last;
        SmallChange = 1;
        LargeChange = Math.Max(1, scale.Last / 10);
        Extent = new Size(0, style.Px(Knob));
        Outset = PartArt.OutsetOf(style);
        AccessibleName = name;
        _keyCommit.Tick += (_, _) => Commit();
    }

    /// <summary>動かして、横の数字が変わった。</summary>
    public event Action? Moved;

    /// <summary>高さだけを決める。幅は置く場所に合わせる。</summary>
    public Size Extent { get; }

    public Size Outset { get; }

    /// <summary>横に出す文字。</summary>
    public string ValueText => _scale.Text(_pending || _dragging ? _scale.ToValue(Value) : _get());

    /// <summary>横の文字に要る幅（どの値でも入るように、目盛りすべての中でいちばん広いもの）。</summary>
    public int ValueWidth(Font font) =>
        Enumerable.Range(0, _scale.Last + 1).Select(t => _scale.Text(_scale.ToValue(t))).DistinctBy(t => t.Length).Max(t => UiText.Width(t, font));

    public void Sync()
    {
        if (!_dragging && !_pending)
        {
            Value = _scale.ToTick(_get());
            Invalidate();
        }
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int? to = e.KeyCode switch
        {
            Keys.Left or Keys.Down => Value - SmallChange,
            Keys.Right or Keys.Up => Value + SmallChange,
            Keys.Home => Minimum,
            Keys.End => Maximum,
            _ => null,
        };
        if (to is { } tick && e.Modifiers == Keys.None)
        {
            e.Handled = true;
            MoveTo(tick);
            _keyCommit.Stop();
            _keyCommit.Start();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _dragging = true;
            MoveTo(TickAt(e.X));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            MoveTo(TickAt(e.X));
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragging && e.Button == MouseButtons.Left)
        {
            Commit();
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (_dragging && !Capture)
        {
            Commit(); // 動かしている途中で、ほかの窓に割り込まれたとき
        }
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Commit();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var face = PartArt.Face(this, Outset);
        g.Clear(BackColor);
        g.Smooth();
        float knob = _style.Len(Knob), thick = _style.Len(4), middle = face.Y + (face.Height / 2f);
        float part = Maximum == 0 ? 0 : (float)Value / Maximum, x = face.X + (knob / 2) + (part * (face.Width - knob));
        g.FillBox(_style, new RectangleF(face.X, middle - (thick / 2), face.Width, thick), 2, Rest);
        if (part > 0)
        {
            g.FillBox(_style, new RectangleF(face.X, middle - (thick / 2), x - face.X, thick), 2, _style.Accent);
        }

        using var edge = new SolidBrush(UiStyle.LineStrong);
        using var body = new SolidBrush(UiStyle.Surface);
        using var core = new SolidBrush(_style.Accent);
        g.FillCircle(edge, x, middle, (knob / 2) + _style.Hairline);
        g.FillCircle(body, x, middle, knob / 2);
        g.FillCircle(core, x, middle, knob / 4);
        if (Focused && _style.ShowRing)
        {
            float half = knob / 2;
            g.DrawRing(_style, new RectangleF(x - half, middle - half, knob, knob), Knob / 2.0, Outset.Width);
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int WmMouseWheel = 0x020A;
        if (m.Msg == WmMouseWheel)
        {
            // ホイールで値を変えない。画面をスクロールする。
            this.Sheet()?.Wheel((short)(m.WParam.ToInt64() >> 16));
            return;
        }

        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _keyCommit.Dispose();
        }

        base.Dispose(disposing);
    }

    private int TickAt(int x)
    {
        var face = PartArt.Face(this, Outset);
        float knob = _style.Len(Knob), part = (x - face.X - (knob / 2)) / Math.Max(1, face.Width - knob);
        return (int)Math.Round(part * Maximum, MidpointRounding.AwayFromZero);
    }

    private void MoveTo(int tick)
    {
        tick = Math.Clamp(tick, Minimum, Maximum);
        if (tick != Value)
        {
            _pending = true;
            Value = tick;
            Invalidate();
            Moved?.Invoke();
        }
    }

    /// <summary>動かした結果を設定に反映する。</summary>
    private void Commit()
    {
        _keyCommit.Stop();
        _dragging = false;
        if (_pending)
        {
            _pending = false;
            _set(_scale.ToValue(Value));
        }
    }
}
