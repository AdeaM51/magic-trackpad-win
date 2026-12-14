using System.Drawing.Drawing2D;
using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>操作の図の種類。</summary>
internal enum GestureShape
{
    Move1,
    Click,
    Tap1,
    EdgeRight,
    EdgeBottom,
    Tap2,
    Scroll,
    Pinch2,
    Flick,
    Tap3,
    Drag3,
    Swipe3,
    Pinch3,
    Tap4,
    Swipe4,
}

/// <summary>操作の図。トラックパッドの板の上に、指の点と動く向きの矢印を描く。座標は見本の SVG と同じ（132×88）。</summary>
internal static class GestureFigure
{
    public const float Width = 132;
    public const float Height = 88;

    /// <summary>矢印と、Windows が受け持つ操作の指の色。</summary>
    public static readonly Color Gray = UiStyle.Hex("#6A7280");

    private static readonly Color Edge = UiStyle.Hex("#C3C9D0");

    public static GestureShape ShapeOf(GestureKind kind) => kind switch
    {
        GestureKind.PointerMove or GestureKind.TapToDrag => GestureShape.Move1,
        GestureKind.PhysicalClick => GestureShape.Click,
        GestureKind.OneFingerTap => GestureShape.Tap1,
        GestureKind.RightEdgeScroll => GestureShape.EdgeRight,
        GestureKind.BottomEdgeScroll => GestureShape.EdgeBottom,
        GestureKind.TwoFingerTap or GestureKind.TwoFingerDoubleTap => GestureShape.Tap2,
        GestureKind.TwoFingerScroll => GestureShape.Scroll,
        GestureKind.TwoFingerPinch => GestureShape.Pinch2,
        GestureKind.TwoFingerFastSwipe => GestureShape.Flick,
        GestureKind.ThreeFingerTap => GestureShape.Tap3,
        GestureKind.ThreeFingerDrag => GestureShape.Drag3,
        GestureKind.ThreeFingerSwipe => GestureShape.Swipe3,
        GestureKind.ThreeFingerPinch => GestureShape.Pinch3,
        GestureKind.FourFingerTap => GestureShape.Tap4,
        GestureKind.FourFingerSwipe => GestureShape.Swipe4,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <param name="dots">指の点の色。</param>
    public static void Draw(Graphics g, GestureShape shape, RectangleF area, Color dots)
    {
        var (fingers, arrows) = Parts(shape);
        var state = g.Save();
        g.Smooth().TranslateTransform(MathF.Round(area.X), MathF.Round(area.Y));
        g.ScaleTransform(area.Width / Width, area.Width / Width);
        TrackpadPlate.Draw(g, new RectangleF(0.7f, 0.7f, 130.6f, 86.6f), 10, Edge, 1.4f);
        foreach (var a in arrows.Chunk(4))
        {
            DrawArrow(g, new PointF(a[0], a[1]), new PointF(a[2], a[3]));
        }

        using var brush = new SolidBrush(Color.FromArgb(224, dots)); // 不透明度 .88
        foreach (var f in fingers.Chunk(2))
        {
            g.FillCircle(brush, f[0], f[1], 8);
        }

        g.Restore(state);
    }

    private static void DrawArrow(Graphics g, PointF from, PointF to)
    {
        float length = MathF.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
        float dx = (to.X - from.X) / length, dy = (to.Y - from.Y) / length;
        using var pen = new Pen(Gray, 2.4f);
        using var brush = new SolidBrush(Gray);
        g.DrawLine(pen, from, to);

        // 先の三角形。線の終わりより少し前まで出す。
        const float Tip = 2.475f, Back = 9.9f, Half = 5.775f;
        var root = new PointF(to.X - (dx * Back), to.Y - (dy * Back));
        PointF[] head = [new(to.X + (dx * Tip), to.Y + (dy * Tip)), new(root.X - (dy * Half), root.Y + (dx * Half)), new(root.X + (dy * Half), root.Y - (dx * Half))];
        g.FillPolygon(brush, head);
    }

    /// <returns>指の点（x, y の並び）と、矢印（x1, y1, x2, y2 の並び）。</returns>
    private static (float[] Fingers, float[] Arrows) Parts(GestureShape shape) => shape switch
    {
        GestureShape.Move1 => ([60, 44], [70, 40, 104, 20]),
        GestureShape.Click => ([66, 48], []),
        GestureShape.Tap1 => ([66, 44], []),
        GestureShape.EdgeRight => ([118, 44], [118, 32, 118, 12, 118, 56, 118, 76]),
        GestureShape.EdgeBottom => ([66, 74], [54, 74, 28, 74, 78, 74, 104, 74]),
        GestureShape.Tap2 => ([54, 44, 78, 44], []),
        GestureShape.Scroll => ([54, 44, 78, 44], [66, 32, 66, 12, 66, 56, 66, 76]),
        GestureShape.Pinch2 => ([46, 56, 86, 32], [40, 60, 24, 70, 92, 28, 108, 18]),
        GestureShape.Flick => ([54, 38, 78, 38], [50, 62, 24, 62, 82, 62, 108, 62]),
        GestureShape.Tap3 => ([44, 48, 66, 40, 88, 48], []),
        GestureShape.Drag3 => ([36, 54, 58, 46, 80, 54], [84, 40, 112, 20]),
        GestureShape.Swipe3 => ([44, 48, 66, 42, 88, 48], [66, 30, 66, 12, 66, 58, 66, 76, 32, 48, 14, 48, 100, 48, 118, 48]),
        GestureShape.Pinch3 => ([42, 58, 66, 32, 90, 58], [34, 64, 20, 75, 66, 22, 66, 8, 98, 64, 112, 75]),
        GestureShape.Tap4 => ([36, 50, 56, 41, 76, 41, 96, 50], []),
        GestureShape.Swipe4 => ([36, 44, 56, 36, 76, 36, 96, 44], [50, 66, 24, 66, 82, 66, 108, 66]),
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };
}

/// <summary>トラックパッドの板（図と、指を映す板で共通）。</summary>
internal static class TrackpadPlate
{
    private static readonly Color Top = UiStyle.Hex("#FDFDFE");
    private static readonly Color Bottom = UiStyle.Hex("#E4E7EB");

    public static void Draw(Graphics g, RectangleF area, float radius, Color edge, float line)
    {
        using var path = Shapes.Rounded(area, radius);
        using var fill = new LinearGradientBrush(area with { Y = area.Y - 1, Height = area.Height + 2 }, Top, Bottom, LinearGradientMode.Vertical);
        using var pen = new Pen(edge, line);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);
    }
}
