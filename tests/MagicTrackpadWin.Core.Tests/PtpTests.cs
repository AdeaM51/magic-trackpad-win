using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Gestures;
using MagicTrackpadWin.Core.Input;

namespace MagicTrackpadWin.Core.Tests;

public class PtpTests
{
    // 実機の値に近い座標系（論理 0〜7612 / 0〜5065、160 x 115 mm）。
    private static readonly PtpGeometry Geo = new(new PtpAxis(0, 7612, 160.0), new PtpAxis(0, 5065, 114.9));

    private static PtpRawContact Finger(int id, int x, int y, bool tip = true, bool confidence = true) =>
        new(id, x, y, Width: 252, Height: 192, Pressure: 12, tip, confidence);

    private static PtpRawReport Report(int count, bool button = false, params PtpRawContact[] slots)
    {
        var all = slots.ToList();
        while (all.Count < 5)
        {
            all.Add(default);
        }

        return new PtpRawReport(all, count, button, ScanTime: 100);
    }

    [Fact]
    public void Axis_MapsLogicalRangeToMillimeters()
    {
        Assert.Equal(0, Geo.X.ToMm(0), 6);
        Assert.Equal(160.0, Geo.X.ToMm(7612), 6);
        Assert.Equal(80.0, Geo.X.ToMm(3806), 6);
        // 範囲外は端に丸める。
        Assert.Equal(0, Geo.Y.ToMm(-100), 6);
        Assert.Equal(114.9, Geo.Y.ToMm(9999), 6);
    }

    [Theory]
    [InlineData(0x0Eu, -2)]
    [InlineData(0x0Fu, -1)]
    [InlineData(0x00u, 0)]
    [InlineData(0x03u, 3)]
    [InlineData(0x08u, -8)]
    public void DecodeExponent_IsFourBitTwosComplement(uint raw, int expected) =>
        Assert.Equal(expected, HidUnits.DecodeExponent(raw));

    [Fact]
    public void PhysicalSize_ConvertsCentimetersAndInches()
    {
        // 0〜1600 x 10^-2 cm = 16 cm = 160 mm。
        Assert.Equal(160.0, HidUnits.PhysicalSizeMm(0, 1600, HidUnits.Centimeter, 0x0E)!.Value, 6);
        // 0〜630 x 10^-2 inch = 6.3 inch = 160.02 mm。
        Assert.Equal(160.02, HidUnits.PhysicalSizeMm(0, 630, HidUnits.Inch, 0x0E)!.Value, 6);
        Assert.Null(HidUnits.PhysicalSizeMm(0, 0, HidUnits.Centimeter, 0));
        Assert.Null(HidUnits.PhysicalSizeMm(0, 100, 0x00, 0));
    }

    [Theory]
    [InlineData(0xFFFFu, 16, -100, -1)]
    [InlineData(0x8000u, 16, -100, -32768)]
    [InlineData(0x7FFFu, 16, -100, 32767)]
    [InlineData(0xFFFFu, 16, 0, 65535)]
    [InlineData(0x1FFFu, 13, -3678, -1)]
    public void SignExtend_OnlyWhenLogicalMinIsNegative(uint value, int bits, int logicalMin, int expected) =>
        Assert.Equal(expected, HidUnits.SignExtend(value, bits, logicalMin));

    [Fact]
    public void Assembler_SingleReport_ProducesFrameWithAllContacts()
    {
        var a = new PtpFrameAssembler(Geo);
        Assert.True(a.TryAdd(Report(2, false, Finger(1, 3196, 3123), Finger(2, 1000, 500)), 10, out var f));
        Assert.NotNull(f);
        Assert.Equal(2, f!.Contacts.Count);
        Assert.All(f.Contacts, c => Assert.True(c.IsDown));
        Assert.Equal(1, f.Contacts[0].Id);
        Assert.Equal(Geo.X.ToMm(3196), f.Contacts[0].X, 6);
        Assert.Equal(Geo.Y.ToMm(3123), f.Contacts[0].Y, 6);
        Assert.Equal(252, f.Contacts[0].TouchMajor);
        Assert.Equal(192, f.Contacts[0].TouchMinor);
        Assert.Equal(12, f.Contacts[0].Pressure);
        Assert.False(f.ButtonPressed);
        Assert.Equal(10, f.TimestampMs);
    }

    [Fact]
    public void Assembler_IgnoresSlotsBeyondContactCount()
    {
        var a = new PtpFrameAssembler(Geo);
        Assert.True(a.TryAdd(Report(1, false, Finger(1, 100, 100), Finger(9, 200, 200)), 0, out var f));
        Assert.Single(f!.Contacts);
    }

