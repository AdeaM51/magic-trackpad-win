using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using MagicTrackpadWin.Core.Input;
using MagicTrackpadWin.Platform.Native;

namespace MagicTrackpadWin.Platform.Hid;

/// <summary>
/// Precision Touchpad（Digitizer 0x0D / Touch Pad 0x05）の入力レポートを、プリパースデータ（HidP）で解析する。
/// 指ごとのリンクコレクション（Finger 0x22）を記述子から見つけ、値を取り出して Core の PtpRawReport にする。
/// 数値から接触への変換（mm 換算・複数レポートの結合）は Core の PtpFrameAssembler が行う。
/// </summary>
public sealed class PtpHidParser : IDisposable
{
    public const ushort UsagePageGeneric = 0x01;
    public const ushort UsagePageDigitizer = 0x0D;
    public const ushort UsagePageButton = 0x09;
    public const ushort UsageTouchPad = 0x05;
    private const ushort UsageX = 0x30;
    private const ushort UsageY = 0x31;
    private const ushort UsageTipPressure = 0x30;
    private const ushort UsageFinger = 0x22;
    private const ushort UsageTipSwitch = 0x42;
    private const ushort UsageConfidence = 0x47;
    private const ushort UsageWidth = 0x48;
    private const ushort UsageHeight = 0x49;
    private const ushort UsageContactId = 0x51;
    private const ushort UsageContactCount = 0x54;
    private const ushort UsageScanTime = 0x56;

    private readonly IntPtr _preparsed;
    private readonly FingerLayout[] _fingers;
    private readonly ValueField? _contactCount;
    private readonly ValueField? _scanTime;
    private readonly ushort _buttonLink;
    private readonly bool _hasButton;
    private readonly ushort[] _usageBuffer = new ushort[32];
    private bool _disposed;

    private PtpHidParser(IntPtr preparsed, byte reportId, int reportLength, FingerLayout[] fingers, ValueField? contactCount, ValueField? scanTime, bool hasButton, ushort buttonLink, PtpGeometry geometry, string description)
    {
        _preparsed = preparsed;
        ReportId = reportId;
        ReportLength = reportLength;
        _fingers = fingers;
        _contactCount = contactCount;
        _scanTime = scanTime;
        _hasButton = hasButton;
        _buttonLink = buttonLink;
        Geometry = geometry;
        Description = description;
    }

    /// <summary>タッチデータの入力レポート ID（USB-C モデルと PTP ドライバー v2.3 では 0x05）。</summary>
    public byte ReportId { get; }

    /// <summary>入力レポートの長さ（レポート ID を含む。USB-C モデルと PTP ドライバー v2.3 では 112）。</summary>
    public int ReportLength { get; }

    /// <summary>1レポートに入る指の枠数（USB-C モデルと PTP ドライバー v2.3 では 5）。</summary>
    public int SlotCount => _fingers.Length;

    public PtpGeometry Geometry { get; }

    /// <summary>診断・ログ用の記述子の要約。</summary>
    public string Description { get; }

    /// <summary>
    /// プリパースデータ（GetRawInputDeviceInfo の RIDI_PREPARSEDDATA）から解析器を作る。
    /// PTP の形式でなければ null と理由を返す。データはこのインスタンスが複製して保持する。
    /// </summary>
    public static PtpHidParser? Create(byte[] preparsedData, out string? error)
    {
        error = null;
        var ptr = Marshal.AllocHGlobal(preparsedData.Length);
        Marshal.Copy(preparsedData, 0, ptr, preparsedData.Length);
        try
        {
            var parser = Build(ptr, out error);
            if (parser is null)
            {
                Marshal.FreeHGlobal(ptr);
            }

            return parser;
        }
        catch
        {
            Marshal.FreeHGlobal(ptr);
            throw;
        }
    }

