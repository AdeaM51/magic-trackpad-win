using MagicTrackpadWin.Core.Input;

namespace MagicTrackpadWin.Core.Ui;

/// <summary>
/// 触れている指の大きさを文にする。手のひらとみなす大きさを、実際に触れて決めるときに見る。
/// 離すときは値が小さくなっていくので、離したあとは、触れていた間のいちばん大きな値を残す。
/// </summary>
public sealed class TouchSizes
{
    private TouchFrame? _last;
    private double _largest;

    /// <summary>触れている間は、指ごとの大きさ（左の指から順）。離したあとは、いちばん大きかった値。</summary>
    public string Text { get; private set; } = "触れていません";

    /// <summary>届いたデータを映す。文が変わったときだけ true。</summary>
    public bool Update(TouchFrame? frame)
    {
        if (frame is null || ReferenceEquals(frame, _last))
        {
            return false;
        }

        _last = frame;
        string before = Text;
        var sizes = frame.Contacts.Where(c => c.IsDown).OrderBy(c => c.X).Select(c => c.TouchMajor).ToList();
        if (sizes.Count > 0)
        {
            _largest = Math.Max(_largest, sizes.Max());
            Text = string.Join("・", sizes.Select(size => $"{size:0}"));
        }
        else if (_largest > 0)
        {
            Text = $"最大 {_largest:0}";
            _largest = 0;
        }

        return Text != before;
    }
}
