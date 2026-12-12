using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>文字や数値の入力欄。Enter を押すか、ほかへ移ったときに反映する。Esc で元に戻す。</summary>
internal sealed class InputPart : Control, IPart
{
    private const int StepCommitMs = 500;

    private readonly UiStyle _style;
    private readonly Func<string> _get;
    private readonly Action<string> _set;
    private readonly Func<string, int, string?>? _step;
    private readonly EditBox _box;
    private readonly System.Windows.Forms.Timer _stepCommit = new() { Interval = StepCommitMs };

    /// <param name="name">読み上げるときの名前。</param>
    /// <param name="width">幅（拡大率100%のとき）。0 なら、置く場所に合わせる。</param>
    /// <param name="set">入力した文字を設定に反映する。入れられない文字なら、呼ばれた側で理由を知らせる。</param>
    /// <param name="step">上下の矢印キーで、文字をいくつ動かすかを決める関数（1 か -1）。使わないときは null。</param>
    public InputPart(UiStyle style, string name, int width, Func<string> get, Action<string> set, Func<string, int, string?>? step = null)
    {
        (_style, _get, _set, _step) = (style, get, set, step);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Extent = new Size(style.Px(width), style.Px(29.7));
        Outset = PartArt.OutsetOf(style);
        _box = new EditBox(name, style.Font(13.5)) { TextAlign = step is null ? HorizontalAlignment.Left : HorizontalAlignment.Right };
        _box.KeyDown += OnBoxKeyDown;
        _box.GotFocus += (_, _) => Invalidate();
        _box.LostFocus += (_, _) =>
        {
            Commit();
            Invalidate();
        };
        _stepCommit.Tick += (_, _) => Commit();
        Controls.Add(_box);
    }

    /// <summary>数値の項目の入力欄。</summary>
    /// <param name="warn">数値でない文字を入れたときに、理由を知らせる。</param>
    public static InputPart Number(UiStyle style, SettingField field, Func<double> get, Action<double> set, Action<string> warn) => new(
        style,
        field.Label,
        76,
        () => field.Format(get()),
        typed =>
        {
            if (field.TryParse(typed, out double value))
            {
                set(value);
            }
            else
            {
                warn($"「{field.Label}」には数値を入れてください（{field.RangeText}）。");
            }
        },
        (typed, direction) => field.TryParse(typed, out double value) ? field.Format(field.Clamp(value + (direction * field.Step))) : null);

    /// <summary>Enter を押して確定したとき（ほかへ移って確定したときは含まない）。</summary>
    public event Action? Entered;

    public Size Extent { get; }

    public Size Outset { get; }

    public void Sync()
    {
        if (!_box.Modified)
        {
            _box.Text = _get();
        }
    }

    /// <summary>入力を始める（いまの文字をすべて選んでおく）。</summary>
    public void Begin()
    {
        _box.Focus();
        _box.SelectAll();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var face = PartArt.Face(this, Outset);
        int side = _style.Px(9);
        _box.SetBounds(face.X + side, face.Y + ((face.Height - _box.Height) / 2), face.Width - (side * 2), _box.Height);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _box.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var face = PartArt.Face(this, Outset);
        g.Clear(BackColor);
        g.Smooth().DrawBox(_style, face, 5, UiStyle.Surface, _box.Focused ? _style.Accent : UiStyle.LineStrong);
        if (_box.Focused && _style.ShowRing)
        {
            g.DrawRing(_style, face, 5, Outset.Width);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _stepCommit.Dispose();
        }

        base.Dispose(disposing);
    }

    private void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Enter:
                e.SuppressKeyPress = true; // 1行の入力欄で Enter を押すと鳴る音を止める
                Commit();
                Entered?.Invoke();
                break;
            case Keys.Escape when _box.Modified:
                e.SuppressKeyPress = true;
                _stepCommit.Stop();
                Revert();
                break;
            case Keys.Up or Keys.Down when _step is not null:
                e.Handled = true;
                if (_step(_box.Text, e.KeyCode == Keys.Up ? 1 : -1) is { } moved)
                {
                    _box.Text = moved;
                    _box.Modified = true;
                    _box.SelectAll();
                    _stepCommit.Stop();
                    _stepCommit.Start();
                }

                break;
        }
    }

    /// <summary>入力した文字を設定に反映し、欄には反映したあとの書き方を出す。</summary>
    private void Commit()
    {
        _stepCommit.Stop();
        if (_box.Modified)
        {
            string typed = _box.Text;
            _box.Modified = false;
            _set(typed);
            Revert();
        }
    }

    private void Revert()
    {
        _box.Text = _get();
        _box.Modified = false;
    }
}
