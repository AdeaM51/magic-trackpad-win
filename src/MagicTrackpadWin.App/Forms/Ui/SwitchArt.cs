using System.Drawing.Drawing2D;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>スイッチの絵（メニューと画面で共通）。</summary>
public static class SwitchArt
{
    /// <summary>拡大率100%での大きさ。</summary>
    public const int Width = 38;
    public const int Height = 20;

    private static readonly Color Edge = UiStyle.Hex("#7D8793");
    private static readonly Color Knob = UiStyle.Hex("#5C6672");

    /// <param name="on">0 = オフ、1 = オン。動いている途中は、その間の値。</param>
    public static void Draw(Graphics g, UiStyle style, int x, int y, double on)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TranslateTransform(x, y);
        g.ScaleTransform((float)style.Px(Width) / Width, (float)style.Px(Height) / Height);
        using (var track = Shapes.Rounded(0.75f, 0.75f, Width - 1.5f, Height - 1.5f, Height / 2f))
        using (var fill = new SolidBrush(UiStyle.Mix(UiStyle.Surface, style.Accent, on)))
        using (var edge = new Pen(UiStyle.Mix(Edge, style.Accent, on), 1.5f))
        {
            g.FillPath(fill, track);
            g.DrawPath(edge, track);
        }

        using var knob = new SolidBrush(UiStyle.Mix(Knob, style.OnAccent, on));
        g.FillCircle(knob, (float)(10.5 + (17 * on)), 10, 6);
        g.Restore(state);
    }
}

/// <summary>スイッチの動き（0.12秒）。動かさないときは、すぐに切り替える。</summary>
public sealed class SwitchMotion : IDisposable
{
    private const double DurationMs = 120;

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private readonly Action _repaint;
    private long _startedAt;
    private double _from;
    private double _to;

    public SwitchMotion(Action repaint)
    {
        _repaint = repaint;
        _timer.Tick += (_, _) => Step();
    }

    /// <summary>0 = オフ、1 = オン。</summary>
    public double Value { get; private set; }

    public void Set(bool on, bool animate)
    {
        double target = on ? 1 : 0;
        if (target == _to && (_timer.Enabled || Value == target))
        {
            return;
        }

        _from = Value;
        _to = target;
        if (animate)
        {
            _startedAt = Environment.TickCount64;
            _timer.Start();
            return;
        }

        _timer.Stop();
        Value = target;
        _repaint();
    }

    private void Step()
    {
        double t = Math.Clamp((Environment.TickCount64 - _startedAt) / DurationMs, 0, 1);
        Value = _from + ((_to - _from) * (1 - ((1 - t) * (1 - t))));
        if (t >= 1)
        {
            _timer.Stop();
        }

        _repaint();
    }

    public void Dispose() => _timer.Dispose();
}
