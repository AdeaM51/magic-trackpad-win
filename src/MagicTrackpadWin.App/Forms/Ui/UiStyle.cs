using MagicTrackpadWin.Core.Ui;
using MagicTrackpadWin.Platform.SystemIntegration;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>
/// メニューと画面で共通の、倍率・色・文字。
/// 長さはどれも拡大率100%のときの値で書き、使うときに <see cref="Px"/> で画素に直す。
/// 拡大率かアクセント色が変わったら作り直す。
/// </summary>
public sealed class UiStyle : IDisposable
{
    public static readonly Color Surface = Color.White;
    public static readonly Color Face = Hex("#F6F7F8");
    public static readonly Color Shade = Hex("#EBEDF0");
    public static readonly Color Line = Hex("#DCE0E5");
    public static readonly Color LineStrong = Hex("#B9C0C9");
    public static readonly Color Ink = Hex("#20262E");
    public static readonly Color Ink2 = Hex("#57606C");
    public static readonly Color Amber = Hex("#8A5000");
    public static readonly Color AmberWeak = Hex("#FBF1DE");

    private const string FontName = "Yu Gothic UI";

    private readonly Dictionary<(float Px, FontStyle Style), Font> _fonts = [];

    /// <param name="dpi">拡大率（96 = 100%）。</param>
    public UiStyle(int dpi, WindowsAppearance appearance)
    {
        Dpi = dpi;
        Scale = dpi / 96f;
        Appearance = appearance;
        var p = AccentPalette.From(appearance.Accent);
        Accent = ToColor(p.Accent);
        AccentWeak = ToColor(p.Weak);
        AccentText = ToColor(p.WeakText);
        AccentHover = ToColor(p.Hover);
        OnAccent = ToColor(p.OnAccent);
    }

    public int Dpi { get; }

    public float Scale { get; }

    public WindowsAppearance Appearance { get; }

    /// <summary>スイッチのオン・選択中の印・指の点・主ボタン。</summary>
    public Color Accent { get; }

    /// <summary>選択中の薄い地。</summary>
    public Color AccentWeak { get; }

    /// <summary>薄い地の上の文字。</summary>
    public Color AccentText { get; }

    /// <summary>主ボタンにマウスを重ねたとき。</summary>
    public Color AccentHover { get; }

    /// <summary>アクセント色の上に置く文字・つまみ。</summary>
    public Color OnAccent { get; }

    /// <summary>
    /// キーボードで選んだ印（太い枠）を出すか。決めるのは窓で、Tab を押したら出し、マウスで押したら消す。
    /// 標準の ShowFocusCues は、窓を開いたときの Windows の状態で変わり、部品を作り直すたびに消えるので使わない。
    /// </summary>
    public bool ShowRing { get; set; }

    /// <summary>細い線（拡大率100%で 1px）の太さ。</summary>
    public int Hairline => Math.Max(1, (int)Math.Floor(Scale));

    public bool Matches(int dpi, WindowsAppearance appearance) => dpi == Dpi && appearance == Appearance;

    /// <summary>長さを画素に直す（丸める）。</summary>
    public int Px(double value) => (int)Math.Round(value * Scale, MidpointRounding.AwayFromZero);

    /// <summary>長さを画素に直す（小数のまま。いくつも積み重ねるときに使う）。</summary>
    public float Len(double value) => (float)(value * Scale);

    /// <summary>文字（大きさは拡大率100%のときの px）。この中で覚えておくので、使う側は捨てないこと。</summary>
    public Font Font(double px = 14, bool bold = false, bool underline = false)
    {
        var style = (bold ? FontStyle.Bold : FontStyle.Regular) | (underline ? FontStyle.Underline : FontStyle.Regular);
        var key = ((float)px * Scale, style);
        if (!_fonts.TryGetValue(key, out var font))
        {
            font = new Font(FontName, key.Item1, style, GraphicsUnit.Pixel);
            _fonts[key] = font;
        }

        return font;
    }

    public static Color ToColor(Rgb c) => Color.FromArgb(c.R, c.G, c.B);

    public static Color Hex(string hex) => ToColor(Rgb.FromHex(hex));

    /// <summary>2つの色を混ぜる（amount = 0 で a、1 で b）。</summary>
    public static Color Mix(Color a, Color b, double amount) =>
        ToColor(new Rgb(a.R, a.G, a.B).Mix(new Rgb(b.R, b.G, b.B), amount));

    public void Dispose()
    {
        foreach (var f in _fonts.Values)
        {
            f.Dispose();
        }

        _fonts.Clear();
    }
}
