using System.Diagnostics.CodeAnalysis;

namespace MagicTrackpadWin.Core.Actions;

/// <summary>"Ctrl+Shift+T" のようなキーの組み合わせ。VirtualKey は Windows の仮想キーコード。</summary>
public sealed record KeyChord(bool Ctrl, bool Shift, bool Alt, bool Win, int VirtualKey)
{
    public const int VkShift = 0x10;
    public const int VkControl = 0x11;
    public const int VkMenu = 0x12;
    public const int VkLWin = 0x5B;

    private static readonly Dictionary<string, int> Keys = BuildKeyTable();

    // 拡張キー（KEYEVENTF_EXTENDEDKEY が必要なキー）。
    private static readonly HashSet<int> ExtendedKeys =
    [
        0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2C, 0x2D, 0x2E, 0x5B, 0x5C, 0x5D, 0x6F, 0x90,
        0xA6, 0xA7, 0xA8, 0xA9, 0xAA, 0xAB, 0xAC, 0xAD, 0xAE, 0xAF, 0xB0, 0xB1, 0xB2, 0xB3,
    ];

    public static bool IsExtendedKey(int vk) => ExtendedKeys.Contains(vk);

    public static KeyChord Parse(string text) =>
        TryParse(text, out var chord, out var error) ? chord : throw new FormatException(error);

    public static bool TryParse(string? text, [NotNullWhen(true)] out KeyChord? chord, out string error)
    {
        chord = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "キーが空です。";
            return false;
        }

        var t = text.Trim();
        var tokens = new List<string>();
        if (t.EndsWith("++", StringComparison.Ordinal))
        {
            tokens.AddRange(t[..^2].Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            tokens.Add("+");
        }
        else if (t == "+")
        {
            tokens.Add("+");
        }
        else
        {
            tokens.AddRange(t.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        }

        bool ctrl = false, shift = false, alt = false, win = false;
        int? key = null;
        foreach (var raw in tokens)
        {
            var token = raw.ToLowerInvariant();
            switch (token)
            {
                case "ctrl" or "control" or "ctl":
                    ctrl = true;
                    continue;
                case "shift":
                    shift = true;
                    continue;
                case "alt" or "menu":
                    alt = true;
                    continue;
                case "win" or "windows" or "meta" or "super":
                    win = true;
                    continue;
            }

            if (key is not null)
            {
                error = $"修飾キー以外のキーが2つ以上あります（{raw}）。";
                return false;
            }

            if (!Keys.TryGetValue(token, out var vk))
            {
                error = $"「{raw}」は認識できないキー名です。";
                return false;
            }

            key = vk;
        }

        if (key is null)
        {
            error = "修飾キー以外のキーがありません。";
            return false;
        }

        chord = new KeyChord(ctrl, shift, alt, win, key.Value);
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Shift) parts.Add("Shift");
        if (Alt) parts.Add("Alt");
        if (Win) parts.Add("Win");
        parts.Add(KeyName(VirtualKey));
        return string.Join("+", parts);
    }

    public static string KeyName(int vk)
    {
        foreach (var (name, code) in Keys)
        {
            if (code == vk && name.Length > 1 && char.IsLetter(name[0]))
            {
                return char.ToUpperInvariant(name[0]) + name[1..];
            }
        }

        foreach (var (name, code) in Keys)
        {
            if (code == vk)
            {
                return name.ToUpperInvariant();
            }
        }

        return $"0x{vk:X2}";
    }

    private static Dictionary<string, int> BuildKeyTable()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (char c = 'a'; c <= 'z'; c++)
        {
            d[c.ToString()] = char.ToUpperInvariant(c);
        }

        for (int i = 0; i <= 9; i++)
        {
            d[i.ToString(System.Globalization.CultureInfo.InvariantCulture)] = 0x30 + i;
            d[$"numpad{i}"] = 0x60 + i;
        }

        for (int i = 1; i <= 24; i++)
        {
            d[$"f{i}"] = 0x70 + i - 1;
        }

        void Add(int vk, params string[] names)
        {
            foreach (var n in names)
            {
                d[n] = vk;
            }
        }

        Add(0x08, "backspace", "back");
        Add(0x09, "tab");
        Add(0x0D, "enter", "return");
        Add(0x1B, "esc", "escape");
        Add(0x20, "space");
        Add(0x21, "pageup", "pgup", "prior");
        Add(0x22, "pagedown", "pgdn", "next");
        Add(0x23, "end");
        Add(0x24, "home");
        Add(0x25, "left");
        Add(0x26, "up");
        Add(0x27, "right");
        Add(0x28, "down");
        Add(0x2C, "printscreen", "prtsc", "snapshot");
        Add(0x2D, "insert", "ins");
        Add(0x2E, "delete", "del");
        Add(0x5D, "apps", "contextmenu");
        Add(0x6A, "numpadmultiply", "multiply");
        Add(0x6B, "numpadadd", "add");
        Add(0x6D, "numpadsubtract", "subtract");
        Add(0x6E, "numpaddecimal", "decimal");
        Add(0x6F, "numpaddivide", "divide");
        Add(0xBB, "oemplus", "plus", "=", "equals", "+");
        Add(0xBC, "oemcomma", "comma", ",");
        Add(0xBD, "oemminus", "minus", "-");
        Add(0xBE, "oemperiod", "period", ".");
        Add(0xBA, "oem1", ";");
        Add(0xBF, "oem2", "/");
        Add(0xDB, "oem4", "[");
        Add(0xDD, "oem6", "]");
        Add(0xA6, "browserback");
        Add(0xA7, "browserforward");
        Add(0xA8, "browserrefresh");
        Add(0xAD, "volumemute");
        Add(0xAE, "volumedown");
        Add(0xAF, "volumeup");
        Add(0xB0, "medianext");
        Add(0xB1, "mediaprev", "mediaprevious");
        Add(0xB3, "mediaplaypause", "playpause");
        return d;
    }

    // よく使う組み合わせ。
    public static readonly KeyChord AppZoomIn = new(true, false, false, false, 0x6B);
    public static readonly KeyChord AppZoomOut = new(true, false, false, false, 0x6D);
    public static readonly KeyChord AppZoomReset = new(true, false, false, false, 0x30);
    public static readonly KeyChord MagnifierIn = new(false, false, false, true, 0xBB);
    public static readonly KeyChord MagnifierOut = new(false, false, false, true, 0xBD);
    public static readonly KeyChord MagnifierClose = new(false, false, false, true, 0x1B);
}
