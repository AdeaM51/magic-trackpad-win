using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Input;

namespace MagicTrackpadWin.Core.Gestures;

/// <summary>
/// タッチフレームからジェスチャを認識する状態機械（スレッドセーフではない。1つのスレッドから呼ぶこと）。
/// <para>
/// 状態: Idle（指なし）/ Pointer（1本指移動）/ EdgeWait（端に触れて向きを待つ）/ EdgeScroll（端スクロール）/
/// Undecided（2本以上・判定待ち）/ Scroll / FastSwipeWatch（払う動きの見張り）/ Pinch / Swipe（発火済み）/
/// Suppressed（多指ジェスチャ後に指が減った・誤動作防止のため全指が離れるまで無視）。
/// </para>
/// 判定の考え方は docs/ARCHITECTURE.md の「ジェスチャ判定」を参照。
/// </summary>
public sealed class GestureEngine
{
    /// <summary>1mm あたりのポインタ移動量（px）。速度 1.0 のとき。</summary>
    public const double BasePixelsPerMm = 8.0;

    /// <summary>1mm あたりのホイール量。速度 1.0 のとき（120 = 1ノッチ）。</summary>
    public const double BaseWheelUnitsPerMm = 20.0;

    /// <summary>端を 1mm なぞったときのホイール量。速度 1.0 のとき。1本の指で短い距離をなぞるので、2本指より大きくしてある。</summary>
    public const double EdgeWheelUnitsPerMm = 40.0;

    /// <summary>端に沿う向きの動きが、もう一方の向きのこの倍を超えたら、端スクロールにする。</summary>
    private const double EdgeDirectionRatio = 1.2;

    /// <summary>端から離れる向きの動きが、端に沿う向きのこの倍以上（約60度以上）なら、ポインタ移動にする。</summary>
    private const double EdgeLeavingRatio = 1.7;

    /// <summary>
    /// 指を下ろすときに、接触の中心がずれる距離。端に沿った動きが、はじめだけ、ななめや端から離れる動きに見えることがある（実機の記録で最大 3mm ほど）。
    /// 離れる動きとは、この距離を超えてから決める。ななめで決めにくいときは、しきい値からさらにこの距離を待つ。
    /// </summary>
    private const double EdgeLandingShiftMm = 3.0;

    /// <summary>端に触れてからこの時間は、動いていなくてもポインタを止める（Windows がポインタを動かし始める前に止めておく）。</summary>
    private const double EdgeWaitHoldMs = 500;

    /// <summary>その時間を過ぎたら、指がこの距離を動くまでは止めない（端に置いたままの指で、ほかのマウスまで止めないため）。</summary>
    private const double EdgeWaitMoveMm = 0.3;

    /// <summary>オートスクロールの、1秒あたりのホイール量。速度 1.0 のとき。触れた場所からの距離（遊びを引いた mm）の2乗に掛ける。</summary>
    public const double AutoScrollGain = 7.2;

    /// <summary>オートスクロールの速さの上限（1秒あたりのホイール量）。</summary>
    public const double AutoScrollMaxPerSec = 9600;

    /// <summary>触れた場所からこの距離までは、オートスクロールを進めない遊び。止めた指の揺れと、指を下ろすときのずれで動かないように。</summary>
    private const double AutoScrollSlackMm = 2.0;

    /// <summary>オートスクロールを1回に進める時間の上限。処理が遅れたあとに、まとめて進まないように。</summary>
    private const double AutoScrollMaxStepMs = 50;

    /// <summary>指の位置がこの時間届かなければ、オートスクロールを止める。離した知らせが失われたときに、進み続けないように。</summary>
    private const double AutoScrollStaleMs = 100;

    private readonly IGestureSink _sink;
    private readonly DeviceGeometry _geometry;
    private readonly Dictionary<int, Track> _tracks = new();
    private readonly VelocityTracker _velocity = new(100);
    private readonly InertiaScroller _inertia = new();

    /// <summary>前のフレームで触れていた指（誤タッチ防止で除く前）。中央から端へ動いてきた指を、端で触れ始めた指と取り違えないために使う。</summary>
    private readonly HashSet<int> _previousIds = new();

    private AppSettings _settings;
    private Mode _mode = Mode.Idle;
    private int _fingerCount;
    private double _lastFrameMs = double.NaN;

    private int _gestureFingers;
    private Point2 _baseCentroid;
    private Point2 _prevCentroid;
    private double _baseSpread;
    private double _smoothedSpread;
    private double _prevSmoothedSpread;
    private ScrollAxis _axis;
    private ScrollSource _scrollSource;

    private int _edgeId;
    private double _edgeStartMs;
    private bool _autoScroll; // いまの端スクロールが、オートスクロールか（始まってから終わるまで変えない）
    private double _autoScrollMs; // オートスクロールを、いつの分まで進めたか
    private bool _holdingPointer;

    private TapCandidate _tap;
    private PendingTap? _pending;
    private bool _tapDrag;
    private double _lastTapMs = double.NegativeInfinity;

    private bool _buttonDown;
    private MouseButtonKind _pressedButton;

    private double _baselineMs;
    private double _currentFrameMs;
    private MouseButtonKind _dragButton;
    private bool _dragHeld;

