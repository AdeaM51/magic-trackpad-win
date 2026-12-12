namespace MagicTrackpadWin.Core.Config;

/// <summary>Windows 起動時の自動起動に登録する値の組み立てと、登録し直す必要があるかの判定。</summary>
public static class StartupEntry
{
    /// <summary>登録する値（exe のパスと、起動時の通知を出さないオプション）。</summary>
    public static string Command(string exePath) => $"\"{exePath}\" --minimized";

    /// <summary>登録されている値から exe のパスを取り出す。取り出せなければ null。</summary>
    public static string? ExePath(string? command)
    {
        var text = command?.Trim() ?? "";
        if (text.StartsWith('"'))
        {
            int end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : null;
        }

        var first = text.Split(' ', 2)[0];
        return first.Length > 0 ? first : null;
    }

    /// <summary>
    /// 設定がオンなのに、登録がないか、登録先の exe がなくなっているか。
    /// 設定ファイルを別の PC に写したときや、exe の置き場所を変えたときに起こる。
    /// 登録先の exe があれば、起動中のものと違う場所でも false（動作確認用の写しを起動したときに、登録を横取りしないため）。
    /// </summary>
    public static bool NeedsRegistration(bool enabled, string? registered, Func<string, bool> fileExists) =>
        enabled && !(ExePath(registered) is { } path && fileExists(path));
}
