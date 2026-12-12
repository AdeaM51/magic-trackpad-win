using System.Text;
using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.Core.Actions;

/// <summary>動作とキーの、画面での書き方。設定ファイルの書き方（"Alt+Right" など）は変えない。</summary>
public static class ActionText
{
    private static readonly Dictionary<int, string> KeyNames = new()
    {
        [0x25] = "←",
        [0x26] = "↑",
        [0x27] = "→",
        [0x28] = "↓",
        [0x6A] = "テンキー*",
        [0x6B] = "テンキー+",
        [0x6D] = "テンキー-",
        [0x6E] = "テンキー.",
        [0x6F] = "テンキー/",
        [0xBA] = ";",
        [0xBB] = "+",
        [0xBC] = ",",
        [0xBD] = "-",
        [0xBE] = ".",
        [0xBF] = "/",
        [0xDB] = "[",
        [0xDD] = "]",
    };

    // 入力された文字のうち、設定ファイルの書き方に直すもの（上の表示の逆）。「テンキー+」は区切りの + と紛れるので先に直す。
    private static readonly (string Shown, string Config)[] TypedNames =
    [
        ("テンキー+", "NumpadAdd"), ("テンキー-", "NumpadSubtract"), ("テンキー*", "NumpadMultiply"), ("テンキー/", "NumpadDivide"),
        ("テンキー.", "NumpadDecimal"), ("テンキー", "Numpad"), ("←", "Left"), ("↑", "Up"), ("→", "Right"), ("↓", "Down"),
    ];

    // よく使うキーの意味。画面で「タスクビュー Win+Tab」のように添える。
    private static readonly (string Keys, string Meaning)[] Meanings =
    [
        ("Win+Tab", "タスクビュー"), ("Win+D", "デスクトップを表示"), ("Win+W", "ウィジェット"), ("Win+E", "エクスプローラー"),
        ("Alt+Left", "戻る"), ("Alt+Right", "進む"), ("BrowserBack", "戻る"), ("BrowserForward", "進む"),
        ("Ctrl+Win+Left", "前のデスクトップ"), ("Ctrl+Win+Right", "次のデスクトップ"),
        ("Ctrl+W", "タブを閉じる"), ("Ctrl+T", "新しいタブ"), ("Ctrl+Shift+T", "閉じたタブを開く"),
    ];

    /// <summary>キーの表示（"Alt+Right" → "Alt+→"）。読めない書き方はそのまま返す。</summary>
    public static string Keys(string? keys)
    {
        if (!KeyChord.TryParse(keys, out var c, out _))
        {
            return (keys ?? string.Empty).Trim();
        }

        var parts = new List<string>();
        if (c.Ctrl) parts.Add("Ctrl");
        if (c.Shift) parts.Add("Shift");
        if (c.Alt) parts.Add("Alt");
        if (c.Win) parts.Add("Win");
        parts.Add(KeyNames.TryGetValue(c.VirtualKey, out var name) ? name :
            c.VirtualKey is >= 0x60 and <= 0x69 ? $"テンキー{c.VirtualKey - 0x60}" : KeyChord.KeyName(c.VirtualKey));
        return string.Join("+", parts);
    }

    /// <summary>
    /// 画面で入力した文字を、設定ファイルの書き方に直す（"Alt+→" → "Alt+Right"）。全角の文字も受け付ける。
    /// 読めなければ false と、その理由。
    /// </summary>
    public static bool TryParseKeys(string? typed, out string keys, out string error)
    {
        keys = (typed ?? string.Empty).Normalize(NormalizationForm.FormKC).Trim();
        foreach (var (shown, config) in TypedNames)
        {
            keys = keys.Replace(shown, config, StringComparison.Ordinal);
        }

        return KeyChord.TryParse(keys, out _, out error);
    }

    /// <summary>よく使うキーの意味（"Win+Tab" → "タスクビュー"）。分からなければ null。</summary>
    public static string? Meaning(string? keys)
    {
        if (!KeyChord.TryParse(keys, out var c, out _))
        {
            return null;
        }

        foreach (var (k, meaning) in Meanings)
        {
            if (KeyChord.Parse(k) == c)
            {
                return meaning;
            }
        }

        return null;
    }

    /// <summary>動作の短い名前。</summary>
    public static string Name(ActionType type) => JapaneseEnumConverter.GetShortLabel(type);

    /// <summary>割り当ての名前。キー入力で意味が分かるものは、その意味を出す（「タスクビュー」など）。</summary>
    public static string Name(ActionBinding binding) =>
        binding.Type == ActionType.KeyChord ? Meaning(binding.Keys) ?? Name(ActionType.KeyChord) : Name(binding.Type);

    /// <summary>払ったときの動きの書き方（「左へ払うと進む」）。</summary>
    public static string OnFlick(SwipeDirection direction, ActionBinding binding) =>
        $"{JapaneseEnumConverter.GetLabel(direction)}へ払う" + (binding.Type == ActionType.None ? ": 動作なし" : $"と{Name(binding)}");

    /// <summary>1行で書くとき（「タスクビュー（Win+Tab）」「Ctrl+Shift+T」「中クリック」）。</summary>
    public static string Describe(ActionBinding binding)
    {
        if (binding.Type != ActionType.KeyChord)
        {
            return Name(binding.Type);
        }

        string keys = Keys(binding.Keys);
        return Meaning(binding.Keys) is { } m ? $"{m}（{keys}）" : keys.Length == 0 ? "キー入力（未設定）" : keys;
    }
}