    private static PtpHidParser? Build(IntPtr pp, out string? error)
    {
        error = null;
        if (HidNative.HidP_GetCaps(pp, out var caps) != HidNative.HIDP_STATUS_SUCCESS)
        {
            error = "HID の能力情報を読めませんでした。";
            return null;
        }

        if (caps.UsagePage != UsagePageDigitizer || caps.Usage != UsageTouchPad)
        {
            error = $"Precision Touchpad ではありません（UsagePage 0x{caps.UsagePage:X4} / Usage 0x{caps.Usage:X4}）。";
            return null;
        }

        var values = GetValueCaps(pp, caps.NumberInputValueCaps);
        var buttons = GetButtonCaps(pp, caps.NumberInputButtonCaps);

        // X を持つリンクコレクションを「指1本分」とみなす（PTP の Finger コレクション）。
        var xCaps = values.Where(v => Is(v, UsagePageGeneric, UsageX)).OrderBy(v => v.LinkCollection).ToArray();
        if (xCaps.Length == 0)
        {
            error = "記述子に指の X 座標がありません。";
            return null;
        }

        byte reportId = xCaps[0].ReportID;
        var fingers = new List<FingerLayout>();
        foreach (var xc in xCaps)
        {
            ushort link = xc.LinkCollection;
            var inLink = values.Where(v => v.LinkCollection == link && v.ReportID == reportId).ToArray();
            var y = inLink.FirstOrDefault(v => Is(v, UsagePageGeneric, UsageY));
            var id = inLink.FirstOrDefault(v => Is(v, UsagePageDigitizer, UsageContactId));
            if (y.BitSize == 0 || id.BitSize == 0)
            {
                continue;
            }

            fingers.Add(new FingerLayout(
                link,
                new ValueField(xc),
                new ValueField(y),
                new ValueField(id),
                Optional(inLink, UsagePageDigitizer, UsageWidth),
                Optional(inLink, UsagePageDigitizer, UsageHeight),
                Optional(inLink, UsagePageDigitizer, UsageTipPressure),
                buttons.Any(b => b.LinkCollection == link && HasUsage(b, UsagePageDigitizer, UsageConfidence))));
        }

        if (fingers.Count == 0)
        {
            error = "記述子に指の枠（X/Y/接触ID）が見つかりません。";
            return null;
        }

        var contactCount = values.Where(v => Is(v, UsagePageDigitizer, UsageContactCount) && v.ReportID == reportId).Select(v => (ValueField?)new ValueField(v)).FirstOrDefault();
        var scanTime = values.Where(v => Is(v, UsagePageDigitizer, UsageScanTime) && v.ReportID == reportId).Select(v => (ValueField?)new ValueField(v)).FirstOrDefault();
        var button = buttons.FirstOrDefault(b => b.UsagePage == UsagePageButton && b.ReportID == reportId);
        bool hasButton = button.UsagePage == UsagePageButton;

        var f0 = fingers[0];
        var geometry = new PtpGeometry(ToAxis(f0.X.Caps, DeviceGeometry.MagicTrackpad2.WidthMm), ToAxis(f0.Y.Caps, DeviceGeometry.MagicTrackpad2.HeightMm));

        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"レポートID 0x{reportId:X2} / 長さ {caps.InputReportByteLength} / 指の枠 {fingers.Count}");
        sb.Append(CultureInfo.InvariantCulture, $" / X {f0.X.Caps.LogicalMin}〜{f0.X.Caps.LogicalMax}（{geometry.X.SizeMm:0.#}mm）");
        sb.Append(CultureInfo.InvariantCulture, $" / Y {f0.Y.Caps.LogicalMin}〜{f0.Y.Caps.LogicalMax}（{geometry.Y.SizeMm:0.#}mm）");
        sb.Append($" / 接触数 {(contactCount is null ? "なし" : "あり")} / ボタン {(hasButton ? "あり" : "なし")}");
        sb.Append($" / 幅 {(f0.Width is null ? "なし" : "あり")} / 圧力 {(f0.Pressure is null ? "なし" : "あり")} / Confidence {(f0.HasConfidence ? "あり" : "なし")}");

