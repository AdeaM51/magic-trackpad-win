namespace MagicTrackpadWin.Core.Ui;

/// <summary>
/// 文を幅に合わせて行に分ける。日本語は文字の間で、英数字は語の間で折り返す。
/// 「。」「）」「ー」などは行の頭に、「（」「「」などは行の終わりに来ないようにする。
/// </summary>
public static class LineBreaker
{
    private const string NotAtStart = "、。，．・：；？！ー〜）」』】〉》〕］｝ぁぃぅぇぉっゃゅょァィゥェォッャュョ々%.,:;!?)]}→";
    private const string NotAtEnd = "（「『【〈《〔［｛([{";

    /// <param name="width">1行の幅。1文字も入らない幅でも、1文字ずつは進める。</param>
    /// <param name="measure">文字列の幅を返す関数。長いほど大きい値を返すこと。</param>
    public static IReadOnlyList<string> Break(string text, double width, Func<string, double> measure)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            int start = 0;
            do
            {
                int end = Fit(paragraph, start, width, measure);
                lines.Add(paragraph[start..end].TrimEnd());
                start = end;
                while (start < paragraph.Length && char.IsWhiteSpace(paragraph[start]))
                {
                    start++;
                }
            }
            while (start < paragraph.Length);
        }

        return lines;
    }

    /// <summary>start から始まる行の終わり（この位置の手前まで）。</summary>
    private static int Fit(string text, int start, double width, Func<string, double> measure)
    {
        bool Fits(int end) => measure(text[start..end].TrimEnd()) <= width;
        if (start + 1 >= text.Length || Fits(text.Length))
        {
            return text.Length; // 残りが入る。または、残り1文字（入らなくても、これ以上は分けられない）。
        }

        // 入る文字数を二分探索で決めてから、折り返してよい所まで戻る。
        int low = start + 1, high = text.Length;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (Fits(middle))
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        for (int cut = low; cut > start; cut--)
        {
            if (CanBreak(text, cut))
            {
                return cut;
            }
        }

        return low; // 幅より長い1語は、途中で切る。
    }

    /// <summary>position の手前で折り返してよいか。</summary>
    private static bool CanBreak(string text, int position)
    {
        char before = text[position - 1], after = text[position];
        if (char.IsWhiteSpace(after) || NotAtStart.Contains(after) || NotAtEnd.Contains(before) || char.IsLowSurrogate(after))
        {
            return false;
        }

        return char.IsWhiteSpace(before) || !(IsWord(before) && IsWord(after));
    }

    private static bool IsWord(char c) => c is > ' ' and < (char)0x250;
}
