using System.Globalization;

namespace MagicTrackpadWin.Core.Ui;

/// <summary>画面の色（不透明）。混ぜる・明るさを比べる計算だけを持つ。</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb White = new(255, 255, 255);
    public static readonly Rgb Black = new(0, 0, 0);

    /// <summary>"#40840A" の形から作る。</summary>
    public static Rgb FromHex(string hex)
    {
        var h = hex.TrimStart('#');
        if (h.Length != 6 || !int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v))
        {
            throw new FormatException($"色の書き方が正しくありません: {hex}");
        }

        return new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    /// <summary>Windows のレジストリの値（ABGR の順）から作る。</summary>
    public static Rgb FromAbgr(uint abgr) => new((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16));

    /// <summary>ほかの色を amount（0〜1）の割合で混ぜる。</summary>
    public Rgb Mix(Rgb other, double amount)
    {
        double k = Math.Clamp(amount, 0, 1);
        static byte M(byte a, byte b, double k) => (byte)Math.Round((a * (1 - k)) + (b * k), MidpointRounding.AwayFromZero);
        return new Rgb(M(R, other.R, k), M(G, other.G, k), M(B, other.B, k));
    }

    /// <summary>相対輝度（WCAG の定義。0 = 黒、1 = 白）。</summary>
    public double Luminance
    {
        get
        {
            static double C(byte v)
            {
                double s = v / 255.0;
                return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }

            return (0.2126 * C(R)) + (0.7152 * C(G)) + (0.0722 * C(B));
        }
    }

    /// <summary>明るさの比（1〜21）。文字は 4.5 以上、印や線は 3 以上が目安。</summary>
    public static double Contrast(Rgb a, Rgb b)
    {
        double x = a.Luminance, y = b.Luminance;
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
}

/// <summary>
/// Windows のアクセント色から、画面で使う5つの色を作る。
/// 見本は緑（#40840A）で作ったので、ほかの色でも同じ関係（薄い地・濃い文字・重ねたとき）になるようにする。
/// </summary>
/// <param name="Accent">スイッチのオン・選択中の印・指の点・主ボタン。</param>
/// <param name="Weak">選択中の薄い地。</param>
/// <param name="WeakText">薄い地の上の文字。</param>
/// <param name="Hover">主ボタンにマウスを重ねたとき。</param>
/// <param name="OnAccent">アクセント色の上に置く文字・つまみ。</param>
public sealed record AccentPalette(Rgb Accent, Rgb Weak, Rgb WeakText, Rgb Hover, Rgb OnAccent)
{
    /// <summary>アクセント色が明るすぎて白が読めないときに使う文字色（画面の文字と同じ色）。</summary>
    public static readonly Rgb Ink = new(0x20, 0x26, 0x2E);

    public static AccentPalette From(Rgb accent)
    {
        var weak = Rgb.White.Mix(accent, 0.115);
        double dark = 0.31;
        var text = accent.Mix(Rgb.Black, dark);
        while (Rgb.Contrast(text, weak) < 4.5 && dark < 1)
        {
            dark += 0.05;
            text = accent.Mix(Rgb.Black, dark);
        }

        return new AccentPalette(accent, weak, text, accent.Mix(Rgb.Black, 0.16), Rgb.Contrast(Rgb.White, accent) >= 3 ? Rgb.White : Ink);
    }
}