    public GestureEngine(IGestureSink sink, AppSettings settings, DeviceGeometry? geometry = null)
    {
        _sink = sink;
        _settings = settings;
        _geometry = geometry ?? DeviceGeometry.MagicTrackpad2;
    }

    private enum Mode
    {
        Idle,
        Pointer,

        /// <summary>端に1本指で触れ、端に沿って動くかを待っている。</summary>
        EdgeWait,

        /// <summary>端スクロール中。端から外れても、指を離すまで続ける。</summary>
        EdgeScroll,
        Undecided,
        Scroll,

        /// <summary>スクロールは Windows が処理中。本アプリは何も出さず、2本指で払ったかだけを見る。</summary>
        FastSwipeWatch,
        Pinch,
        Swipe,
        ThreeFingerDrag,
        Suppressed,
    }

    private enum ScrollAxis
    {
        Free,
        Vertical,
        Horizontal,
    }

    /// <summary>診断表示用の現在の状態名。</summary>
    public string StateName => _mode switch
    {
        Mode.Idle => _inertia.IsActive ? "慣性スクロール中" : "待機",
        Mode.Pointer => _buttonDown || _tapDrag || _dragHeld ? "ドラッグ" : "ポインタ移動",
        Mode.EdgeWait => "端に触れて判定中",
        Mode.EdgeScroll => "端スクロール",
        Mode.ThreeFingerDrag => "3本指ドラッグ",
        Mode.Undecided => $"{_gestureFingers}本指・判定中",
        Mode.Scroll => "スクロール",
        Mode.FastSwipeWatch => "2本指の移動（スクロールは Windows）",
        Mode.Pinch => $"{_gestureFingers}本指ピンチ",
        Mode.Swipe => $"{_gestureFingers}本指スワイプ",
        Mode.Suppressed => "指が離れるのを待機",
        _ => "?",
    };

    public int FingerCount => _fingerCount;

    /// <summary>タイマー処理（慣性・タップ保留・無通信検出）が必要か。</summary>
    public bool NeedsTick => _inertia.IsActive || _pending is not null || _fingerCount > 0 || _buttonDown;

    public void UpdateSettings(AppSettings settings) => _settings = settings;

    /// <summary>デバイスから届いたフレームを処理する。</summary>
    public void Process(TouchFrame frame)
    {
        double now = frame.TimestampMs;
        _currentFrameMs = now;
        var active = Filter(frame.Contacts);
        int n = active.Count;

        if (n > 0 && _mode is Mode.EdgeWait or Mode.EdgeScroll && !active.Exists(c => c.Id == _edgeId))
        {
            // 指が1本のまま、端の指が別の指に入れ替わった。一度すべて離したものとして扱う。
            OnFingerCountChanged(_fingerCount, 0, [], now);
            _fingerCount = 0;
        }

        if (_inertia.IsActive && n > 0)
        {
            // 慣性スクロール中に触れたら止める（Mac と同じ）。
            _inertia.Stop();
            _sink.OnGesture(new ScrollEnded(false));
        }

        SyncTracks(active, now);

        if (_fingerCount == 0 && n > 0)
        {
            OnSequenceStart(n, now);
        }

        if (n != _fingerCount)
        {
            OnFingerCountChanged(_fingerCount, n, active, now);
        }

        HandleButton(frame.ButtonPressed, active);
        UpdateTapMovement(active);

        switch (_mode)
        {
            case Mode.Pointer:
                UpdatePointer(active, now);
                break;
            case Mode.EdgeWait:
                DecideEdge(active[0], now);
                break;
            case Mode.EdgeScroll:
                UpdateEdgeScroll(active[0].Position, now);
                break;
            case Mode.Undecided:
                Decide(active, now);
                break;
            case Mode.Scroll:
                UpdateScroll(Centroid(active), now);
                break;
            case Mode.FastSwipeWatch:
                _prevCentroid = Centroid(active);
                break;
            case Mode.Pinch:
                UpdatePinch(active);
                break;
            case Mode.ThreeFingerDrag:
                UpdateThreeFingerDrag(active, now);
                break;
        }

        foreach (var c in active)
        {
            if (_tracks.TryGetValue(c.Id, out var track))
            {
                track.Last = c.Position;
            }
        }

        _fingerCount = n;
        _lastFrameMs = now;
        _previousIds.Clear();
        foreach (var c in frame.Contacts)
        {
            if (c.IsDown)
            {
                _previousIds.Add(c.Id);
            }
        }

        UpdatePointerHold(now);
    }

    /// <summary>定期処理。慣性スクロール、タップの保留解除、無通信時の強制リリースを行う。</summary>
    public void Tick(double nowMs)
    {
        if ((_fingerCount > 0 || _buttonDown) && !double.IsNaN(_lastFrameMs) &&
            nowMs - _lastFrameMs > _settings.Connection.StaleFrameTimeoutMs)
        {
            // 指を離した通知が届かなかった場合の安全策（ボタンの押しっぱなしを防ぐ）。
            Process(TouchFrame.Empty(nowMs));
        }

        if (_mode == Mode.EdgeScroll && _autoScroll && nowMs - _lastFrameMs <= AutoScrollStaleMs)
        {
            StepAutoScroll(nowMs);
        }

        if (_inertia.IsActive)
        {
            var delta = _inertia.Step(nowMs, _settings.Scroll.InertiaFriction, Math.Max(2.0, _settings.Scroll.InertiaMinVelocity * 0.15));
            if (delta.Length > 0)
            {
                var (wx, wy) = ToWheel(delta);
                _sink.OnGesture(new Scrolled(wx, wy, true, _scrollSource));
            }

            if (!_inertia.IsActive)
            {
                _sink.OnGesture(new ScrollEnded(false));
            }
        }

        if (_pending is { } p && _fingerCount == 0 && nowMs > p.Deadline)
        {
            FlushPending();
        }

        UpdatePointerHold(nowMs);
    }

