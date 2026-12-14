using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Input;

namespace MagicTrackpadWin.Core.Gestures;

/// <summary>ジェスチャ認識の結果。ActionRouter が受け取り、実際の入力（マウス・キー・ズーム）に変換する。</summary>
public abstract record GestureEvent;

/// <summary>ポインタ移動（画面ピクセル、小数あり）。</summary>
public sealed record PointerMoved(double Dx, double Dy) : GestureEvent;

/// <summary>スクロールが、どの操作から出たか。</summary>
public enum ScrollSource
{
    TwoFingers,

    /// <summary>右端を1本指でなぞる縦スクロール。</summary>
    RightEdge,

    /// <summary>下端を1本指でなぞる横スクロール。</summary>
    BottomEdge,
}

/// <summary>スクロール（ホイール単位。120 = 1ノッチ。Y は正で上方向、X は正で右方向）。</summary>
public sealed record Scrolled(double WheelX, double WheelY, bool IsInertia, ScrollSource Source = ScrollSource.TwoFingers) : GestureEvent;

public sealed record ScrollEnded(bool InertiaStarted) : GestureEvent;

/// <summary>Windows が動かすポインタを止める・放す（端をなぞっている間に、ポインタまで動かないように）。</summary>
/// <param name="Linger">放すとき、離した直後に遅れて届く移動も捨てるために、少しだけ余分に止めるか。</param>
public sealed record PointerHoldChanged(bool Hold, bool Linger = false) : GestureEvent;

/// <summary>マウスボタンを押す・離す出来事が、どの操作から出たか（履歴の文言に使う）。</summary>
public enum ButtonSource
{
    /// <summary>トラックパッドの押し込み。</summary>
    Press,

    /// <summary>タップしてドラッグ。</summary>
    TapDrag,

    /// <summary>3本指ドラッグ。</summary>
    ThreeFingerDrag,
}

public sealed record ButtonChanged(MouseButtonKind Button, bool IsDown, ButtonSource Source = ButtonSource.Press) : GestureEvent;

public sealed record Tapped(int Fingers) : GestureEvent;

public sealed record DoubleTapped(int Fingers) : GestureEvent;

public sealed record Swiped(int Fingers, SwipeDirection Direction) : GestureEvent;

public sealed record PinchStarted(int Fingers, Point2 CentroidMm) : GestureEvent;

/// <summary>ピンチの変化量。LogScaleDelta は ln(今回の広がり / 前回の広がり)。正ならピンチアウト（拡大）。</summary>
public sealed record PinchUpdated(int Fingers, double LogScaleDelta, double TotalLogScale) : GestureEvent;

public sealed record PinchEnded(int Fingers) : GestureEvent;

public interface IGestureSink
{
    void OnGesture(GestureEvent gesture);
}

/// <summary>テストや診断用：受け取ったイベントを貯める。</summary>
public sealed class RecordingGestureSink : IGestureSink
{
    public List<GestureEvent> Events { get; } = new();

    public void OnGesture(GestureEvent gesture) => Events.Add(gesture);

    public IEnumerable<T> Of<T>()
        where T : GestureEvent => Events.OfType<T>();
}
