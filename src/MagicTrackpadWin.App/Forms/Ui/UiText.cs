using MagicTrackpadWin.Core.Ui;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>画面の文字の測り方と描き方。</summary>
internal static class UiText
{
    /// <summary>1行の文字の描き方（縦は中央、余白なし、はみ出した分は「…」）。</summary>
    public const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
        TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsTranslateTransform;

    public static int Width(string text, Font font) =>
        text.Length == 0 ? 0 : TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), Flags).Width;

    public static void Draw(Graphics g, string text, Font font, RectangleF area, Color color, TextFormatFlags align = TextFormatFlags.Left) =>
        TextRenderer.DrawText(g, text, font, Rectangle.Round(area), color, Flags | align);
}

/// <summary>幅に合わせて折り返す文。行に分けた結果を覚えておき、文か幅が変わったときだけ分け直す。</summary>
/// <param name="px">文字の大きさ（拡大率100%のとき）。</param>
/// <param name="lineHeight">行の高さ（拡大率100%のとき）。</param>
internal sealed class Paragraph(UiStyle style, double px, double lineHeight, bool bold = false)
{
    private string? _text;
    private float _width;
    private IReadOnlyList<string> _lines = [];

    public float LineHeight => style.Len(lineHeight);

    /// <summary>最後に <see cref="Fit"/> したときの高さ（画素）。</summary>
    public float Height => _lines.Count * LineHeight;

    /// <summary>行に分けて、全体の高さ（画素）を返す。</summary>
    public float Fit(string text, float width)
    {
        if (text != _text || width != _width)
        {
            var font = style.Font(px, bold);
            _lines = text.Length == 0 ? [] : LineBreaker.Break(text, width, t => UiText.Width(t, font));
            (_text, _width) = (text, width);
        }

        return Height;
    }

    /// <summary>最後に <see cref="Fit"/> した形で描く。</summary>
    public void Draw(Graphics g, float x, float y, Color color)
    {
        var font = style.Font(px, bold);
        foreach (var line in _lines)
        {
            UiText.Draw(g, line, font, new RectangleF(x, y, _width + 2, LineHeight), color);
            y += LineHeight;
        }
    }
}
