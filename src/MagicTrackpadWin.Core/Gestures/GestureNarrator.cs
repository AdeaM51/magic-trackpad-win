using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.Core.Gestures;

/// <summary>認識したジェスチャの書き方。</summary>
/// <param name="Name">短い名前（窓の左上の「最後のジェスチャ」）。</param>
/// <param name="History">履歴に残す1行。続いている途中で、まだ残さないときは null。</param>
public sealed record GestureNote(string Name, string? History);

/// <summary>履歴の1行（時刻つき）。</summary>
public sealed record GestureHistoryEntry(DateTime Time, string Text)
{
    public override string ToString() => $"{Time:HH:mm:ss} {Text}";
}

/// <summary>
/// ジェスチャの出来事を、利用者向けの言葉にする。1つの操作は1行にまとめる（押す・離す、始まり・終わりを別々に残さない）。
/// ジェスチャ処理のスレッドからだけ呼ぶ。
/// </summary>
public sealed class GestureNarrator
{
    private double _pinchTotal;
    private string? _scrolling; // 続いているスクロールの名前

    /// <summary>名前を出すほどの出来事でなければ null。</summary>
    public GestureNote? Describe(GestureEvent e)
    {
        switch (e)
        {
            case Tapped t:
                return Once($"{t.Fingers}本指タップ");
            case DoubleTapped d:
                return Once($"{d.Fingers}本指ダブルタップ");
            case ButtonChanged { IsDown: true } b:
                string name = b.Source switch
                {
                    ButtonSource.ThreeFingerDrag => "3本指ドラッグ",
                    ButtonSource.TapDrag => "タップしてドラッグ",
                    _ => "押し込みクリック",
                };
                return new GestureNote(name, b.Button == MouseButtonKind.Left ? name : $"{name}（{JapaneseEnumConverter.GetLabel(b.Button)}）");
            case Swiped s:
                string swipe = s.Fingers == 2 ? "2本指で払う" : $"{s.Fingers}本指スワイプ";
                return new GestureNote(swipe, $"{swipe}（{JapaneseEnumConverter.GetLabel(s.Direction)}）");
            case PinchStarted p:
                _pinchTotal = 0;
                return new GestureNote($"{p.Fingers}本指ピンチ", null);
            case PinchUpdated p:
                _pinchTotal = p.TotalLogScale;
                return null;
            case PinchEnded p:
                return new GestureNote($"{p.Fingers}本指ピンチ", $"{p.Fingers}本指ピンチ（{Math.Exp(_pinchTotal):0.00}倍）");
            case Scrolled { IsInertia: false } s when _scrolling is null:
                _scrolling = s.Source switch
                {
                    ScrollSource.RightEdge => JapaneseEnumConverter.GetLabel(GestureKind.RightEdgeScroll),
                    ScrollSource.BottomEdge => JapaneseEnumConverter.GetLabel(GestureKind.BottomEdgeScroll),
                    _ => "2本指スクロール",
                };
                return new GestureNote(_scrolling, null);
            case ScrollEnded when _scrolling is { } ended:
                _scrolling = null;
                return Once(ended);
            default:
                return null;
        }
    }

    private static GestureNote Once(string text) => new(text, text);
}

/// <summary>窓の左上に出す「いま・最後のジェスチャ」。触れている間は本数、認識したらその名前、離したあとは最後の名前を残す。</summary>
public sealed class LiveGestureText
{
    private int _fingers;
    private long _versionAtTouch;

    /// <param name="fingersDown">いま触れている指の数。</param>
    /// <param name="lastGesture">最後に認識したジェスチャの名前。</param>
    /// <param name="gestureVersion">ジェスチャを認識するたびに増える番号。</param>
    public string Update(int fingersDown, string? lastGesture, long gestureVersion)
    {
        if (fingersDown == 0)
        {
            _fingers = 0;
            return lastGesture ?? string.Empty;
        }

        if (_fingers == 0)
        {
            _versionAtTouch = gestureVersion;
        }

        _fingers = Math.Max(_fingers, fingersDown);
        return gestureVersion != _versionAtTouch && lastGesture is not null ? lastGesture : $"{_fingers}本指";
    }
}