    /// <summary>切断時などに呼ぶ。進行中のジェスチャを終了し、押されたボタンを離す。</summary>
    public void Reset()
    {
        if (_mode == Mode.Pinch)
        {
            _sink.OnGesture(new PinchEnded(_gestureFingers));
        }

        if (_mode == Mode.EdgeScroll)
        {
            _sink.OnGesture(new ScrollEnded(false));
        }

        if (_inertia.IsActive)
        {
            _inertia.Stop();
            _sink.OnGesture(new ScrollEnded(false));
        }

        if (_buttonDown && _pressedButton != MouseButtonKind.None)
        {
            _sink.OnGesture(new ButtonChanged(_pressedButton, false));
        }

        if (_tapDrag)
        {
            _sink.OnGesture(new ButtonChanged(MouseButtonKind.Left, false, ButtonSource.TapDrag));
        }

        if (_mode == Mode.ThreeFingerDrag || _dragHeld)
        {
            ReleaseDrag();
        }

        _buttonDown = false;
        _tapDrag = false;
        _pending = null;
        _tap = default;
        _tracks.Clear();
        _previousIds.Clear();
        _mode = Mode.Idle;
        _fingerCount = 0;
        _lastFrameMs = double.NaN;
        if (_holdingPointer)
        {
            _holdingPointer = false;
            _sink.OnGesture(new PointerHoldChanged(false));
        }
    }

    private List<TouchContact> Filter(IReadOnlyList<TouchContact> contacts)
    {
        var palm = _settings.PalmRejection;
        var result = new List<TouchContact>(contacts.Count);
        TouchContact atEdge = default;
        int ignored = 0;
        foreach (var c in contacts)
        {
            if (!c.IsDown)
            {
                continue;
            }

            if (palm.MaxTouchMajor > 0 && c.TouchMajor >= palm.MaxTouchMajor)
            {
                continue;
            }

            if (InIgnoredEdge(c))
            {
                atEdge = c;
                ignored++;
                continue;
            }

            result.Add(c);
        }

        // 「端を無視」の範囲でも、ほかに指がなければ端スクロールを優先する。ほかの指が触れたら、端の指はまた無視する。
        bool scrolling = _mode is Mode.EdgeWait or Mode.EdgeScroll && atEdge.Id == _edgeId;
        if (result.Count == 0 && ignored == 1 && (scrolling || CanStartEdge(atEdge)))
        {
            result.Add(atEdge);
        }

        return result;
    }

    /// <summary>誤タッチ防止の「端を無視」の範囲にあるか。</summary>
    private bool InIgnoredEdge(TouchContact c)
    {
        var palm = _settings.PalmRejection;
        return (palm.IgnoreBottomEdgeMm > 0 && c.Y >= _geometry.HeightMm - palm.IgnoreBottomEdgeMm) ||
               (palm.IgnoreSideEdgeMm > 0 && (c.X <= palm.IgnoreSideEdgeMm || c.X >= _geometry.WidthMm - palm.IgnoreSideEdgeMm));
    }

    private void SyncTracks(List<TouchContact> active, double now)
    {
        if (_tracks.Count > 0)
        {
            var ids = new HashSet<int>(active.Select(c => c.Id));
            foreach (var id in _tracks.Keys.Where(id => !ids.Contains(id)).ToList())
            {
                _tracks.Remove(id);
            }
        }

        foreach (var c in active)
        {
            if (!_tracks.ContainsKey(c.Id))
            {
                _tracks[c.Id] = new Track { Start = c.Position, Last = c.Position, StartMs = now };
            }
        }
    }

    private void OnSequenceStart(int n, double now)
    {
        _tap = new TapCandidate { Active = true, StartMs = now, MaxFingers = n };
        if (_pending is { } p)
        {
            if (p.ForDrag && n == 1 && now <= p.Deadline)
            {
                // タップ直後にもう一度触れた → ドラッグ開始。
                _pending = null;
                _tapDrag = true;
                _sink.OnGesture(new ButtonChanged(MouseButtonKind.Left, true, ButtonSource.TapDrag));
            }
            else if (!(p.Fingers == 2 && !p.ForDrag && n == 2))
            {
                FlushPending();
            }
        }
    }

