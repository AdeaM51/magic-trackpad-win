using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.Core.Tests;

public class StartupEntryTests
{
    private const string Exe = @"C:\My Apps\MagicTrackpadWin.exe";
    private const string OtherExe = @"D:\old\MagicTrackpadWin.exe";

    [Fact]
    public void Command_CanBeReadBack() => Assert.Equal(Exe, StartupEntry.ExePath(StartupEntry.Command(Exe)));

    [Theory]
    [InlineData(@"C:\Apps\MagicTrackpadWin.exe --minimized", @"C:\Apps\MagicTrackpadWin.exe")]
    [InlineData(@"  C:\Apps\MagicTrackpadWin.exe  ", @"C:\Apps\MagicTrackpadWin.exe")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("\"", null)]
    [InlineData("\"\" --minimized", null)]
    [InlineData(null, null)]
    public void ExePath_HandlesOtherForms(string? command, string? expected) => Assert.Equal(expected, StartupEntry.ExePath(command));

    [Fact]
    public void Off_NeverRegisters()
    {
        Assert.False(StartupEntry.NeedsRegistration(false, null, _ => false));
        Assert.False(StartupEntry.NeedsRegistration(false, StartupEntry.Command(OtherExe), _ => false));
    }

    [Fact]
    public void On_RegistersWhenMissing()
    {
        // 設定ファイルを別の PC に写したとき。
        Assert.True(StartupEntry.NeedsRegistration(true, null, _ => true));
        Assert.True(StartupEntry.NeedsRegistration(true, "", _ => true));
    }

    [Fact]
    public void On_RegistersWhenExeIsGone()
    {
        // exe の置き場所を変えたとき。
        Assert.True(StartupEntry.NeedsRegistration(true, StartupEntry.Command(OtherExe), path => path == Exe));
    }

    [Fact]
    public void On_KeepsEntryThatStillWorks()
    {
        // 登録先の exe があれば、別の場所の写しを起動しても書き換えない。
        Assert.False(StartupEntry.NeedsRegistration(true, StartupEntry.Command(Exe), path => path == Exe));
        Assert.False(StartupEntry.NeedsRegistration(true, StartupEntry.Command(OtherExe), _ => true));
    }
}
