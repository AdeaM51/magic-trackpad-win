using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Gestures;
using MagicTrackpadWin.Core.Logging;

namespace MagicTrackpadWin.Core.Actions;

/// <summary>
/// 認識したジェスチャを、設定（アプリ別プロファイルを含む）に従って実際の入力へ変換する。
/// GestureEngine と同じスレッドから呼ぶこと。
/// </summary>
public sealed class ActionRouter : IGestureSink
{
    private const string Category = "Action";
    private readonly IInputInjector _injector;
    private readonly IZoomBackendProvider _zooms;
    private readonly IForegroundProcessProvider _foreground;
    private readonly IPointerOwnership _ownership;
    private readonly Func<double> _clock;
    private readonly ILog _log;
    private readonly FractionalAccumulator _pointerX = new();
    private readonly FractionalAccumulator _pointerY = new();
    private readonly FractionalAccumulator _wheelX = new();
    private readonly FractionalAccumulator _wheelY = new();
    private AppSettings _settings;
    private IZoomBackend? _activeZoom;
    private PinchGestureSettings? _activePinch;
    private readonly HashSet<MouseButtonKind> _heldButtons = new();
    private readonly ITouchScrollBackend? _touchScroll;
    private readonly ICursorProcessProvider? _cursorProcess;
    private readonly IPointerHold? _pointerHold;
    private bool _holdingPointer;
    private bool _scrollDecided;
    private bool _touchScrollActive;
    private bool _skipInertia;
    private bool _notchWheel;
    private double _wheelScale = 1.0;

    public ActionRouter(
        IInputInjector injector,
        IZoomBackendProvider zooms,
        IForegroundProcessProvider foreground,
        IPointerOwnership ownership,
        AppSettings settings,
        Func<double> clock,
        ILog log,
        ITouchScrollBackend? touchScroll = null,
        ICursorProcessProvider? cursorProcess = null,
        IPointerHold? pointerHold = null)
    {
        _injector = injector;
        _zooms = zooms;
        _foreground = foreground;
        _ownership = ownership;
        _settings = settings;
        _clock = clock;
        _log = log;
        _touchScroll = touchScroll;
        _cursorProcess = cursorProcess;
        _pointerHold = pointerHold;
    }

    /// <summary>今のスクロールを合成タッチで送っているか（診断・テスト用）。</summary>
    public bool IsTouchScrolling => _touchScrollActive;

    /// <summary>処理したジェスチャを知らせる（画面の表示と履歴のため。重い処理はしないこと）。</summary>
    public event Action<GestureEvent>? GestureObserved;

    public bool NeedsTick => _zooms.All.Any(z => z.NeedsTick) || _touchScroll?.NeedsTick == true || _holdingPointer;

    public string? ActiveZoomDescription => _activeZoom is null ? null : JapaneseEnumConverter.GetLabel(_activeZoom.Mode);

    public void UpdateSettings(AppSettings settings) => _settings = settings;

    public void Tick(double nowMs)
    {
        foreach (var z in _zooms.All)
        {
            if (z.NeedsTick)
            {
                Safe(() => z.Tick(nowMs), "ズームの定期処理");
            }
        }

        if (_touchScroll is { NeedsTick: true } ts)
        {
            Safe(() => ts.Tick(nowMs), "合成タッチスクロールの定期処理");
        }

        if (_holdingPointer && _pointerHold is not null)
        {
            Safe(_pointerHold.Hold, "ポインタを止める期限の延長");
        }
    }

    public void OnGesture(GestureEvent gesture)
    {
        GestureObserved?.Invoke(gesture);
        Safe(() => Route(gesture), gesture.GetType().Name);
    }

    /// <summary>画面全体ズームなどの表示を元に戻す。</summary>
    public void ResetZoomViews()
    {
        foreach (var z in _zooms.All)
        {
            Safe(z.ResetView, "ズームの解除");
        }
    }

    /// <summary>押したままのボタン・ズームを終了する（一時停止・切断時）。</summary>
    public void ReleaseAll()
    {
        if (_activeZoom is not null)
        {
            Safe(() => _activeZoom.End(_clock()), "ズーム終了");
            _activeZoom = null;
        }

        ResetScrollState();
        Safe(() => SetPointerHold(false, linger: false), "ポインタを放す");

        foreach (var b in _heldButtons.ToList())
        {
            Safe(() => _injector.Button(b, false), "ボタン解放");
        }

        _heldButtons.Clear();
        Safe(_injector.ReleaseAll, "入力の解放");
    }

