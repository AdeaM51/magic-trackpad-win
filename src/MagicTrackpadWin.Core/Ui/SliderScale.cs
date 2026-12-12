using System.Globalization;
using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.Core.Ui;

/// <summary>スライダーの目盛り（0 から Last までの整数）と、設定の値・横に出す文字の対応。</summary>
public sealed class SliderScale
{
    private readonly Func<int, double> _toValue;
    private readonly Func<double, double> _toTick;
    private readonly Func<double, string> _text;

    private SliderScale(int last, Func<int, double> toValue, Func<double, double> toTick, Func<double, string> text)
    {
        Last = last;
        _toValue = toValue;
        _toTick = toTick;
        _text = text;
    }

    /// <summary>
    /// 2本指スクロールの速さの上限。100 mm/秒 きざみで、右の端は「制限なし」（設定の値は 0）。
    /// </summary>
    public static SliderScale SpeedLimit { get; } = new(
        15,
        tick => tick >= 15 ? 0 : (tick + 1) * 100,
        value => value <= 0 ? 15 : (value / 100) - 1,
        value => value <= 0 ? "制限なし" : $"{value.ToString("0", CultureInfo.InvariantCulture)} mm/秒");

    /// <summary>最後の目盛り。</summary>
    public int Last { get; }

    /// <summary>設定項目の範囲を 0.1 きざみにしたもの（速さ・加速・感度）。</summary>
    public static SliderScale Of(SettingField field)
    {
        const double Step = 0.1;
        double min = field.Min ?? 0, max = field.Max ?? 1;
        return new SliderScale(
            (int)Math.Round((max - min) / Step),
            tick => Math.Round(min + (tick * Step), 1),
            value => (value - min) / Step,
            value => value.ToString("0.0", CultureInfo.InvariantCulture));
    }

    public double ToValue(int tick) => _toValue(Math.Clamp(tick, 0, Last));

    /// <summary>いちばん近い目盛り。範囲の外の値は端に寄せる。</summary>
    public int ToTick(double value) => (int)Math.Clamp(Math.Round(_toTick(value), MidpointRounding.AwayFromZero), 0, Last);

    /// <summary>横に出す文字。</summary>
    public string Text(double value) => _text(value);
}
