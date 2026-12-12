using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.Core.Tests;

public class HapticTests
{
    [Theory]
    [InlineData("F1 02 01")]
    [InlineData("0xF1,0x02,0x01")]
    [InlineData("f10201")]
    [InlineData("F1-02-01")]
    public void HexBytes_AcceptsCommonFormats(string text)
    {
        Assert.True(HexBytes.TryParse(text, out var bytes, out var error), error);
        Assert.Equal(new byte[] { 0xF1, 0x02, 0x01 }, bytes);
    }

    [Theory]
    [InlineData("F1 0")]
    [InlineData("ZZ 01")]
    [InlineData("F1")]
    public void HexBytes_RejectsInvalid(string text)
    {
        Assert.False(HexBytes.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void HexBytes_EmptyIsValidAndEmpty()
    {
        Assert.True(HexBytes.TryParse("  ", out var bytes, out _));
        Assert.Empty(bytes);
    }

    [Fact]
    public void Build_DefaultSendsNothing()
    {
        // 送信形式が未解明のため、既定では何も送らない。
        Assert.Empty(HapticReports.Build(new ClickFeelSettings()));
    }

    [Fact]
    public void Build_PicksStrengthAndSilentReports()
    {
        var s = new ClickFeelSettings
        {
            Strength = ClickStrength.Medium,
            LightReportHex = "AA 01",
            MediumReportHex = "AA 02",
            FirmReportHex = "AA 03",
            SilentClicking = false,
            SilentOnReportHex = "BB 01",
            SilentOffReportHex = "BB 00",
        };
        var reports = HapticReports.Build(s);
        Assert.Equal(2, reports.Count);
        Assert.Equal(new byte[] { 0xAA, 0x02 }, reports[0]);
        Assert.Equal(new byte[] { 0xBB, 0x00 }, reports[1]);
    }

    [Fact]
    public void Validator_WarnsAboutBadHex()
    {
        var s = new AppSettings();
        s.ClickFeel.FirmReportHex = "XYZ";
        Assert.Contains(SettingsValidator.Normalize(s), w => w.Contains("クリックの感触", StringComparison.Ordinal));
    }

    [Fact]
    public void NewSections_SurviveRoundTripAndOldFiles()
    {
        // 新しい項目がない古い設定ファイルでも、既定値で補われる。
        var old = SettingsSerializer.Deserialize("{ \"SchemaVersion\": 1, \"Pointer\": { \"Speed\": 1.2 } }");
        Assert.True(old.ThreeFingerDrag.Enabled);
        Assert.Equal("Win+W", old.TapClick.FourFingerTap.Keys);
        Assert.False(old.Swipe.TwoFingerFastSwipe); // v3 の既定は「動作なし」
        Assert.Equal(ClickStrength.Firm, old.ClickFeel.Strength);

        var s = new AppSettings();
        s.ThreeFingerDrag.DropWhenFingerLifted = false;
        s.ClickFeel.Strength = ClickStrength.Light;
        var back = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(s));
        Assert.False(back.ThreeFingerDrag.DropWhenFingerLifted);
        Assert.Equal(ClickStrength.Light, back.ClickFeel.Strength);
    }
}
