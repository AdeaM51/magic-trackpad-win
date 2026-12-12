using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using MagicTrackpadWin.Core.Connection;
using MagicTrackpadWin.Core.Ui;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>
/// アイコン「板と3本の指」の絵。座標は、見本として描いた SVG と同じ。
/// アプリの絵（exe・窓・メニューの見出し）と、通知領域の絵（線だけ。状態で形が変わる）の2種類がある。
/// </summary>
public static class IconArt
{
    /// <summary>この大きさ（画素）までは、線を太くして影と光を省いた絵にする。</summary>
    public const int SimpleUpTo = 48;

    private static readonly Color Green = Color.FromArgb(0x40, 0x84, 0x0A);
    private static readonly Color Amber = Color.FromArgb(0xF0, 0xA0, 0x00);
    private static readonly Color AmberInk = Color.FromArgb(0x2A, 0x1C, 0x00);

    // ---- アプリの絵 ----

    /// <param name="detailed">影と光のある絵にするか。省くと大きさで決める。</param>
    public static Bitmap App(int size, bool? detailed = null) =>
        Layer(size, g =>
        {
            if (detailed ?? size > SimpleUpTo)
            {
                DrawDetailed(g, size);
            }
            else
            {
                DrawSimple(g, size);
            }
        });

    private static void DrawDetailed(Graphics g, int size)
    {
        g.ScaleTransform(size / 64f, size / 64f);
        using (var shadow = new SolidBrush(Color.FromArgb(0x85, 0x90, 0x9C)))
        using (var path = Shapes.Rounded(2.5f, 12.5f, 59, 43, 10))
        {
            g.FillPath(shadow, path);
        }

        using (var silver = Vertical(9, 52, Color.White, Color.FromArgb(0xD3, 0xD9, 0xE0)))
        using (var edge = new Pen(Color.FromArgb(0x9A, 0xA4, 0xB0), 1.2f))
        using (var path = Shapes.Rounded(2.5f, 9, 59, 43, 10))
        {
            g.FillPath(silver, path);
            g.DrawPath(edge, path);
        }

        foreach (var (x, y) in new[] { (17f, 35.5f), (32f, 25.5f), (47f, 35.5f) })
        {
            using var glow = new SolidBrush(Color.FromArgb(38, Green));
            using var dot = Vertical(y - 6.3f, y + 6.3f, Color.FromArgb(0x5A, 0xA4, 0x1C), Color.FromArgb(0x2F, 0x6A, 0x05));
            g.FillCircle(glow, x, y, 10.5f);
            g.FillCircle(dot, x, y, 6.3f);
        }
    }

    /// <summary>小さい絵。縮めただけでは枠がにじむので、枠と線を画素の境目にそろえる。</summary>
    private static void DrawSimple(Graphics g, int size)
    {
        float s = size / 64f;
        int stroke = Math.Max(1, (int)Math.Round((3.4 * s) - 0.1));
        int w = Even(61.4 * s, size), h = Even(46.4 * s, size);
        float x = ((size - w) / 2f) + (stroke / 2f), y = ((size - h) / 2f) + (stroke / 2f);
        using (var silver = Vertical(y, y + h - stroke, Color.White, Color.FromArgb(0xD3, 0xD9, 0xE0)))
        using (var edge = new Pen(Color.FromArgb(0x6F, 0x7B, 0x88), stroke))
        using (var path = Shapes.Rounded(x, y, w - stroke, h - stroke, 9.5f * s))
        {
            g.FillPath(silver, path);
            g.DrawPath(edge, path);
        }

        using var dot = new SolidBrush(Green);
        foreach (var (fx, fy) in new[] { (17.5f, 36.5f), (32f, 27f), (46.5f, 36.5f) })
        {
            g.FillCircle(dot, fx * s, fy * s, 6.4f * s);
        }
    }

    /// <summary>左右の余白が同じ整数の画素になる、いちばん近い長さ。</summary>
    private static int Even(double value, int size)
    {
        int near = (int)Math.Round(value);
        return (size - near) % 2 == 0 ? near : near + (value >= near ? 1 : -1);
    }