    private void OnFingerCountChanged(int old, int n, List<TouchContact> active, double now)
    {
        var previousMode = _mode;
        if (previousMode == Mode.Pinch)
        {
            _sink.OnGesture(new PinchEnded(_gestureFingers));
        }

        if (previousMode == Mode.Scroll)
        {
            bool fastSwipe = n < old && TryFastSwipe(now);
            bool inertia = !fastSwipe && n < old && TryStartInertia(now);
            _sink.OnGesture(new ScrollEnded(inertia));
        }

        if (previousMode == Mode.EdgeScroll)
        {
            // 離したときだけ慣性を付ける。2本目の指が触れたときは、そこで終わり。オートスクロールは、離したらその場で止まる。
            _sink.OnGesture(new ScrollEnded(n == 0 && !_autoScroll && TryStartInertia(now)));
        }

        if (previousMode == Mode.FastSwipeWatch && n < old && !_buttonDown)
        {
            TryFastSwipe(now);
        }

        if (previousMode == Mode.ThreeFingerDrag)
        {
            if (n == 0 || _settings.ThreeFingerDrag.DropWhenFingerLifted)
            {
                ReleaseDrag();
            }
            else
            {
                // 指を減らしても全部離すまでドラッグを続ける（残りの指で移動）。
                _dragHeld = true;
            }
        }

        if (n > _tap.MaxFingers)
        {
            _tap.MaxFingers = n;
        }

        if (n == 0)
        {
            OnAllUp(now);
            return;
        }

        if (_buttonDown || _tapDrag || _dragHeld)
        {
            // 押し込み中・タップドラッグ中・3本指ドラッグ継続中は、指の本数が変わってもポインタ移動（ドラッグ）を続ける。
            _mode = Mode.Pointer;
            return;
        }

        bool fromUndecided = previousMode is Mode.Undecided or Mode.Idle or Mode.Pointer;
        if (n == 1 && old == 0 && CanStartEdge(active[0]))
        {
            BeginEdge(active[0], now);
        }
        else if (n == 1)
        {
            _mode = old == 0 ? Mode.Pointer : (previousMode == Mode.Undecided ? Mode.Pointer : Mode.Suppressed);
        }
        else if (n < old && !fromUndecided)
        {
            _mode = Mode.Suppressed;
        }
        else
        {
            _mode = Mode.Undecided;
            SetBaseline(active, n);
        }
    }

    private void OnAllUp(double now)
    {
        var tc = _settings.TapClick;
        bool quick = _tap.Active && !_tap.Invalid && !_buttonDown &&
                     now - _tap.StartMs <= tc.TapMaxDurationMs &&
                     _tap.MaxMoveMm <= tc.TapMaxMovementMm;
        bool isTap = quick && !_tap.Ignored && tc.TapToClick && _tap.MaxFingers is >= 1 and <= 4;
        if (quick && _tap.MaxFingers == 1)
        {
            _lastTapMs = now; // タップを Windows が受け持つときも覚えておく（直後の「タップしてドラッグ」と、端スクロールを重ねないため）
        }

        if (_dragHeld)
        {
            ReleaseDrag();
        }

        if (_tapDrag)
        {
            _tapDrag = false;
            _sink.OnGesture(new ButtonChanged(MouseButtonKind.Left, false, ButtonSource.TapDrag));
            if (isTap)
            {
                // タップ → タップ（動かさない）はダブルクリックになる。
                _sink.OnGesture(new Tapped(1));
            }
        }
        else if (isTap)
        {
            HandleTap(_tap.MaxFingers, now);
        }
        else
        {
            FlushPending();
        }

        _tap = default;
        _mode = Mode.Idle;
        _tracks.Clear();
    }

    private void HandleTap(int fingers, double now)
    {
        var tc = _settings.TapClick;
        if (fingers == 1 && tc.TapToDrag)
        {
            FlushPending();
            _pending = new PendingTap(1, now, now + tc.TapDragWindowMs, ForDrag: true);
            return;
        }

        if (fingers == 2 && tc.TwoFingerDoubleTap.Type != ActionType.None)
        {
            if (_pending is { Fingers: 2, ForDrag: false } p && now - p.CreatedMs <= tc.DoubleTapWindowMs + tc.TapMaxDurationMs)
            {
                _pending = null;
                _sink.OnGesture(new DoubleTapped(2));
                return;
            }

            FlushPending();
            _pending = new PendingTap(2, now, now + tc.DoubleTapWindowMs, ForDrag: false);
            return;
        }

        FlushPending();
        _sink.OnGesture(new Tapped(fingers));
    }

    private void FlushPending()
    {
        if (_pending is { } p)
        {
            _pending = null;
            _sink.OnGesture(new Tapped(p.Fingers));
        }
    }

    private void HandleButton(bool pressed, List<TouchContact> active)
    {
        var tc = _settings.TapClick;
        if (pressed && !_buttonDown)
        {
            FlushPending();
            _tap.Invalid = true;
            int n = Math.Max(1, active.Count);
            var button = n switch
            {
                >= 3 => tc.ThreeFingerClick,
                2 => tc.TwoFingerClick,
                _ => tc.OneFingerClick,
            };
            if (n == 1 && tc.BottomRightCornerRightClick && active.Count == 1 && InBottomRightCorner(active[0]))
            {
                button = MouseButtonKind.Right;
            }

            _buttonDown = true;
            _pressedButton = button;
            if (button != MouseButtonKind.None)
            {
                _sink.OnGesture(new ButtonChanged(button, true));
            }

            // 端をなぞっている途中の押し込みは、指に力が入っただけなので、スクロールを続ける。ここでポインタを放すと、押したまま動いてドラッグになってしまう。
            if (_mode is Mode.Undecided or Mode.Suppressed or Mode.EdgeWait)
            {
                _mode = Mode.Pointer;
            }
        }
        else if (!pressed && _buttonDown)
        {
            _buttonDown = false;
            if (_pressedButton != MouseButtonKind.None)
            {
                _sink.OnGesture(new ButtonChanged(_pressedButton, false));
            }

            if (active.Count >= 2)
            {
                _mode = Mode.Undecided;
                SetBaseline(active, active.Count);
            }
            else if (active.Count == 1 && _mode != Mode.EdgeScroll)
            {
                _mode = Mode.Pointer;
            }
        }
    }

