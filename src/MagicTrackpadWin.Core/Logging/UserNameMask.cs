namespace MagicTrackpadWin.Core.Logging;

/// <summary>人に渡す文（診断レポート）から、Windows の利用者名を伏せる。</summary>
public static class UserNameMask
{
    /// <summary>
    /// 利用者のフォルダ（C:\Users\名前）を %USERPROFILE% に、それ以外の場所にある同じ名前のフォルダを %USERNAME% に置き換える。
    /// </summary>
    public static string Hide(string text, string userProfile, string userName)
    {
        var home = userProfile.TrimEnd('\\');
        if (home.Length > 2) // 「C:」だけのときは、すべてのパスが変わってしまうので置き換えない
        {
            text = text.Replace(home + @"\", @"%USERPROFILE%\", StringComparison.OrdinalIgnoreCase);
        }

        return userName.Length == 0
            ? text
            : text.Replace($@"\{userName}\", @"\%USERNAME%\", StringComparison.OrdinalIgnoreCase);
    }
}
