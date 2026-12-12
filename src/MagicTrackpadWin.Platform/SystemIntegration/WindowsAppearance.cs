using System.Runtime.Versioning;
using MagicTrackpadWin.Core.Ui;
using MagicTrackpadWin.Platform.Native;
using Microsoft.Win32;

namespace MagicTrackpadWin.Platform.SystemIntegration;

/// <summary>
/// Windows の見た目の設定（読むだけ。書き換えない）。
/// 変わったかどうかは、record の比較（==）で調べられる。
/// </summary>
/// <param name="LightTaskbar">タスクバーと通知領域が明るいテーマか。</param>
/// <param name="Accent">アクセント色。</param>
/// <param name="Animations">画面の動き（アニメーション）を使う設定か。</param>
[SupportedOSPlatform("windows")]
public sealed record WindowsAppearance(bool LightTaskbar, Rgb Accent, bool Animations)
{
    private const string ThemeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string ColorKey = @"Software\Microsoft\Windows\DWM";

    /// <summary>読めないときの色（Windows 11 の最初のアクセント色）。</summary>
    private static readonly Rgb DefaultAccent = new(0x00, 0x67, 0xC0);

    /// <summary>今の設定を読む。読めない項目は、Windows 11 の最初の状態とみなす。</summary>
    public static WindowsAppearance Read()
    {
        bool light = ReadInt(ThemeKey, "SystemUsesLightTheme") is not 0;
        var accent = ReadInt(ColorKey, "AccentColor") is int abgr ? Rgb.FromAbgr(unchecked((uint)abgr)) : DefaultAccent;
        return new WindowsAppearance(light, accent, AnimationsEnabled());
    }

    private static int? ReadInt(string path, string name)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            return key?.GetValue(name) as int?;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static bool AnimationsEnabled()
    {
        int on = 1;
        return !User32.SystemParametersInfo(User32.SPI_GETCLIENTAREAANIMATION, 0, ref on, 0) || on != 0;
    }
}