    // ---- 通知領域の絵 ----

    /// <param name="line">線の色。タスクバーの明暗に合わせる。</param>
    public static Bitmap Tray(int size, AppStatusKind kind, Color line)
    {
        var t = TrayIconGeometry.For(size);
        var art = Layer(size, g =>
        {
            using var pen = new Pen(line, t.Stroke);
            using var brush = new SolidBrush(line);
            using var path = Shapes.Rounded((float)t.Frame.X, (float)t.Frame.Y, (float)t.Frame.Width, (float)t.Frame.Height, (float)t.FrameRadius);
            g.DrawPath(pen, path);
            int fingers = kind switch { AppStatusKind.Connected => 3, AppStatusKind.Attention => 2, _ => 0 };
            foreach (var f in t.Fingers.Take(fingers))
            {
                g.FillCircle(brush, (float)f.X, (float)f.Y, (float)t.FingerRadius);
            }

            if (kind == AppStatusKind.Paused)
            {
                foreach (var b in t.PauseBars)
                {
                    using var bar = Shapes.Rounded((float)b.X, (float)b.Y, (float)b.Width, (float)b.Height, (float)t.PauseBarRadius);
                    g.FillPath(brush, bar);
                }
            }
        });

        switch (kind)
        {
            case AppStatusKind.Disconnected:
                Erase(art, g => DrawLine(g, Color.Black, t.SlashCut, t.SlashCutWidth, LineCap.Flat));
                Fade(art, 0.55);
                Over(art, g => DrawLine(g, line, t.Slash, t.SlashWidth, LineCap.Round));
                break;
            case AppStatusKind.Attention:
                Erase(art, g => g.FillCircle(Brushes.Black, (float)t.Badge.X, (float)t.Badge.Y, (float)t.BadgeCutRadius));
                Over(art, g =>
                {
                    using var badge = new SolidBrush(Amber);
                    using var ink = new SolidBrush(AmberInk);
                    g.FillCircle(badge, (float)t.Badge.X, (float)t.Badge.Y, (float)t.BadgeRadius);
                    DrawLine(g, AmberInk, t.Mark, t.MarkWidth, LineCap.Round);
                    g.FillCircle(ink, (float)t.MarkDot.X, (float)t.MarkDot.Y, (float)t.MarkDotRadius);
                });
                break;
        }

        return art;
    }

    private static void DrawLine(Graphics g, Color color, (Dot From, Dot To) line, double width, LineCap cap)
    {
        using var pen = new Pen(color, (float)width) { StartCap = cap, EndCap = cap };
        g.DrawLine(pen, (float)line.From.X, (float)line.From.Y, (float)line.To.X, (float)line.To.Y);
    }

    // ---- 絵の重ね方 ----

    private static Bitmap Layer(int size, Action<Graphics> draw)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        Over(bmp, draw);
        return bmp;
    }

    private static void Over(Bitmap bmp, Action<Graphics> draw)
    {
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        draw(g);
    }

    /// <summary>draw で塗った所を透明にする（ふちの半透明も、その割合で消す）。</summary>
    private static void Erase(Bitmap bmp, Action<Graphics> draw)
    {
        using var mask = Layer(bmp.Width, draw);
        EachAlpha(bmp, (x, y, a) => a * (255 - mask.GetPixel(x, y).A) / 255);
    }

    private static void Fade(Bitmap bmp, double opacity) => EachAlpha(bmp, (_, _, a) => (int)Math.Round(a * opacity));

    private static void EachAlpha(Bitmap bmp, Func<int, int, int, int> change)
    {
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                var c = bmp.GetPixel(x, y);
                if (c.A > 0)
                {
                    bmp.SetPixel(x, y, Color.FromArgb(change(x, y, c.A), c));
                }
            }
        }
    }

    private static LinearGradientBrush Vertical(float top, float bottom, Color from, Color to) =>
        new(new PointF(0, top), new PointF(0, bottom), from, to) { WrapMode = WrapMode.TileFlipXY };
}