    private bool InBottomRightCorner(TouchContact c) =>
        c.X >= _geometry.WidthMm * 0.6 && c.Y >= _geometry.HeightMm * 0.7;

    private void UpdateTapMovement(List<TouchContact> active)
    {
        if (!_tap.Active)
        {
            return;
        }

        foreach (var c in active)
        {
            if (_tracks.TryGetValue(c.Id, out var t))
            {
                double moved = Point2.Distance(c.Position, t.Start);
                if (moved > _tap.MaxMoveMm)
                {
                    _tap.MaxMoveMm = moved;
                }
            }
        }
    }

    private void UpdatePointer(List<TouchContact> active, double now)
    {
        if (!_settings.Pointer.Enabled || active.Count == 0)
        {
            return;
        }

        // 1本指ならその指、押し込み中に複数本あるなら最も動いた指でポインタを動かす。
        Point2 best = Point2.Zero;
        foreach (var c in active)
        {
            if (_tracks.TryGetValue(c.Id, out var t))
            {
                var d = c.Position - t.Last;
                if (d.Length > best.Length)
                {
                    best = d;
                }
            }
        }

        if (best.Length <= 0)
        {
            return;
        }

        double dtMs = double.IsNaN(_lastFrameMs) ? 11 : Math.Clamp(now - _lastFrameMs, 1, 100);
        double speed = best.Length / (dtMs / 1000.0);
        double gain = BasePixelsPerMm * _settings.Pointer.Speed * AccelerationFactor(speed, _settings.Pointer.Acceleration);
        _sink.OnGesture(new PointerMoved(best.X * gain, best.Y * gain));
    }

    /// <summary>速さ（mm/秒）に応じた加速倍率。20mm/秒までは等倍、220mm/秒以上で最大 1 + accel 倍。</summary>
    public static double AccelerationFactor(double speedMmPerSec, double acceleration)
    {
        double t = Math.Clamp((speedMmPerSec - 20.0) / 200.0, 0.0, 1.0);
        return 1.0 + (acceleration * t);
    }

    private void SetBaseline(List<TouchContact> active, int n)
    {
        _gestureFingers = n;
        var c = Centroid(active);
        double spread = Math.Max(Spread(active, c), _settings.Pinch.MinSpreadMm);
        _baseCentroid = c;
        _prevCentroid = c;
        _baseSpread = spread;
        _smoothedSpread = spread;
        _prevSmoothedSpread = spread;
        _baselineMs = _currentFrameMs;
        _velocity.Clear();
    }

    private void Decide(List<TouchContact> active, double now)
    {
        int n = _gestureFingers;
        if (n != active.Count || n < 2)
        {
            return;
        }

        var c = Centroid(active);
        double spread = Math.Max(Spread(active, c), _settings.Pinch.MinSpreadMm);
        var move = c - _baseCentroid;
        double translation = move.Length;
        double dSpread = Math.Abs(spread - _baseSpread);
        double ratio = _settings.Pinch.DominanceRatio;

        PinchGestureSettings? pinch = n switch
        {
            2 => _settings.Pinch.TwoFinger,
            3 => _settings.Pinch.ThreeFinger,
            _ => null,
        };

        if (pinch is { Enabled: true } && pinch.Mode != ZoomMode.Disabled &&
            dSpread >= pinch.ThresholdMm && dSpread >= translation * ratio)
        {
            Lock(Mode.Pinch);
            _smoothedSpread = spread;
            _prevSmoothedSpread = spread;
            _sink.OnGesture(new PinchStarted(n, c));
            return;
        }

        bool translationDominant = dSpread < translation * ratio;
        if (n == 2)
        {
            if (translation >= _settings.Scroll.StartThresholdMm && translationDominant)
            {
                if (_settings.Scroll.Enabled)
                {
                    Lock(Mode.Scroll);
                    _scrollSource = ScrollSource.TwoFingers;
                    _axis = DetermineAxis(move);
                    _prevCentroid = _baseCentroid;
                    UpdateScroll(c, now);
                }
                else if (_settings.Swipe.Enabled && _settings.Swipe.TwoFingerFastSwipe)
                {
                    // スクロールを Windows に任せていても、払う操作（戻る/進む）は本アプリが判定する。
                    Lock(Mode.FastSwipeWatch);
                    _prevCentroid = c;
                }
            }
        }
        else if (n == 3 && _settings.ThreeFingerDrag.Enabled)
        {
            var drag = _settings.ThreeFingerDrag;
            if (translation >= drag.StartThresholdMm && translationDominant)
            {
                Lock(Mode.ThreeFingerDrag);
                _dragButton = drag.Button;
                if (_dragButton != MouseButtonKind.None)
                {
                    _sink.OnGesture(new ButtonChanged(_dragButton, true, ButtonSource.ThreeFingerDrag));
                }

                _prevCentroid = c;
            }
        }
        else if (n is 3 or 4)
        {
            if (_settings.Swipe.Enabled && translation >= _settings.Swipe.ThresholdMm && translationDominant)
            {
                if (n == 3 && !_settings.Swipe.ThreeFingerEnabled)
                {
                    // 3本指は「使わない」を選べる。何も認識せず（履歴にも残さず）、指がすべて離れるまで待つ。
                    // 待たないと、1本だけ先に離れたときに、残りの2本を2本指の操作と取り違える。
                    Lock(Mode.Suppressed);
                    return;
                }

                Lock(Mode.Swipe);
                _sink.OnGesture(new Swiped(n, DirectionOf(move)));
            }
        }
    }