        return new PtpHidParser(pp, reportId, caps.InputReportByteLength, fingers.ToArray(), contactCount, scanTime, hasButton, button.LinkCollection, geometry, sb.ToString());
    }

    /// <summary>入力レポート1件を解析する。対象外のレポート ID なら null。</summary>
    public PtpRawReport? Parse(byte[] report, int length)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (length < 1 || report[0] != ReportId)
        {
            return null;
        }

        uint len = (uint)length;
        var slots = new PtpRawContact[_fingers.Length];
        for (int i = 0; i < _fingers.Length; i++)
        {
            var f = _fingers[i];
            bool tip = false, confidence = !f.HasConfidence;
            uint n = (uint)_usageBuffer.Length;
            if (HidNative.HidP_GetUsages(HidNative.HidP_Input, UsagePageDigitizer, f.Link, _usageBuffer, ref n, _preparsed, report, len) == HidNative.HIDP_STATUS_SUCCESS)
            {
                for (int k = 0; k < n; k++)
                {
                    tip |= _usageBuffer[k] == UsageTipSwitch;
                    confidence |= _usageBuffer[k] == UsageConfidence;
                }
            }

            slots[i] = new PtpRawContact(
                ContactId: Read(f.Id, report, len),
                X: Read(f.X, report, len),
                Y: Read(f.Y, report, len),
                Width: f.Width is { } w ? Read(w, report, len) : 0,
                Height: f.Height is { } h ? Read(h, report, len) : 0,
                Pressure: f.Pressure is { } p ? Read(p, report, len) : 0,
                Tip: tip,
                Confidence: confidence);
        }

        int count = _contactCount is { } cc ? Read(cc, report, len) : slots.Count(s => s.Tip);
        int scan = _scanTime is { } st ? Read(st, report, len) : 0;
        bool button = false;
        if (_hasButton)
        {
            uint n = (uint)_usageBuffer.Length;
            if (HidNative.HidP_GetUsages(HidNative.HidP_Input, UsagePageButton, _buttonLink, _usageBuffer, ref n, _preparsed, report, len) == HidNative.HIDP_STATUS_SUCCESS)
            {
                button = n > 0;
            }
        }

        return new PtpRawReport(slots, count, button, scan);
    }

    private int Read(ValueField field, byte[] report, uint len)
    {
        var c = field.Caps;
        if (HidNative.HidP_GetUsageValue(HidNative.HidP_Input, c.UsagePage, c.LinkCollection, c.UsageMin, out uint v, _preparsed, report, len) != HidNative.HIDP_STATUS_SUCCESS)
        {
            return 0;
        }

        return HidUnits.SignExtend(v, c.BitSize, c.LogicalMin);
    }

    private static PtpAxis ToAxis(HidNative.HIDP_VALUE_CAPS c, double fallbackMm)
    {
        double size = HidUnits.PhysicalSizeMm(c.PhysicalMin, c.PhysicalMax, c.Units, c.UnitsExp) ?? fallbackMm;
        if (size < 20 || size > 400)
        {
            // 単位の記述がおかしい場合は Magic Trackpad の実寸を使う。
            size = fallbackMm;
        }

        return new PtpAxis(c.LogicalMin, c.LogicalMax, size);
    }

    private static bool Is(HidNative.HIDP_VALUE_CAPS v, ushort page, ushort usage) =>
        v.UsagePage == page && (v.IsRange != 0 ? usage >= v.UsageMin && usage <= v.UsageMax : v.UsageMin == usage);

    private static bool HasUsage(HidNative.HIDP_BUTTON_CAPS b, ushort page, ushort usage) =>
        b.UsagePage == page && (b.IsRange != 0 ? usage >= b.UsageMin && usage <= b.UsageMax : b.UsageMin == usage);

    private static ValueField? Optional(HidNative.HIDP_VALUE_CAPS[] caps, ushort page, ushort usage)
    {
        foreach (var c in caps)
        {
            if (Is(c, page, usage))
            {
                return new ValueField(c);
            }
        }

        return null;
    }

    private static HidNative.HIDP_VALUE_CAPS[] GetValueCaps(IntPtr pp, ushort count)
    {
        if (count == 0)
        {
            return Array.Empty<HidNative.HIDP_VALUE_CAPS>();
        }

        var arr = new HidNative.HIDP_VALUE_CAPS[count];
        ushort n = count;
        return HidNative.HidP_GetValueCaps(HidNative.HidP_Input, arr, ref n, pp) == HidNative.HIDP_STATUS_SUCCESS ? arr[..n] : Array.Empty<HidNative.HIDP_VALUE_CAPS>();
    }

    private static HidNative.HIDP_BUTTON_CAPS[] GetButtonCaps(IntPtr pp, ushort count)
    {
        if (count == 0)
        {
            return Array.Empty<HidNative.HIDP_BUTTON_CAPS>();
        }

        var arr = new HidNative.HIDP_BUTTON_CAPS[count];
        ushort n = count;
        return HidNative.HidP_GetButtonCaps(HidNative.HidP_Input, arr, ref n, pp) == HidNative.HIDP_STATUS_SUCCESS ? arr[..n] : Array.Empty<HidNative.HIDP_BUTTON_CAPS>();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Marshal.FreeHGlobal(_preparsed);
    }

    private readonly record struct ValueField(HidNative.HIDP_VALUE_CAPS Caps);

    private sealed record FingerLayout(ushort Link, ValueField X, ValueField Y, ValueField Id, ValueField? Width, ValueField? Height, ValueField? Pressure, bool HasConfidence);
}
