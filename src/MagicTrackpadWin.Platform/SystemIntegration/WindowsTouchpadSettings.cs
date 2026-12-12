using System.Diagnostics;
using System.Runtime.Versioning;
using MagicTrackpadWin.Core.Config;
using Microsoft.Win32;

namespace MagicTrackpadWin.Platform.SystemIntegration;

/// <summary>
/// Windows のタッチパッド設定（HKCU\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad）を読む。
/// 読むだけで、書き換えはしない（変更は Windows の設定画面で行ってもらう）。
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsTouchpadSettings
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";

    /// <summary>今の設定を読む。読めなければ Available = false の状態を返す。</summary>
    public static WindowsTouchpadState Read()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            if (key is null)
            {
                return new WindowsTouchpadState(null);
            }

            var values = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in key.GetValueNames())
            {
                if (key.GetValue(name) is int v)
                {
                    values[name] = v;
                }
            }

            using (var status = key.OpenSubKey("Status"))
            {
                if (status?.GetValue("Enabled") is int enabled)
                {
                    values[@"Status\Enabled"] = enabled;
                }
            }

            return new WindowsTouchpadState(values.Count == 0 ? null : values);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return new WindowsTouchpadState(null);
        }
    }

    /// <summary>Windows の「タッチパッド」設定ページを開く。開けなければ false。</summary>
    public static bool OpenSettingsPage()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("ms-settings:devices-touchpad") { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