    private void Route(GestureEvent gesture)
    {
        switch (gesture)
        {
            case PointerMoved pm:
                if (_ownership.AppControlsPointer)
                {
                    int dx = _pointerX.Add(pm.Dx), dy = _pointerY.Add(pm.Dy);
                    if (dx != 0 || dy != 0)
                    {
                        _injector.MovePointer(dx, dy);
                    }
                }

                break;

            case Scrolled s:
                if (_skipInertia)
                {
                    if (s.IsInertia)
                    {
                        // 合成タッチのあとの慣性は、対象の画面自身のタッチ慣性に任せる（二重に動かさない）。
                        break;
                    }

                    _skipInertia = false;
                }

                if (!_scrollDecided)
                {
                    BeginScrollSession(s.Source);
                }

                if (_touchScrollActive && _touchScroll is not null)
                {
                    _touchScroll.Update(s.WheelX, s.WheelY, _clock());
                }
                else
                {
                    EmitWheel(s);
                }

                break;

            case ScrollEnded e:
                if (!_notchWheel)
                {
                    _wheelX.Reset();
                    _wheelY.Reset();
                }

                if (_touchScrollActive)
                {
                    // 合成タッチは、実際の指を離したらすぐ離す。仮想の指を置いたままだと、
                    // 慣性のあいだ1本指でポインタを動かせないため。
                    EndScrollSession();
                    _skipInertia = e.InertiaStarted;
                }
                else if (!e.InertiaStarted)
                {
                    EndScrollSession();
                    _skipInertia = false;
                }

                break;

            case PointerHoldChanged h:
                SetPointerHold(h.Hold, h.Linger);
                break;

            case ButtonChanged b:
                if (_ownership.AppControlsPointer || !b.IsDown)
                {
                    if (b.IsDown)
                    {
                        _heldButtons.Add(b.Button);
                        _injector.Button(b.Button, true);
                    }
                    else if (_heldButtons.Remove(b.Button))
                    {
                        _injector.Button(b.Button, false);
                    }
                }

                break;

            case Tapped t:
                Execute(t.Fingers switch
                {
                    1 => _settings.TapClick.OneFingerTap,
                    2 => _settings.TapClick.TwoFingerTap,
                    3 => _settings.TapClick.ThreeFingerTap,
                    4 => _settings.TapClick.FourFingerTap,
                    _ => new ActionBinding(ActionType.None),
                });
                break;

            case DoubleTapped:
                Execute(_settings.TapClick.TwoFingerDoubleTap);
                break;

            case Swiped sw:
                Execute(_settings.Swipe.Get(sw.Fingers, sw.Direction));
                break;

            case PinchStarted ps:
                BeginZoom(ps);
                break;

            case PinchUpdated pu:
                if (_activeZoom is not null && _activePinch is not null)
                {
                    double sign = _activePinch.InvertDirection ? -1 : 1;
                    _activeZoom.Update(pu.LogScaleDelta * _activePinch.Sensitivity * sign, _clock());
                }

                break;

            case PinchEnded:
                _activeZoom?.End(_clock());
                _activeZoom = null;
                _activePinch = null;
                break;
        }
    }

    /// <summary>スクロールの始まりに、カーソル下のアプリを見てホイールか合成タッチかを決める（終わるまで変えない）。</summary>
    private void BeginScrollSession(ScrollSource source)
    {
        _scrollDecided = true;
        string? process = null;
        try
        {
            process = _cursorProcess?.GetProcessNameAtCursor();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            _log.Debug(Category, $"カーソル下のアプリ名を取得できませんでした: {ex.Message}");
        }

        _wheelScale = TouchScrollPolicy.WheelScale(_settings.Scroll, process);
        bool notch = TouchScrollPolicy.ShouldUseNotch(_settings.Scroll, process);
        if (notch != _notchWheel)
        {
            // 送り方が変わるときは、前のスクロールの端数を持ち越さない。
            _wheelX.Reset();
            _wheelY.Reset();
            _notchWheel = notch;
        }

        // 端スクロールは、どのアプリでもホイールで送る（合成タッチの間は、Windows がカーソルを隠すため）。
        if (source != ScrollSource.TwoFingers || _touchScroll is null || !TouchScrollPolicy.ShouldUseTouch(_settings.Scroll, process))
        {
            return;
        }

        _touchScrollActive = _touchScroll.Begin(_settings.Scroll.TouchScrollPixelsPerNotch, _clock());
        _log.Debug(Category, _touchScrollActive
            ? $"合成タッチでスクロールします（カーソル下: {process}）。"
            : $"合成タッチを使えないため、ホイールで送ります（カーソル下: {process}）。");
    }

