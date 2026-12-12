using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using MagicTrackpadWin.Core.Actions;

namespace MagicTrackpadWin.Core.Config;

/// <summary>文字の項目に入れてよい内容。</summary>
public enum TextFormat
{
    /// <summary>どんな文字でもよい。</summary>
    Plain,

    /// <summary>キーの組み合わせ（"Ctrl+Shift+T"）。</summary>
    Keys,

    /// <summary>16進のバイト列（"F2 22 01"）。空でもよい。</summary>
    Hex,

    /// <summary>アプリの実行ファイルの名前（カンマ区切り）。全角で入れても半角に直す。空でもよい。</summary>
    AppNames,
}

/// <summary>文字の設定項目に、入れてよい内容を付ける。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class TextFormatAttribute(TextFormat format) : Attribute
{
    public TextFormat Format { get; } = format;
}

/// <summary>
/// 設定項目1つぶんの表示のしかた。AppSettings.cs の属性（DisplayName・Description・Category・Range）から作る。
/// 「すべての項目」と「細かい判定の調整」は、これを使って項目の行を自動で並べる。
/// </summary>
public sealed partial class SettingField
{
    private SettingField(PropertyInfo property)
    {
        Property = property;
        string display = property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? property.Name;
        var unit = UnitSuffix().Match(display);
        Label = unit.Success ? unit.Groups[1].Value : display;
        Unit = unit.Success ? (unit.Groups[2].Value == "ms" ? "ミリ秒" : unit.Groups[2].Value) : string.Empty;
        Help = property.GetCustomAttribute<DescriptionAttribute>()?.Description ?? string.Empty;
        Group = property.GetCustomAttribute<CategoryAttribute>()?.Category ?? string.Empty;
        TextFormat = property.GetCustomAttribute<TextFormatAttribute>()?.Format ?? TextFormat.Plain;
        if (property.GetCustomAttribute<RangeAttribute>() is { } range)
        {
            Min = Convert.ToDouble(range.Minimum, CultureInfo.InvariantCulture);
            Max = Convert.ToDouble(range.Maximum, CultureInfo.InvariantCulture);
        }
    }

    [GeneratedRegex(@"^(.+?)\s*\(([^()]+)\)$")]
    private static partial Regex UnitSuffix();

    public PropertyInfo Property { get; }

    public string Name => Property.Name;

    public Type Type => Property.PropertyType;

    /// <summary>項目の名前（単位を除いたもの）。</summary>
    public string Label { get; }

    /// <summary>単位（「mm」「ミリ秒」など）。なければ空。</summary>
    public string Unit { get; }

    public string Help { get; }

    /// <summary>まとまりの名前。</summary>
    public string Group { get; }

    public double? Min { get; }

    public double? Max { get; }

    /// <summary>文字の項目に入れてよい内容（文字の項目でなければ意味はない）。</summary>
    public TextFormat TextFormat { get; }

    public bool IsInteger => Type == typeof(int);

    public bool IsNumber => Type == typeof(int) || Type == typeof(double);

    /// <summary>中に項目を持つ設定か（2本指ピンチなど）。</summary>
    public bool HasFields => Type.IsClass && Type != typeof(string) && Type != typeof(ActionBinding);

    /// <summary>列挙の項目で選べる値（表示順）。列挙でなければ空。</summary>
    public IReadOnlyList<Enum> Values =>
        Type == typeof(ZoomMode) ? [.. GestureCatalog.ZoomModes.Cast<Enum>()] :
        Type.IsEnum ? [.. Enum.GetValues(Type).Cast<Enum>()] : [];

    /// <summary>矢印キーで動かす幅。範囲の広さに合わせる。</summary>
    public double Step
    {
        get
        {
            double width = (Max ?? 100) - (Min ?? 0);
            double step = width <= 20 ? 0.1 : width <= 100 ? 0.5 : width <= 500 ? 5 : 10;
            return IsInteger ? Math.Max(1, Math.Round(step, MidpointRounding.AwayFromZero)) : step;
        }
    }

    /// <summary>画面に出す項目の一覧（Browsable(false) を除く。宣言した順）。</summary>
    public static IReadOnlyList<SettingField> Of(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite && p.GetCustomAttribute<BrowsableAttribute>() is not { Browsable: false })
            .OrderBy(p => p.MetadataToken)
            .Select(p => new SettingField(p))
            .ToArray();

    public static SettingField Of(Type type, string name) =>
        Of(type).FirstOrDefault(f => f.Name == name) ?? throw new ArgumentException($"{type.Name} に {name} がありません。", nameof(name));

    public double GetNumber(object owner) => Convert.ToDouble(Property.GetValue(owner), CultureInfo.InvariantCulture);

    public void SetNumber(object owner, double value) =>
        Property.SetValue(owner, IsInteger ? (object)(int)Math.Round(value, MidpointRounding.AwayFromZero) : value);

    public string Format(double value) => value.ToString(IsInteger ? "0" : "0.###", CultureInfo.InvariantCulture);

    /// <summary>入力した文字を数値にする。範囲の外は、いちばん近い値に直す。数値でなければ false。</summary>
    public bool TryParse(string text, out double value)
    {
        var t = text.Normalize(NormalizationForm.FormKC).Trim();
        if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
        {
            value = 0;
            return false;
        }

        value = Clamp(IsInteger ? Math.Round(value, MidpointRounding.AwayFromZero) : value);
        return true;
    }

    /// <summary>文字の項目を、画面で見せる書き方にする（キーは "Alt+→" の形）。</summary>
    public string GetText(object owner)
    {
        string text = (string?)Property.GetValue(owner) ?? string.Empty;
        return TextFormat == TextFormat.Keys ? ActionText.Keys(text) : text;
    }

    /// <summary>入力した文字を確かめて、設定に入れる形に直す。入れられない文字なら false と、その理由。</summary>
    public bool TryParseText(string typed, out string value, out string error)
    {
        switch (TextFormat)
        {
            case TextFormat.Keys:
                return ActionText.TryParseKeys(typed, out value, out error);
            case TextFormat.Hex:
                value = typed.Normalize(NormalizationForm.FormKC).Trim();
                return HexBytes.TryParse(value, out _, out error);
            case TextFormat.AppNames:
                value = SettingsEdits.Names(typed);
                error = string.Empty;
                return true;
            default:
                value = typed.Trim();
                error = string.Empty;
                return true;
        }
    }

    /// <summary>範囲に収める（矢印キーで動かしたときの端数もここで消す）。</summary>
    public double Clamp(double value) => Math.Round(Math.Clamp(value, Min ?? double.MinValue, Max ?? double.MaxValue), 4);

    /// <summary>「4〜60 mm」の形の範囲。範囲がなければ空。</summary>
    public string RangeText => Min is { } min && Max is { } max ? $"{Format(min)}〜{Format(max)}{(Unit.Length == 0 ? string.Empty : " " + Unit)}" : string.Empty;
}
