using System.ComponentModel;
using System.Globalization;
using System.Reflection;

namespace MagicTrackpadWin.Core.Config;

/// <summary>列挙値の日本語の名前（画面に出す）と、その変換器。JSON には英語名で保存される。</summary>
public sealed class JapaneseEnumConverter : EnumConverter
{
    public JapaneseEnumConverter(Type type)
        : base(type)
    {
    }

    public static string GetLabel(Enum value)
    {
        var field = value.GetType().GetField(value.ToString());
        var desc = field?.GetCustomAttribute<DescriptionAttribute>();
        return desc?.Description ?? value.ToString();
    }

    /// <summary>短い名前。「Ctrl + ホイール（ブラウザ・…）」のような説明つきの名前から、かっこの前だけを取る。</summary>
    public static string GetShortLabel(Enum value) => GetLabel(value).Split('（')[0];

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType == typeof(string) && value is Enum e)
        {
            return GetLabel(e);
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is string s)
        {
            foreach (var name in Enum.GetNames(EnumType))
            {
                var e = (Enum)Enum.Parse(EnumType, name);
                if (GetLabel(e) == s || name == s)
                {
                    return e;
                }
            }
        }

        return base.ConvertFrom(context, culture, value);
    }
}

[TypeConverter(typeof(JapaneseEnumConverter))]
public enum MouseButtonKind
{
    [Description("なし")] None,
    [Description("左ボタン")] Left,
    [Description("右ボタン")] Right,
    [Description("中ボタン")] Middle,
}

/// <summary>タップ・スワイプなど「1回で終わる」ジェスチャに割り当てる動作。</summary>
[TypeConverter(typeof(JapaneseEnumConverter))]
public enum ActionType
{
    [Description("動作なし")] None,
    [Description("左クリック")] LeftClick,
    [Description("右クリック")] RightClick,
    [Description("中クリック")] MiddleClick,
    [Description("ダブルクリック")] DoubleClick,
    [Description("キー入力")] KeyChord,
    [Description("アプリ内ズームイン（Ctrl + テンキー+）")] ZoomIn,
    [Description("アプリ内ズームアウト（Ctrl + テンキー-）")] ZoomOut,
    [Description("ズームを100%に戻す（Ctrl + 0）")] ZoomReset,
    [Description("拡大鏡で拡大（Win + +）")] MagnifierZoomIn,
    [Description("拡大鏡で縮小（Win + -）")] MagnifierZoomOut,
    [Description("拡大鏡を閉じる（Win + Esc）")] MagnifierClose,
    [Description("画面全体のズームを解除")] ScreenZoomReset,
}

/// <summary>ピンチ操作で行うズームの方式。</summary>
[TypeConverter(typeof(JapaneseEnumConverter))]
public enum ZoomMode
{
    [Description("動作なし")] Disabled,
    [Description("Ctrl + ホイール（ブラウザ・Office など多くのアプリ）")] CtrlWheel,
    [Description("Ctrl + + / -（キーボードのショートカット）")] CtrlPlusMinus,
    [Description("任意のキー（キーは細かい調整で決める）")] CustomKeys,
    [Description("Windows 拡大鏡")] MagnifierKeys,
    [Description("画面全体ズーム（なめらか）")] ScreenMagnification,
    [Description("タッチのピンチを合成（なめらか。タッチ対応アプリ向け）")] TouchPinch,
}

[TypeConverter(typeof(JapaneseEnumConverter))]
public enum WheelResolution
{
    [Description("ノッチ単位（多くのアプリで確実に動く）")] Notch,
    [Description("細かく（なめらか。対応アプリのみ）")] HighResolution,
}

/// <summary>端スクロールの動き方。</summary>
[TypeConverter(typeof(JapaneseEnumConverter))]
public enum EdgeScrollMotion
{
    [Description("なぞった分だけ動く")] Follow,
    [Description("離すまで進み続ける（オートスクロール）")] Auto,
}

/// <summary>ポインタ移動と物理クリックを、このアプリと、トラックパッド自身（Windows 標準のマウスの動き）のどちらが受け持つか。</summary>
[TypeConverter(typeof(JapaneseEnumConverter))]
public enum PointerOwnership
{
    [Description("自動（トラックパッドがマウスとして動いていれば任せる）")] Auto,
    [Description("常にこのアプリ")] App,
    [Description("常に Windows（標準のマウスの動き）")] Device,
}

[TypeConverter(typeof(JapaneseEnumConverter))]
public enum SwipeDirection
{
    [Description("上")] Up,
    [Description("下")] Down,
    [Description("左")] Left,
    [Description("右")] Right,
}

[TypeConverter(typeof(JapaneseEnumConverter))]
public enum LogLevelSetting
{
    [Description("詳細（トレース）")] Trace,
    [Description("デバッグ")] Debug,
    [Description("通常")] Info,
    [Description("警告以上")] Warning,
    [Description("エラーのみ")] Error,
}

/// <summary>窓の「ジェスチャ」の見せ方。</summary>
[TypeConverter(typeof(JapaneseEnumConverter))]
public enum GesturesLayout
{
    [Description("一覧")] ListAndDetail,
    [Description("1枚に全部")] AllInOne,
    [Description("本数で分ける")] ByFingerCount,
}
