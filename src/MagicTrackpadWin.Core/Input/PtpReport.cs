namespace MagicTrackpadWin.Core.Input;

// Windows Precision Touchpad（PTP）形式のタッチレポートを、Core の TouchFrame に変換する部分。
// HID の値の取り出し（HidP_*）は Platform が行い、ここでは取り出した数値だけを扱う（Windows 非依存）。

/// <summary>PTP の座標軸1本分の範囲（HID の論理値と物理寸法）。</summary>
public readonly record struct PtpAxis(int LogicalMin, int LogicalMax, double SizeMm)
{
    public double ToMm(int raw)
    {
        int span = LogicalMax - LogicalMin;
        if (span <= 0)
        {
            return 0;
        }

        double mm = (raw - LogicalMin) / (double)span * SizeMm;
        return Math.Clamp(mm, 0, SizeMm);
    }
}

/// <summary>PTP デバイスの座標系（X は右、Y は手前が正。左上が原点）。</summary>
public sealed record PtpGeometry(PtpAxis X, PtpAxis Y)
{
    /// <summary>GestureEngine などで使う DeviceGeometry に変換する。</summary>
    public DeviceGeometry ToDeviceGeometry() => new(X.LogicalMin, X.LogicalMax, Y.LogicalMin, Y.LogicalMax, X.SizeMm, Y.SizeMm);
}

/// <summary>PTP レポートの指1本分の枠（HID から取り出したままの値）。</summary>
public readonly record struct PtpRawContact(
    int ContactId,
    int X,
    int Y,
    int Width,
    int Height,
    int Pressure,
    bool Tip,
    bool Confidence);

/// <summary>PTP の入力レポート1件分。Slots はレポート内の全枠（有効な枠数は ContactCount で決まる）。</summary>
public sealed record PtpRawReport(IReadOnlyList<PtpRawContact> Slots, int ContactCount, bool Button, int ScanTime);

/// <summary>HID の単位（Unit / UnitExponent）から寸法を求める。</summary>
public static class HidUnits
{
    /// <summary>SI 系の長さ（cm）。</summary>
    public const uint Centimeter = 0x11;

    /// <summary>英国式の長さ（inch）。</summary>
    public const uint Inch = 0x13;

    /// <summary>HID の UnitExponent（4 ビットの 2 の補数）を整数にする。</summary>
    public static int DecodeExponent(uint unitExponent)
    {
        int e = (int)(unitExponent & 0x0F);
        return e >= 8 ? e - 16 : e;
    }

    /// <summary>物理範囲を mm に換算する。単位が長さでない・範囲がない場合は null。</summary>
    public static double? PhysicalSizeMm(int physicalMin, int physicalMax, uint unit, uint unitExponent)
    {
        int span = physicalMax - physicalMin;
        if (span <= 0)
        {
            return null;
        }

        double scale = Math.Pow(10, DecodeExponent(unitExponent));
        return (unit & 0xFF) switch
        {
            Centimeter => span * scale * 10.0,
            Inch => span * scale * 25.4,
            _ => null,
        };
    }

    /// <summary>
    /// 論理値の範囲が負を含む場合に、HidP_GetUsageValue が返す符号なしの値を符号付きに戻す。
    /// </summary>
    public static int SignExtend(uint value, int bitSize, int logicalMin)
    {
        if (logicalMin >= 0 || bitSize <= 0 || bitSize >= 32)
        {
            return unchecked((int)value);
        }

        uint signBit = 1u << (bitSize - 1);
        uint mask = (1u << bitSize) - 1;
        value &= mask;
        return (value & signBit) != 0 ? unchecked((int)(value | ~mask)) : (int)value;
    }
}

/// <summary>
/// PTP レポートを TouchFrame にまとめる。
/// 指が1レポートの枠数より多い場合、PTP は「最初のレポートに合計本数、続くレポートは 0」を送る（ハイブリッド方式）ため、
/// 合計本数がそろうまで貯めてから1フレームとして出す。
/// <para>Tip（接触）が 0 の枠は離れた指として IsDown = false で含める。Confidence が 0 の枠は手のひら等として除外する。</para>
/// </summary>
public sealed class PtpFrameAssembler
{
    private readonly List<TouchContact> _pending = new();
    private int _expected;
    private int _collected;
    private bool _pendingButton;

    public PtpFrameAssembler(PtpGeometry geometry) => Geometry = geometry;

    public PtpGeometry Geometry { get; }

    /// <summary>途中まで貯めた分を捨てる（切断時など）。</summary>
    public void Reset()
    {
        _pending.Clear();
        _expected = 0;
        _collected = 0;
        _pendingButton = false;
    }

    /// <summary>レポートを1件加える。フレームが完成したら true。</summary>
    public bool TryAdd(PtpRawReport report, double timestampMs, out TouchFrame? frame)
    {
        frame = null;
        if (report.ContactCount > 0)
        {
            // 新しいフレームの始まり。前のフレームが未完成なら捨てる（取りこぼし）。
            _pending.Clear();
            _collected = 0;
            _expected = report.ContactCount;
            _pendingButton = report.Button;
        }
        else if (_expected == 0)
        {
            // 指が1本もない（ボタンだけ・全指が離れた後）のレポート。
            frame = new TouchFrame(timestampMs, Array.Empty<TouchContact>(), report.Button);
            return true;
        }
        else
        {
            _pendingButton |= report.Button;
        }

        int take = Math.Min(_expected - _collected, report.Slots.Count);
        for (int i = 0; i < take; i++)
        {
            var slot = report.Slots[i];
            _collected++;
            if (slot.Tip && !slot.Confidence)
            {
                // 手のひら・意図しない接触は除外する。
                continue;
            }

            _pending.Add(ToContact(slot));
        }

        if (_collected < _expected)
        {
            return false;
        }

        frame = new TouchFrame(timestampMs, _pending.ToArray(), _pendingButton);
        Reset();
        return true;
    }

    private TouchContact ToContact(PtpRawContact s)
    {
        int major = Math.Max(s.Width, s.Height);
        int minor = Math.Min(s.Width, s.Height);
        return new TouchContact(
            Id: s.ContactId & 0x7FFFFFFF,
            X: Geometry.X.ToMm(s.X),
            Y: Geometry.Y.ToMm(s.Y),
            TouchMajor: major,
            TouchMinor: minor,
            Pressure: s.Pressure,
            Orientation: 0,
            IsDown: s.Tip);
    }
}