    [Fact]
    public void Assembler_HybridMode_WaitsForContinuationReports()
    {
        var a = new PtpFrameAssembler(Geo);
        var first = Report(7, false, Finger(1, 1, 1), Finger(2, 2, 2), Finger(3, 3, 3), Finger(4, 4, 4), Finger(5, 5, 5));
        Assert.False(a.TryAdd(first, 0, out var none));
        Assert.Null(none);

        var second = Report(0, true, Finger(6, 6, 6), Finger(7, 7, 7), Finger(8, 8, 8));
        Assert.True(a.TryAdd(second, 1, out var f));
        Assert.Equal(7, f!.Contacts.Count);
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, f.Contacts.Select(c => c.Id));
        Assert.True(f.ButtonPressed);
    }

    [Fact]
    public void Assembler_NewFrameDiscardsIncompletePrevious()
    {
        var a = new PtpFrameAssembler(Geo);
        Assert.False(a.TryAdd(Report(6, false, Finger(1, 1, 1), Finger(2, 2, 2), Finger(3, 3, 3), Finger(4, 4, 4), Finger(5, 5, 5)), 0, out _));
        Assert.True(a.TryAdd(Report(1, false, Finger(9, 9, 9)), 1, out var f));
        Assert.Equal(9, Assert.Single(f!.Contacts).Id);
    }

    [Fact]
    public void Assembler_LiftedFingerIsReportedAsNotDown()
    {
        var a = new PtpFrameAssembler(Geo);
        Assert.True(a.TryAdd(Report(1, false, Finger(1, 100, 100, tip: false)), 0, out var f));
        Assert.False(Assert.Single(f!.Contacts).IsDown);
    }

    [Fact]
    public void Assembler_LowConfidenceContactIsExcluded()
    {
        var a = new PtpFrameAssembler(Geo);
        Assert.True(a.TryAdd(Report(2, false, Finger(1, 100, 100), Finger(2, 500, 500, confidence: false)), 0, out var f));
        Assert.Equal(1, Assert.Single(f!.Contacts).Id);
    }

    [Fact]
    public void Assembler_ZeroContactsWithoutPending_IsEmptyFrameWithButton()
    {
        var a = new PtpFrameAssembler(Geo);
        Assert.True(a.TryAdd(Report(0, true), 5, out var f));
        Assert.Empty(f!.Contacts);
        Assert.True(f.ButtonPressed);
    }

    [Fact]
    public void Geometry_ConvertsToDeviceGeometry()
    {
        var d = Geo.ToDeviceGeometry();
        Assert.Equal(160.0, d.WidthMm);
        Assert.Equal(114.9, d.HeightMm);
        Assert.Equal(Geo.X.ToMm(1234), d.ToMmX(1234), 6);
    }

    [Fact]
    public void Coordination_Legacy_EverythingIsHandledByApp()
    {
        var s = new AppSettings();
        var e = GestureCoordination.Apply(s, precisionTouchpad: false, new WindowsTouchpadState(new Dictionary<string, int> { [@"Status\Enabled"] = 1 }));
        Assert.NotSame(s, e);
        Assert.True(e.Pointer.Enabled);
        Assert.True(e.Scroll.Enabled);
        Assert.True(e.Pinch.TwoFinger.Enabled);
        Assert.Equal(ActionType.LeftClick, e.TapClick.OneFingerTap.Type);
        Assert.Equal(MouseButtonKind.Left, e.TapClick.OneFingerClick);
        // 「動作なし」（既定でオフの2本指で払う操作）は旧方式でも使わない。
        Assert.False(e.Swipe.TwoFingerFastSwipe);
        Assert.Equal("Win+Tab", e.Swipe.FourFingerUp.Keys);
    }

    [Fact]
    public void Coordination_EngineEmitsNoPointerOrScrollButStillThreeFingerDrag()
    {
        var settings = GestureCoordination.Apply(new AppSettings(), precisionTouchpad: true, new WindowsTouchpadState(new Dictionary<string, int> { [@"Status\Enabled"] = 1, ["ThreeFingerSlideEnabled"] = 0 }));
        var sink = new RecordingGestureSink();
        var engine = new GestureEngine(sink, settings);
        var a = new PtpFrameAssembler(Geo);
        double t = 0;

        void Feed(params PtpRawContact[] fingers)
        {
            Assert.True(a.TryAdd(Report(fingers.Length, false, fingers), t, out var f));
            engine.Process(f!);
            t += 10;
        }

        // 1本指で動かす → ポインタは出さない。
        for (int i = 0; i < 10; i++)
        {
            Feed(Finger(1, 2000 + (i * 100), 2000));
        }

        Feed();
        // 2本指で縦に動かす → スクロールも出さない。
        for (int i = 0; i < 10; i++)
        {
            Feed(Finger(1, 2000, 2000 + (i * 100)), Finger(2, 3000, 2000 + (i * 100)));
        }

        Feed();
        Assert.Empty(sink.Of<PointerMoved>());
        Assert.Empty(sink.Of<Scrolled>());

        // 3本指で動かす → ドラッグ（ボタン押下＋移動）は出す。
        for (int i = 0; i < 10; i++)
        {
            Feed(Finger(1, 2000 + (i * 100), 2000), Finger(2, 2600 + (i * 100), 2000), Finger(3, 3200 + (i * 100), 2000));
        }

        Feed();
        Assert.Contains(sink.Of<ButtonChanged>(), b => b.IsDown && b.Button == MouseButtonKind.Left);
        Assert.NotEmpty(sink.Of<PointerMoved>());
        Assert.Contains(sink.Of<ButtonChanged>(), b => !b.IsDown);
    }
}
