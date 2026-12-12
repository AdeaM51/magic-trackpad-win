using MagicTrackpadWin.Core.Input;

namespace MagicTrackpadWin.Core.Ui;

/// <summary>
/// 画面の板に映す指の位置。触れている間は今の位置、離したあとは最後に触れていた位置を残す。
/// 何本かの指は少しずつずれて離れるので、離れた順に消さず、直前まで触れていた指をまとめて残す。
/// </summary>
public sealed class LivePad
{
    /// <summary>最後の指が離れた時点から、この時間だけ前までに離れた指を「一緒に離した」とみなす。</summary>
    private const double TogetherMs = 250;

    private readonly Dictionary<int, (Point2 Position, double At)> _recent = [];
    private TouchFrame? _last;

    /// <summary>映す点（mm。トラックパッドの左上が原点）。</summary>
    public IReadOnlyList<Point2> Points { get; private set; } = [];

    /// <summary>いま触れているか。false なら、Points は離す前の位置。</summary>
    public bool Touching { get; private set; }

    /// <summary>いま触れている指の数。</summary>
    public int Fingers => Touching ? Points.Count : 0;

    /// <summary>届いたデータを映す。描き直しが要るときだけ true。</summary>
    public bool Update(TouchFrame? frame)
    {
        if (frame is null || ReferenceEquals(frame, _last))
        {
            return false;
        }

        _last = frame;
        var down = frame.Contacts.Where(c => c.IsDown).ToList();
        if (down.Count > 0)
        {
            if (!Touching)
            {
                _recent.Clear();
            }

            foreach (var c in down)
            {
                _recent[c.Id] = (c.Position, frame.TimestampMs);
            }

            Points = down.Select(c => c.Position).ToArray();
            Touching = true;
            return true;
        }

        if (!Touching)
        {
            return false;
        }

        double lastTouch = _recent.Values.Max(r => r.At);
        Points = _recent.Values.Where(r => lastTouch - r.At <= TogetherMs).Select(r => r.Position).ToArray();
        Touching = false;
        return true;
    }
}
