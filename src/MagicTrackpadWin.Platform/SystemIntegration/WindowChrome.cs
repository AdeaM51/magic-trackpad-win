using MagicTrackpadWin.Core.Ui;
using MagicTrackpadWin.Platform.Native;

namespace MagicTrackpadWin.Platform.SystemIntegration;

/// <summary>窓の外枠の見た目（Windows 11 の機能。使えない Windows では何もしない）。</summary>
public static class WindowChrome
{
    /// <summary>枠のない窓（メニューなど）の角を丸くし、枠の色を付ける。できなければ false。</summary>
    public static bool RoundCorners(IntPtr window, Rgb border)
    {
        int round = Dwm.DWMWCP_ROUND;
        if (Dwm.DwmSetWindowAttribute(window, Dwm.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)) != 0)
        {
            return false;
        }

        int color = border.R | (border.G << 8) | (border.B << 16);
        return Dwm.DwmSetWindowAttribute(window, Dwm.DWMWA_BORDER_COLOR, ref color, sizeof(int)) == 0;
    }
}
