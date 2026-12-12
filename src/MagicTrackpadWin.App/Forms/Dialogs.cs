using System.Diagnostics;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.SystemIntegration;

namespace MagicTrackpadWin.App.Forms;

/// <summary>利用者への知らせと確認の窓。</summary>
public static class Dialogs
{
    private const string AppName = "MagicTrackpadWin";

    public static void Warn(string text) =>
        MessageBox.Show(text, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    /// <summary>取り消せる形で確かめる。「はい」なら true。</summary>
    public static bool Confirm(string text) =>
        MessageBox.Show(text, AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    /// <summary>設定を変える（戻す）処理を行う。保存できなかったときは、設定は元のままなので、そのことを知らせる。</summary>
    /// <returns>設定が変わったら true。</returns>
    public static bool ChangeOrWarn(AppHost host, Func<bool> change)
    {
        try
        {
            return change();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            host.Log.Warn("Settings", "設定を保存できませんでした。", ex);
            Warn($"設定を保存できませんでした。変更は反映していません。\n\n{ex.Message}\n\nディスクの空きと、設定ファイルがほかのソフトで開かれていないかを確かめてください。");
            return false;
        }
    }

    /// <summary>Windows のタッチパッド設定を開く。</summary>
    public static void OpenWindowsTouchpadSettings()
    {
        if (!WindowsTouchpadSettings.OpenSettingsPage())
        {
            Warn("Windows のタッチパッド設定を開けませんでした。Windows の「設定」→「Bluetooth とデバイス」→「タッチパッド」から開いてください。");
        }
    }

    public static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            Warn($"フォルダを開けませんでした。\n{path}\n\n{ex.Message}");
        }
    }
}
