using MagicTrackpadWin.Core.Logging;

namespace MagicTrackpadWin.Core.Tests;

public class UserNameMaskTests
{
    private const string Home = @"C:\Users\taro";

    [Theory]
    [InlineData(@"設定ファイル: C:\Users\taro\AppData\Roaming\MagicTrackpadWin\settings.json", @"設定ファイル: %USERPROFILE%\AppData\Roaming\MagicTrackpadWin\settings.json")]
    [InlineData(@"c:\users\TARO\x と C:\Users\taro\y", @"%USERPROFILE%\x と %USERPROFILE%\y")]
    [InlineData(@"D:\Profiles\taro\AppData\Local", @"D:\Profiles\%USERNAME%\AppData\Local")]
    [InlineData(@"C:\Users\taroimo\x", @"C:\Users\taroimo\x")]
    [InlineData(@"\\?\hid#vid_05ac&pid_0324&mi_01#7&1&0&0000#{4d1e55b2}", @"\\?\hid#vid_05ac&pid_0324&mi_01#7&1&0&0000#{4d1e55b2}")]
    public void Hide_ReplacesOnlyTheUsersFolder(string text, string expected) =>
        Assert.Equal(expected, UserNameMask.Hide(text, Home, "taro"));

    [Theory]
    [InlineData("", "")]
    [InlineData(@"C:\", "")]
    public void Hide_LeavesTextAloneWhenTheFolderIsUnknown(string home, string name) =>
        Assert.Equal(@"C:\Windows\x", UserNameMask.Hide(@"C:\Windows\x", home, name));
}
