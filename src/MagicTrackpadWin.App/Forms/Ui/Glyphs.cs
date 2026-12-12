using System.Drawing.Drawing2D;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>メニューの項目と、画面の左の項目に付ける線の絵。</summary>
public enum Glyph
{
    Pause,
    Resume,
    ThreeFingerDrag,
    Power,
    Sliders,
    Touchpad,
    Help,
    Exit,
    Gestures,
    Apps,
    Pulse,
    List,
    ChevronRight,
    ChevronDown,
    External,
}

/// <summary>線の絵の描き方。座標は見本の SVG と同じで、絵ごとに決まった大きさの升目の上に描く。</summary>
public static class Glyphs
{
    /// <summary>絵の升目の一辺（拡大率100%での大きさ）。</summary>
    public static int SizeOf(Glyph glyph) => glyph switch
    {
        Glyph.ChevronRight or Glyph.ChevronDown => 12,
        Glyph.External => 14,
        _ => 18,
    };

    /// <summary>(x, y) を左上にして描く。</summary>
    public static void Draw(Graphics g, Glyph glyph, float x, float y, float scale, Color color)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TranslateTransform(x, y);
        g.ScaleTransform(scale, scale);
        using var brush = new SolidBrush(color);
        using var pen = new Pen(color, glyph == Glyph.External ? 1.4f : 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        Draw(g, glyph, pen, brush);
        g.Restore(state);
    }

    private static void Draw(Graphics g, Glyph glyph, Pen pen, Brush brush)
    {
        switch (glyph)
        {
            case Glyph.Pause:
                Fill(g, brush, 4.5f, 3.5f, 3, 11, 0.7f);
                Fill(g, brush, 10.5f, 3.5f, 3, 11, 0.7f);
                break;
            case Glyph.Resume:
                PointF[] play = [new(5.6f, 4), new(13.4f, 9), new(5.6f, 14)];
                g.FillPolygon(brush, play);
                g.DrawPolygon(pen, play);
                break;
            case Glyph.ThreeFingerDrag:
                g.FillCircle(brush, 3, 13, 1.7f);
                g.FillCircle(brush, 7.5f, 10.6f, 1.7f);
                g.FillCircle(brush, 12, 13, 1.7f);
                g.DrawLine(pen, 9.5f, 7.5f, 15, 3);
                Lines(g, pen, 11.4f, 3, 15, 3, 15, 6.6f);
                break;
            case Glyph.Power:
                g.DrawLine(pen, 9, 2.5f, 9, 8.5f);
                g.DrawArc(pen, 9 - 5.6f, 9.19f - 5.6f, 11.2f, 11.2f, -50, 280);
                break;
            case Glyph.Sliders:
                g.DrawLine(pen, 2.5f, 5.5f, 8.5f, 5.5f);
                g.DrawLine(pen, 13, 5.5f, 15.5f, 5.5f);
                g.DrawLine(pen, 2.5f, 12.5f, 5, 12.5f);
                g.DrawLine(pen, 9.5f, 12.5f, 15.5f, 12.5f);
                g.DrawEllipse(pen, 8.7f, 3.5f, 4, 4);
                g.DrawEllipse(pen, 5.2f, 10.5f, 4, 4);
                break;
            case Glyph.Touchpad:
                Outline(g, pen, 2, 3.5f, 14, 11, 2);
                g.DrawLine(pen, 2, 11, 16, 11);
                g.DrawLine(pen, 9, 11, 9, 14.5f);
                break;
            case Glyph.Help:
                g.DrawEllipse(pen, 2.3f, 2.3f, 13.4f, 13.4f);
                using (var hook = new GraphicsPath())
                {
                    hook.AddArc(9.05f - 1.95f, 7.245f - 1.95f, 3.9f, 3.9f, 181.3f, 242.8f);
                    hook.AddBezier(9.9f, 9, 9.3f, 9.3f, 9, 9.7f, 9, 10.3f);
                    g.DrawPath(pen, hook);
                }

                g.FillCircle(brush, 9, 12.65f, 0.8f);
                break;
            case Glyph.Exit:
                g.DrawLine(pen, 4.5f, 4.5f, 13.5f, 13.5f);
                g.DrawLine(pen, 13.5f, 4.5f, 4.5f, 13.5f);
                break;
            case Glyph.Gestures:
                Outline(g, pen, 1.8f, 3.5f, 14.4f, 11, 2.4f);
                g.FillCircle(brush, 5.8f, 10, 1.3f);
                g.FillCircle(brush, 9, 7.8f, 1.3f);
                g.FillCircle(brush, 12.2f, 10, 1.3f);
                break;
            case Glyph.Apps:
                Outline(g, pen, 2.5f, 2.5f, 5, 5, 1);
                Outline(g, pen, 10.5f, 2.5f, 5, 5, 1);
                Outline(g, pen, 2.5f, 10.5f, 5, 5, 1);
                Outline(g, pen, 10.5f, 10.5f, 5, 5, 1);
                break;
            case Glyph.Pulse:
                Lines(g, pen, 1.8f, 9.5f, 5.2f, 9.5f, 7.2f, 4.5f, 10.6f, 13.5f, 12.6f, 9.5f, 16.2f, 9.5f);
                break;
            case Glyph.List:
                foreach (float y in new[] { 4.5f, 9f, 13.5f })
                {
                    g.DrawLine(pen, 6.5f, y, 15.5f, y);
                    g.FillCircle(brush, 2.75f, y, 0.8f);
                }

                break;
            case Glyph.ChevronRight:
                Lines(g, pen, 4.5f, 2.5f, 8, 6, 4.5f, 9.5f);
                break;
            case Glyph.ChevronDown:
                Lines(g, pen, 2.5f, 4.3f, 6, 7.8f, 9.5f, 4.3f);
                break;
            case Glyph.External:
                Lines(g, pen, 5.5f, 2.5f, 2.5f, 2.5f, 2.5f, 11.5f, 11.5f, 11.5f, 11.5f, 8.5f);
                Lines(g, pen, 8, 2.5f, 11.5f, 2.5f, 11.5f, 6);
                g.DrawLine(pen, 11.3f, 2.7f, 6.5f, 7.5f);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(glyph));
        }
    }

    private static void Fill(Graphics g, Brush brush, float x, float y, float w, float h, float radius)
    {
        using var path = Shapes.Rounded(x, y, w, h, radius);
        g.FillPath(brush, path);
    }

    private static void Outline(Graphics g, Pen pen, float x, float y, float w, float h, float radius)
    {
        using var path = Shapes.Rounded(x, y, w, h, radius);
        g.DrawPath(pen, path);
    }

    private static void Lines(Graphics g, Pen pen, params float[] xy) =>
        g.DrawLines(pen, xy.Chunk(2).Select(p => new PointF(p[0], p[1])).ToArray());
}