    private void Lock(Mode mode)
    {
        _mode = mode;
        _tap.Invalid = true;
        FlushPending();
    }

    private bool InRightBand(Point2 p) => _settings.EdgeScroll.Right is { Enabled: true } right && p.X >= _geometry.WidthMm - right.WidthMm;

    private bool InBottomBand(Point2 p) => _settings.EdgeScroll.Bottom is { Enabled: true } bottom && p.Y >= _geometry.HeightMm - bottom.WidthMm;

    /// <summary>この指が触れ始めた場所から、端スクロールを始めてよいか。</summary>
    private bool CanStartEdge(TouchContact c) =>
        !_buttonDown && !_tapDrag && !_dragHeld && !_previousIds.Contains(c.Id) &&
        _currentFrameMs - _lastTapMs >= _settings.TapClick.TapDragWindowMs &&
        (InRightBand(c.Position) || InBottomBand(c.Position));

    private void BeginEdge(TouchContact c, double now)
    {
        _mode = Mode.EdgeWait;
        _edgeId = c.Id;
        _edgeStartMs = now;
        _baseCentroid = c.Position;
        _prevCentroid = c.Position;
        _velocity.Clear();
        _tap.Ignored = InIgnoredEdge(c);
    }

    /// <summary>
    /// 端に沿って動いたらスクロール、そうでなければふつうのポインタ移動に決める。
    /// 指が触れた直後は、端に沿った動きでも、離れる動きやななめに見えることがあるので、もう少し動くまで待つ。それでもななめなら、大きいほうの向きで決める。
    /// </summary>
    private void DecideEdge(TouchContact c, double now)
    {
        // 右下の角は両方の端にあたるので、動いた向きで決める。
        bool right = InRightBand(_baseCentroid), bottom = InBottomBand(_baseCentroid);
        if (right != bottom)
        {
            // 少し内側に触れて、端まで滑らせてからなぞることがある。端へ近づいた分は、離れる動きに数えない。
            _baseCentroid = right
                ? new Point2(Math.Max(_baseCentroid.X, c.X), _baseCentroid.Y)
                : new Point2(_baseCentroid.X, Math.Max(_baseCentroid.Y, c.Y));
        }

        var move = c.Position - _baseCentroid;
        double threshold = _settings.EdgeScroll.StartThresholdMm;
        if (move.Length < threshold)
        {
            return;
        }

        bool last = move.Length >= threshold + EdgeLandingShiftMm;
        double ax = Math.Abs(move.X), ay = Math.Abs(move.Y), ratio = last ? 1 : EdgeDirectionRatio;
        bool vertical = right && ay > ax * ratio;
        bool horizontal = bottom && ax > ay * ratio;
        if (!vertical && !horizontal)
        {
            bool leaving = move.Length >= EdgeLandingShiftMm && (!right || ax >= ay * EdgeLeavingRatio) && (!bottom || ay >= ax * EdgeLeavingRatio);
            if (last || leaving)
            {
                _mode = Mode.Pointer;
            }

            return;
        }

        Lock(Mode.EdgeScroll);
        _scrollSource = vertical ? ScrollSource.RightEdge : ScrollSource.BottomEdge;
        _axis = vertical ? ScrollAxis.Vertical : ScrollAxis.Horizontal;
        _autoScroll = ScrollingEdge.Motion == EdgeScrollMotion.Auto;
        _autoScrollMs = now;
        _prevCentroid = _baseCentroid; // 決めるまでに動いた分も送る
        UpdateEdgeScroll(c.Position, now);
    }

    /// <summary>いまスクロールしている端の設定。</summary>
    private EdgeStripSettings ScrollingEdge => _scrollSource == ScrollSource.RightEdge ? _settings.EdgeScroll.Right : _settings.EdgeScroll.Bottom;

    private void UpdateEdgeScroll(Point2 position, double now)
    {
        if (!_autoScroll)
        {
            UpdateScroll(position, now);
            return;
        }

        _prevCentroid = position;
        StepAutoScroll(now);
    }

