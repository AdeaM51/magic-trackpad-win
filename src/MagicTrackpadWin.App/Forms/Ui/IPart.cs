using System.Drawing.Drawing2D;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>
/// 面に置く操作の部品。見える部分の外側に、キーボードで選んだ印を描くための余白を持つ。
/// 値は部品の中に持たず、<see cref="Sync"/> のたびに読み直す。
/// </summary>
internal interface IPart
{
    /// <summary>見える部分の大きさ（画素）。</summary>
    Size Extent { get; }

    /// <summary>見える部分の外側に持つ余白（画素。幅は左右それぞれ、高さは上下それぞれ）。</summary>
    Size Outset { get; }

    /// <summary>いま出すか。設定によって出したり消したりする部品が上書きする。</summary>
    bool Wanted => true;

    /// <summary>いまの設定を映す。</summary>
    void Sync();
}

/// <summary>部品の絵で共通に使う描き方。</summary>
internal static class PartArt
{
    /// <summary>ふつうの部品の、見える部分の外側に持つ余白（拡大率100%のとき）。</summary>
    public const int Outset = 4;

    public static Size OutsetOf(UiStyle style) => new(style.Px(Outset), style.Px(Outset));

    /// <summary>見える部分（外側の余白を除いた四角）。</summary>
    public static Rectangle Face(Control control, Size outset) =>
        Rectangle.Inflate(control.ClientRectangle, -outset.Width, -outset.Height);

    /// <summary>なめらかに、画素の境目にそろえて描く（SVG と同じ座標になる）。</summary>
    public static Graphics Smooth(this Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        return g;
    }

    /// <summary>角の丸い箱。枠は四角の内側に描く。</summary>
    /// <param name="radius">角の丸み（拡大率100%のとき）。</param>
    public static void DrawBox(this Graphics g, UiStyle style, RectangleF area, double radius, Color fill, Color edge)
    {
        float line = style.Hairline;
        using var path = Shapes.Rounded(RectangleF.Inflate(area, -line / 2, -line / 2), (float)(radius * style.Scale) - (line / 2));
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(edge, line);
        g.FillPath(brush, path);
        g.DrawPath(pen, path);
    }

    /// <summary>枠のない、角の丸い地。</summary>
    public static void FillBox(this Graphics g, UiStyle style, RectangleF area, double radius, Color fill)
    {
        using var path = Shapes.Rounded(area, (float)(radius * style.Scale));
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
    }

    /// <summary>キーボードで選んだ印（太さ2）。外側の縁が、四角から away 画素だけ離れるように描く（負なら内側）。</summary>
    /// <param name="radius">四角の角の丸み（拡大率100%のとき）。</param>
    public static void DrawRing(this Graphics g, UiStyle style, RectangleF area, double radius, int away, Color? color = null)
    {
        float width = style.Px(2), move = away - (width / 2);
        using var path = Shapes.Rounded(RectangleF.Inflate(area, move, move), Math.Max(0, (float)(radius * style.Scale) + move));
        using var pen = new Pen(color ?? UiStyle.Ink, width);
        g.DrawPath(pen, path);
    }
}