    private void SetPointerHold(bool hold, bool linger)
    {
        if (_pointerHold is null || hold == _holdingPointer)
        {
            return;
        }

        _holdingPointer = hold;
        if (hold)
        {
            _pointerHold.Hold();
        }
        else
        {
            _pointerHold.Release(linger);
        }
    }

    private void EndScrollSession()
    {
        if (_touchScrollActive && _touchScroll is not null)
        {
            var ts = _touchScroll;
            Safe(() => ts.End(_clock()), "合成タッチスクロールの終了");
        }

        _touchScrollActive = false;
        _scrollDecided = false;
    }

    private void ResetScrollState()
    {
        EndScrollSession();
        _skipInertia = false;
    }

    private void EmitWheel(Scrolled s)
    {
        int wx, wy;
        if (_notchWheel)
        {
            wx = _wheelX.AddQuantized(s.WheelX * _wheelScale, 120);
            wy = _wheelY.AddQuantized(s.WheelY * _wheelScale, 120);
        }
        else
        {
            wx = _wheelX.Add(s.WheelX * _wheelScale);
            wy = _wheelY.Add(s.WheelY * _wheelScale);
        }

        if (wx != 0 || wy != 0)
        {
            _injector.Wheel(wy, wx);
        }
    }

    private void BeginZoom(PinchStarted ps)
    {
        string? process = null;
        try
        {
            process = _foreground.GetForegroundProcessName();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            _log.Debug(Category, $"前面アプリ名を取得できませんでした: {ex.Message}");
        }

        var pinch = ProfileResolver.ResolvePinch(_settings, ps.Fingers, process);
        if (!pinch.Enabled || pinch.Mode == ZoomMode.Disabled)
        {
            return;
        }

        var backend = _zooms.Get(pinch.Mode);
        if (backend is null)
        {
            _log.Warn(Category, $"ズーム方式「{JapaneseEnumConverter.GetLabel(pinch.Mode)}」はこの環境で使えません。");
            return;
        }

        _activeZoom = backend;
        _activePinch = pinch;
        backend.Begin(new ZoomContext(pinch, ps.Fingers, process), _clock());
        _log.Debug(Category, $"{ps.Fingers}本指ピンチ開始: {JapaneseEnumConverter.GetLabel(pinch.Mode)}（前面: {process ?? "不明"}）");
    }

    /// <summary>1回で終わる動作を実行する。</summary>
    public void Execute(ActionBinding binding)
    {
        switch (binding.Type)
        {
            case ActionType.None:
                return;
            case ActionType.LeftClick:
                _injector.Click(MouseButtonKind.Left);
                break;
            case ActionType.RightClick:
                _injector.Click(MouseButtonKind.Right);
                break;
            case ActionType.MiddleClick:
                _injector.Click(MouseButtonKind.Middle);
                break;
            case ActionType.DoubleClick:
                _injector.Click(MouseButtonKind.Left, 2);
                break;
            case ActionType.KeyChord:
                if (KeyChord.TryParse(binding.Keys, out var chord, out var error))
                {
                    _injector.SendChord(chord);
                }
                else
                {
                    _log.Warn(Category, $"キー「{binding.Keys}」を送れません: {error}");
                }

                break;
            case ActionType.ZoomIn:
                _injector.SendChord(KeyChord.AppZoomIn);
                break;
            case ActionType.ZoomOut:
                _injector.SendChord(KeyChord.AppZoomOut);
                break;
            case ActionType.ZoomReset:
                _injector.SendChord(KeyChord.AppZoomReset);
                break;
            case ActionType.MagnifierZoomIn:
                _injector.SendChord(KeyChord.MagnifierIn);
                break;
            case ActionType.MagnifierZoomOut:
                _injector.SendChord(KeyChord.MagnifierOut);
                break;
            case ActionType.MagnifierClose:
                _injector.SendChord(KeyChord.MagnifierClose);
                break;
            case ActionType.ScreenZoomReset:
                ResetZoomViews();
                break;
        }
    }

    private void Safe(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            // 入力送出の失敗でジェスチャ処理全体を止めない。
            _log.Error(Category, $"{what} の処理中にエラーが発生しました。", ex);
        }
    }
}