    /// <summary>
    /// オートスクロールを、前に進めたときから now までの時間の分だけ進める。フレームと定期処理の両方から呼び、どちらで進めても量は変わらない。
    /// 向きはマウスのオートスクロールと同じで、指を動かした側へ進む（指を下へ → 下へ）。
    /// </summary>
    private void StepAutoScroll(double now)
    {
        double ms = Math.Min(now - _autoScrollMs, AutoScrollMaxStepMs);
        if (ms <= 0)
        {
            return; // フレームの時刻は、先に済んだ定期処理より少し前のことがある
        }

        _autoScrollMs = now;
        bool vertical = _axis == ScrollAxis.Vertical;
        var offset = _prevCentroid - _baseCentroid;
        double wheel = AutoScrollPerSec(vertical ? offset.Y : offset.X, ScrollingEdge.Speed) * ms / 1000.0;
        if (wheel != 0)
        {
            _sink.OnGesture(new Scrolled(vertical ? 0 : wheel, vertical ? -wheel : 0, false, _scrollSource)); // 縦は、正が上方向
        }
    }

    /// <summary>オートスクロールの速さ（1秒あたりのホイール量）。触れた場所から離すほど速い。符号は、離した向きと同じ。</summary>
    /// <param name="offsetMm">端に沿って、触れた場所から動いた距離。</param>
    public static double AutoScrollPerSec(double offsetMm, double speed)
    {
        double x = Math.Max(0, Math.Abs(offsetMm) - AutoScrollSlackMm);
        return Math.Sign(offsetMm) * Math.Min(AutoScrollGain * speed * x * x, AutoScrollMaxPerSec);
    }

    /// <summary>
    /// Windows が動かすポインタを止めるかを、いまの状態から決めて、変わったときだけ知らせる。
    /// 終わり方ごとに放すと漏れやすいので、フレームと定期処理の最後に、まとめてここで決める。
    /// </summary>
    private void UpdatePointerHold(double now)
    {
        bool hold = !_settings.Pointer.Enabled && _mode switch
        {
            Mode.EdgeScroll => true,
            Mode.EdgeWait => now - _edgeStartMs <= EdgeWaitHoldMs || _tap.MaxMoveMm >= EdgeWaitMoveMm,
            _ => false,
        };
        if (hold != _holdingPointer)
        {
            _holdingPointer = hold;
            _sink.OnGesture(new PointerHoldChanged(hold, Linger: !hold && _mode == Mode.Idle));
        }
    }

    private ScrollAxis DetermineAxis(Point2 move)
    {
        if (!_settings.Scroll.Horizontal)
        {
            return ScrollAxis.Vertical;
        }

        if (!_settings.Scroll.AxisLock)
        {
            return ScrollAxis.Free;
        }

        double ax = Math.Abs(move.X), ay = Math.Abs(move.Y);
        if (ay >= ax * 2)
        {
            return ScrollAxis.Vertical;
        }

        return ax >= ay * 2 ? ScrollAxis.Horizontal : ScrollAxis.Free;
    }

    private Point2 ApplyAxis(Point2 d) => _axis switch
    {
        ScrollAxis.Vertical => new Point2(0, d.Y),
        ScrollAxis.Horizontal => new Point2(d.X, 0),
        _ => d,
    };

    public static SwipeDirection DirectionOf(Point2 move) =>
        Math.Abs(move.X) >= Math.Abs(move.Y)
            ? (move.X >= 0 ? SwipeDirection.Right : SwipeDirection.Left)
            : (move.Y >= 0 ? SwipeDirection.Down : SwipeDirection.Up);

    private void UpdateScroll(Point2 centroid, double now)
    {
        var delta = ApplyAxis(centroid - _prevCentroid);
        _prevCentroid = centroid;
        _velocity.Add(now, centroid);
        if (delta.Length <= 0)
        {
            return;
        }

        double limit = _settings.Scroll.SpeedLimitMmPerSec;
        if (limit > 0)
        {
            // 速さの上限: このフレームで動いてよい距離を超えた分は捨てる（急に速くなりすぎるのを防ぐ）。
            double dtMs = double.IsNaN(_lastFrameMs) ? 11 : Math.Clamp(now - _lastFrameMs, 1, 100);
            delta = LimitLength(delta, limit * dtMs / 1000.0);
        }

        var (wx, wy) = ToWheel(delta);
        _sink.OnGesture(new Scrolled(wx, wy, false, _scrollSource));
    }

    /// <summary>指の移動量（mm）をホイール量に変換する。ナチュラル: 指を上へ → 内容が上へ（下スクロール）。</summary>
    private (double Wx, double Wy) ToWheel(Point2 deltaMm)
    {
        if (_scrollSource != ScrollSource.TwoFingers)
        {
            double perMm = ScrollingEdge.Speed * EdgeWheelUnitsPerMm * (_settings.EdgeScroll.NaturalScrolling ? 1 : -1);
            return (-deltaMm.X * perMm, deltaMm.Y * perMm);
        }

        var s = _settings.Scroll;
        double k = s.Speed * BaseWheelUnitsPerMm;
        double wy = (s.NaturalScrolling ? deltaMm.Y : -deltaMm.Y) * k;
        double wx = s.Horizontal ? (s.NaturalScrolling ? -deltaMm.X : deltaMm.X) * k : 0;
        return (wx, wy);
    }

