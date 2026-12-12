using System.Globalization;
using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.Core.Actions;

/// <summary>"F1 02 01" / "0xF1,0x02,0x01" / "F10201" のような16進表記をバイト列にする。</summary>
public static class HexBytes
{
    public static bool TryParse(string? text, out byte[] bytes, out string error)
    {
        bytes = Array.Empty<byte>();
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var cleaned = text.Replace("0x", " ", StringComparison.OrdinalIgnoreCase)
            .Replace(",", " ", StringComparison.Ordinal)
            .Replace("-", " ", StringComparison.Ordinal);
        var tokens = cleaned.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var result = new List<byte>();
        foreach (var token in tokens)
        {
            if (token.Length % 2 != 0)
            {
                error = $"「{token}」の桁数が奇数です（1バイト = 16進2桁）。";
                return false;
            }

            for (int i = 0; i < token.Length; i += 2)
            {
                if (!byte.TryParse(token.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
                {
                    error = $"「{token}」は16進数として読めません。";
                    return false;
                }

                result.Add(b);
            }
        }

        if (result.Count is > 0 and < 2)
        {
            error = "レポートは2バイト以上（先頭がレポートID）必要です。";
            return false;
        }

        bytes = result.ToArray();
        return true;
    }
}

/// <summary>
/// クリックの感触の設定から、トラックパッドへ送るフィーチャーレポートの一覧を作る。
/// バイト列が設定されていない項目は送らない（推測の値を送らないため）。
/// </summary>
public static class HapticReports
{
    public static IReadOnlyList<byte[]> Build(ClickFeelSettings settings)
    {
        var list = new List<byte[]>();
        var strengthHex = settings.Strength switch
        {
            ClickStrength.Light => settings.LightReportHex,
            ClickStrength.Medium => settings.MediumReportHex,
            _ => settings.FirmReportHex,
        };
        Add(list, strengthHex);
        Add(list, settings.SilentClicking ? settings.SilentOnReportHex : settings.SilentOffReportHex);
        return list;
    }

    private static void Add(List<byte[]> list, string hex)
    {
        if (HexBytes.TryParse(hex, out var bytes, out _) && bytes.Length > 0)
        {
            list.Add(bytes);
        }
    }
}
