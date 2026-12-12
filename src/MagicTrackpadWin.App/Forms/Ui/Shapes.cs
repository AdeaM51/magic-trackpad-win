using System.Drawing.Drawing2D;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>アイコンと画面の部品で共通に使う形。</summary>
public static class Shapes
{
    /// <summary>角の丸い四角形。半径は、短い辺の半分までに収める。</summary>
    public static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(width, height));
        if (d <= 0)
        {
            path.AddRectangle(new RectangleF(x, y, width, height));
            return path;
        }

        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static GraphicsPath Rounded(RectangleF r, float radius) => Rounded(r.X, r.Y, r.Width, r.Height, radius);

    /// <summary>中心と半径で円を塗る。</summary>
    public static void FillCircle(this Graphics g, Brush brush, float x, float y, float radius) =>
        g.FillEllipse(brush, x - radius, y - radius, radius * 2, radius * 2);
}