    /// <summary>
    /// 2本指の高速スワイプ（戻る/進む）。指を離した時点で、横方向に速く・十分な距離・短時間で動いていれば発火する。
    /// それまでに出た少量の横スクロールはそのまま（Mac と同様）。発火したら慣性スクロールは出さない。
    /// </summary>
    private bool TryFastSwipe(double now)
    {
        var sw = _settings.Swipe;
        if (!sw.Enabled || !sw.TwoFingerFastSwipe || _gestureFingers != 2)
        {
            return false;
        }

        var move = _prevCentroid - _baseCentroid;
        double ax = Math.Abs(move.X), ay = Math.Abs(move.Y);
        double durationMs = Math.Max(1, now - _baselineMs);
        if (ax < sw.TwoFingerFastSwipeMinDistanceMm || ax < ay * 2 || durationMs > sw.TwoFingerFastSwipeMaxDurationMs ||
            ax / (durationMs / 1000.0) < sw.TwoFingerFastSwipeMinSpeed)
        {
            return false;
        }

        _sink.OnGesture(new Swiped(2, move.X >= 0 ? SwipeDirection.Right : SwipeDirection.Left));
        return true;
    }

    private void UpdateThreeFingerDrag(List<TouchContact> active, double now)
    {
        if (active.Count != _gestureFingers)
        {
            return;
        }

        var c = Centroid(active);
        var delta = c - _prevCentroid;
        _prevCentroid = c;
        if (delta.Length <= 0)
        {
            return;
        }

        double dtMs = double.IsNaN(_lastFrameMs) ? 11 : Math.Clamp(now - _lastFrameMs, 1, 100);
        double speed = delta.Length / (dtMs / 1000.0);
        // PTP 接続中のポインタは Windows が動かすため、ドラッグの速さはポインタ設定と切り離して専用の値で決める。
        var drag = _settings.ThreeFingerDrag;
        double gain = BasePixelsPerMm * drag.Speed * AccelerationFactor(speed, drag.Acceleration);
        _sink.OnGesture(new PointerMoved(delta.X * gain, delta.Y * gain));
    }

    private void ReleaseDrag()
    {
        if (_dragButton != MouseButtonKind.None && (_dragHeld || _mode == Mode.ThreeFingerDrag))
        {
            _sink.OnGesture(new ButtonChanged(_dragButton, false, ButtonSource.ThreeFingerDrag));
        }

        _dragHeld = false;
        _dragButton = MouseButtonKind.None;
    }

    private bool TryStartInertia(double now)
    {
        // 勢いの強さ（摩擦・最低の速さ・上限）は、端スクロールも「スクロール」の設定を使う。
        if (!(_scrollSource == ScrollSource.TwoFingers ? _settings.Scroll.Inertia : _settings.EdgeScroll.Inertia))
        {
            return false;
        }

        var v = ApplyAxis(_velocity.Velocity(now));
        if (v.Length < _settings.Scroll.InertiaMinVelocity)
        {
            return false;
        }

        double limit = _settings.Scroll.SpeedLimitMmPerSec;
        _inertia.Start(limit > 0 ? LimitLength(v, limit) : v, now);
        return true;
    }

    /// <summary>ベクトルの長さを max 以下に縮める（向きは変えない）。</summary>
    public static Point2 LimitLength(Point2 v, double max)
    {
        double len = v.Length;
        return len > max && len > 0 ? v * (max / len) : v;
    }

    private void UpdatePinch(List<TouchContact> active)
    {
        if (active.Count != _gestureFingers)
        {
            return;
        }

        var c = Centroid(active);
        double spread = Math.Max(Spread(active, c), _settings.Pinch.MinSpreadMm);
        double alpha = 1.0 - _settings.Pinch.Smoothing;
        _smoothedSpread += alpha * (spread - _smoothedSpread);
        double logDelta = Math.Log(_smoothedSpread / _prevSmoothedSpread);
        _prevSmoothedSpread = _smoothedSpread;
        if (Math.Abs(logDelta) > 1e-9)
        {
            _sink.OnGesture(new PinchUpdated(_gestureFingers, logDelta, Math.Log(_smoothedSpread / _baseSpread)));
        }
    }

    public static Point2 Centroid(IReadOnlyList<TouchContact> contacts)
    {
        if (contacts.Count == 0)
        {
            return Point2.Zero;
        }

        double x = 0, y = 0;
        foreach (var c in contacts)
        {
            x += c.X;
            y += c.Y;
        }

        return new Point2(x / contacts.Count, y / contacts.Count);
    }

    /// <summary>指の広がり＝重心からの平均距離（mm）。2本指なら指の間隔の半分。</summary>
    public static double Spread(IReadOnlyList<TouchContact> contacts, Point2 centroid)
    {
        if (contacts.Count == 0)
        {
            return 0;
        }

        double sum = 0;
        foreach (var c in contacts)
        {
            sum += Point2.Distance(c.Position, centroid);
        }

        return sum / contacts.Count;
    }

    private sealed class Track
    {
        public Point2 Start;
        public Point2 Last;
        public double StartMs;
    }

    private struct TapCandidate
    {
        public bool Active;
        public bool Invalid;

        /// <summary>「端を無視」の範囲で触れ始めた（端スクロールのためだけに見ているので、タップにはしない）。</summary>
        public bool Ignored;
        public double StartMs;
        public int MaxFingers;
        public double MaxMoveMm;
    }

    private sealed record PendingTap(int Fingers, double CreatedMs, double Deadline, bool ForDrag);
}
