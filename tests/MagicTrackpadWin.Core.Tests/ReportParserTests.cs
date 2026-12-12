using MagicTrackpadWin.Core.Input;

namespace MagicTrackpadWin.Core.Tests;

public class ReportParserTests
{
    private static readonly DeviceGeometry Geo = DeviceGeometry.MagicTrackpad2;

    [Theory]
    [InlineData(-3678, -2479)]
    [InlineData(3934, 2586)]
    [InlineData(0, 0)]
    [InlineData(1234, -1000)]
    [InlineData(-1, 1)]
    public void EncodeDecode_RoundTripsRawCoordinates(int rawX, int rawY)
    {
        var buf = new byte[9];
        AppleTrackpadReportParser.EncodeFinger(buf, 5, rawX, rawY, 40, 30, 20, 10, down: true);
        var c = AppleTrackpadReportParser.DecodeFinger(buf, Geo);
        Assert.Equal(5, c.Id);
        Assert.True(c.IsDown);
        Assert.Equal(Geo.ToMmX(rawX), c.X, 6);
        Assert.Equal(Geo.ToMmY(rawY), c.Y, 6);
        Assert.Equal(40, c.TouchMajor);
        Assert.Equal(10, c.Pressure);
    }

    [Fact]
    public void DecodeFinger_MatchesLinuxBitLayout()
    {
        // x = 0x0123（t0=0x23, t1 下位5bit=0x01）、y 部分は 0、状態 0x40（接触中）。
        byte[] t = [0x23, 0x01, 0x00, 0x40, 0x10, 0x08, 0x05, 0x07, 0x83];
        var c = AppleTrackpadReportParser.DecodeFinger(t, Geo);
        Assert.Equal(Geo.ToMmX(0x0123), c.X, 6);
        Assert.Equal(Geo.ToMmY(0), c.Y, 6);
        Assert.Equal(3, c.Id);
        Assert.Equal(0, c.Orientation);
        Assert.True(c.IsDown);
    }

    [Fact]
    public void TryParse_BluetoothReportWithTwoFingers()
    {
        var report = AppleTrackpadReportParser.BuildBluetoothReport(Geo, button: true, (1, 40, 50), (2, 100, 60));
        Assert.True(AppleTrackpadReportParser.TryParse(report, 123, Geo, out var frame));
        Assert.NotNull(frame);
        Assert.True(frame!.ButtonPressed);
        Assert.Equal(2, frame.Contacts.Count);
        Assert.Equal(40, frame.Contacts[0].X, 0);
        Assert.Equal(60, frame.Contacts[1].Y, 0);
        Assert.Equal(123, frame.TimestampMs);
    }

    [Fact]
    public void TryParse_IgnoresZeroPaddedSlots()
    {
        // Windows は短いレポートを 0 埋めするので、105 バイトに広げても指は1本のまま。
        var report = AppleTrackpadReportParser.BuildBluetoothReport(Geo, false, (1, 80, 57));
        Array.Resize(ref report, 105);
        Assert.True(AppleTrackpadReportParser.TryParse(report, 0, Geo, out var frame));
        Assert.Single(frame!.Contacts);
    }

    [Fact]
    public void TryParse_RejectsOtherReportIds()
    {
        Assert.False(AppleTrackpadReportParser.TryParse(new byte[] { 0x10, 0x00, 0x00 }, 0, Geo, out _));
        Assert.False(AppleTrackpadReportParser.TryParse(new byte[] { 0x31 }, 0, Geo, out _));
    }

    [Fact]
    public void TryParse_LiftedFingerIsNotDown()
    {
        var report = new byte[4 + 9];
        report[0] = 0x31;
        AppleTrackpadReportParser.EncodeFinger(report.AsSpan(4), 1, 100, 100, 1, 1, 1, 1, down: false);
        Assert.True(AppleTrackpadReportParser.TryParse(report, 0, Geo, out var frame));
        Assert.False(frame!.Contacts[0].IsDown);
    }

    [Fact]
    public void Geometry_MapsRawRangeToMillimetres()
    {
        Assert.Equal(0, Geo.ToMmX((int)Geo.RawMinX), 6);
        Assert.Equal(Geo.WidthMm, Geo.ToMmX((int)Geo.RawMaxX), 6);
        Assert.Equal(Geo.HeightMm, Geo.ToMmY((int)Geo.RawMaxY), 6);
    }
}
