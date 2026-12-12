using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Gestures;

namespace MagicTrackpadWin.Core.Tests;

public class GestureEngineTests
{
    // ---------- ポインタ ----------

    [Fact]
    public void OneFinger_MovesPointerInSameDirection()
    {
        var s = new TouchScript();
        s.Move([(1, 50, 50, 60, 55)], steps: 10);
        s.Lift();
        var moves = s.Sink.Of<PointerMoved>().ToList();
        Assert.NotEmpty(moves);
        Assert.True(moves.Sum(m => m.Dx) > 0);
        Assert.True(moves.Sum(m => m.Dy) > 0);
        Assert.Empty(s.Sink.Of<Scrolled>());
    }

    [Fact]
    public void Pointer_FasterMovementTravelsFurtherWithAcceleration()
    {
        Assert.Equal(1.0, GestureEngine.AccelerationFactor(10, 1.0));
        Assert.Equal(2.0, GestureEngine.AccelerationFactor(500, 1.0));
        Assert.Equal(1.0, GestureEngine.AccelerationFactor(500, 0.0));
    }

    [Fact]
    public void LiftingSecondFinger_DoesNotJumpPointer()
    {
        var s = new TouchScript();
        s.Move([(1, 50, 50, 50, 70), (2, 70, 50, 70, 70)], steps: 10);
        // 1本だけ離し、残りの指を動かしても（全指が離れるまで）ポインタは動かない。
        s.Move([(2, 70, 70, 80, 80)], steps: 5);
        Assert.Empty(s.Sink.Of<PointerMoved>());
    }

    // ---------- スクロール ----------

    [Fact]
    public void TwoFingerVerticalMove_Scrolls_NaturalDirection()
    {
        var s = new TouchScript();
        // 指を上へ（Y 減少）→ ナチュラルでは下スクロール（ホイール負）。
        s.Move([(1, 60, 70, 60, 50), (2, 80, 70, 80, 50)], steps: 15);
        var scroll = s.Sink.Of<Scrolled>().ToList();
        Assert.NotEmpty(scroll);
        Assert.True(scroll.Sum(x => x.WheelY) < 0);
        Assert.Equal(0, scroll.Sum(x => x.WheelX), 6);
        Assert.Empty(s.Sink.Of<PinchStarted>());
        Assert.Empty(s.Sink.Of<PointerMoved>());
    }

    [Fact]
    public void TraditionalScrolling_InvertsDirection()
    {
        var settings = new AppSettings();
        settings.Scroll.NaturalScrolling = false;
        var s = new TouchScript(settings);
        s.Move([(1, 60, 70, 60, 50), (2, 80, 70, 80, 50)], steps: 15);
        Assert.True(s.Sink.Of<Scrolled>().Sum(x => x.WheelY) > 0);
    }

    [Fact]
    public void HorizontalScroll_NaturalFingersLeftScrollsRight()
    {
        var s = new TouchScript();
        s.Move([(1, 80, 50, 60, 50), (2, 80, 70, 60, 70)], steps: 15);
        var scroll = s.Sink.Of<Scrolled>().ToList();
        Assert.True(scroll.Sum(x => x.WheelX) > 0);
        Assert.Equal(0, scroll.Sum(x => x.WheelY), 6);
    }

    [Fact]
    public void FastFlick_StartsInertiaThatDecaysAndStops()
    {
        var s = new TouchScript();
        s.Move([(1, 60, 80, 60, 40), (2, 80, 80, 80, 40)], steps: 8);
        s.Lift();
        var end = s.Sink.Of<ScrollEnded>().First();
        Assert.True(end.InertiaStarted);
        int before = s.Sink.Of<Scrolled>().Count();
        s.Wait(3000);
        var inertia = s.Sink.Of<Scrolled>().Where(x => x.IsInertia).ToList();
        Assert.True(inertia.Count > 5);
        Assert.True(inertia.All(x => x.WheelY < 0));
        // 減衰して止まる（後半ほど量が小さい）。
        Assert.True(Math.Abs(inertia[^1].WheelY) < Math.Abs(inertia[0].WheelY));
        Assert.False(s.Engine.NeedsTick);
        Assert.True(s.Sink.Of<Scrolled>().Count() > before);
    }

    [Fact]
    public void SlowLift_NoInertia()
    {
        var s = new TouchScript();
        s.Move([(1, 60, 60, 60, 55), (2, 80, 60, 80, 55)], steps: 30);
        // 止めてから離す（離す前に 100ms 静止）。
        for (int i = 0; i < 10; i++)
        {
            s.Frame((1, 60, 55), (2, 80, 55));
        }

        s.Lift();
        Assert.False(s.Sink.Of<ScrollEnded>().Last().InertiaStarted);
    }

    [Fact]
    public void TouchDuringInertia_StopsIt()
    {
        var s = new TouchScript();
        s.Move([(1, 60, 80, 60, 40), (2, 80, 80, 80, 40)], steps: 8);
        s.Lift();
        s.Wait(50);
        s.Frame((1, 50, 50));
        int count = s.Sink.Of<Scrolled>().Count();
        s.Wait(500);
        Assert.Equal(count, s.Sink.Of<Scrolled>().Count());
    }

    // ---------- ピンチ ----------

    [Fact]
    public void TwoFingerPinchOut_StartsPinchWithPositiveScale()
    {
        var s = new TouchScript();
        s.Move([(1, 70, 57, 50, 57), (2, 90, 57, 110, 57)], steps: 20);
        s.Lift();
        var start = Assert.Single(s.Sink.Of<PinchStarted>());
        Assert.Equal(2, start.Fingers);
        var updates = s.Sink.Of<PinchUpdated>().ToList();
        Assert.NotEmpty(updates);
        Assert.True(updates.Sum(u => u.LogScaleDelta) > 0.5);
        Assert.Single(s.Sink.Of<PinchEnded>());
        Assert.Empty(s.Sink.Of<Scrolled>());
    }

    [Fact]
    public void TwoFingerPinchIn_NegativeScale()
    {
        var s = new TouchScript();
        s.Move([(1, 40, 57, 70, 57), (2, 120, 57, 90, 57)], steps: 20);
        Assert.True(s.Sink.Of<PinchUpdated>().Sum(u => u.LogScaleDelta) < -0.5);
    }

    [Fact]
    public void AsymmetricPinch_OneFingerStill_IsPinchNotScroll()
    {
        var s = new TouchScript();
        // 親指を固定し、人差し指だけ離していく（よくある持ち方）。
        s.Move([(1, 60, 60, 60, 60), (2, 75, 60, 110, 60)], steps: 20);
        Assert.Single(s.Sink.Of<PinchStarted>());
        Assert.Empty(s.Sink.Of<Scrolled>());
    }

    [Fact]
    public void PinchScale_MatchesFingerSpreadRatio()
    {
        var settings = new AppSettings();
        settings.Pinch.Smoothing = 0;
        var s = new TouchScript(settings);
        // 間隔 20mm → 60mm（3倍）。しきい値分（判定まで）を除いた変化量が出る。
        s.Move([(1, 70, 57, 50, 57), (2, 90, 57, 110, 57)], steps: 40);
        var total = s.Sink.Of<PinchUpdated>().Last().TotalLogScale;
        Assert.InRange(Math.Exp(total), 2.9, 3.1);
    }

    [Fact]
    public void SmallSpreadJitter_BelowThreshold_IsNotPinch()
    {
        var s = new TouchScript();
        s.Move([(1, 70, 57, 69, 57), (2, 90, 57, 91, 57)], steps: 10);
        Assert.Empty(s.Sink.Of<PinchStarted>());
    }

    [Fact]
    public void ThreeFingerPinch_IsRecognized()
    {
        var s = new TouchScript();
        s.Move([(1, 70, 50, 55, 40), (2, 90, 50, 105, 40), (3, 80, 65, 80, 80)], steps: 20);
        var start = Assert.Single(s.Sink.Of<PinchStarted>());
        Assert.Equal(3, start.Fingers);
        Assert.True(s.Sink.Of<PinchUpdated>().Sum(u => u.LogScaleDelta) > 0.3);
        Assert.Empty(s.Sink.Of<Swiped>());
    }

    [Fact]
    public void DisabledPinch_TwoFingersSpread_DoesNotPinch()
    {
        var settings = new AppSettings();
        settings.Pinch.TwoFinger.Enabled = false;
        var s = new TouchScript(settings);
        s.Move([(1, 70, 57, 50, 57), (2, 90, 57, 110, 57)], steps: 20);
        Assert.Empty(s.Sink.Of<PinchStarted>());
    }

    [Fact]
    public void ScrollThenSpread_StaysScroll_NoMidGesturePinch()
    {
        var s = new TouchScript();
        s.Move([(1, 60, 70, 60, 50), (2, 80, 70, 80, 50)], steps: 10);
        s.Move([(1, 60, 50, 50, 50), (2, 80, 50, 90, 50)], steps: 10);
        Assert.Empty(s.Sink.Of<PinchStarted>());
    }

    [Fact]
    public void AddingThirdFingerDuringScroll_EndsScrollAndRebaselines()
    {
        var s = new TouchScript();
        s.Move([(1, 60, 70, 60, 60), (2, 80, 70, 80, 60)], steps: 10);
        s.Move([(1, 60, 60, 60, 60), (2, 80, 60, 80, 60), (3, 100, 60, 100, 60)], steps: 2);
        Assert.Single(s.Sink.Of<ScrollEnded>());
        Assert.Contains("判定中", s.Engine.StateName);
    }

    // ---------- スワイプ ----------

    [Theory]
    [InlineData(0, -20, SwipeDirection.Up)]
    [InlineData(0, 20, SwipeDirection.Down)]
    [InlineData(-20, 0, SwipeDirection.Left)]
    [InlineData(20, 0, SwipeDirection.Right)]
    public void ThreeFingerSwipe_FiresOnceWithDirection(double dx, double dy, SwipeDirection expected)
    {
        var settings = new AppSettings();
        settings.ThreeFingerDrag.Enabled = false;
        var s = new TouchScript(settings);
        s.Move([(1, 60, 60, 60 + dx, 60 + dy), (2, 75, 60, 75 + dx, 60 + dy), (3, 90, 60, 90 + dx, 60 + dy)], steps: 15);
        s.Lift();
        var swipe = Assert.Single(s.Sink.Of<Swiped>());
        Assert.Equal(3, swipe.Fingers);
        Assert.Equal(expected, swipe.Direction);
        Assert.Empty(s.Sink.Of<Tapped>());
    }

    [Fact]
    public void FourFingerSwipe_Recognized()
    {
        var s = new TouchScript();
        s.Move([(1, 50, 60, 30, 60), (2, 65, 60, 45, 60), (3, 80, 60, 60, 60), (4, 95, 60, 75, 60)], steps: 15);
        var swipe = Assert.Single(s.Sink.Of<Swiped>());
        Assert.Equal(4, swipe.Fingers);
        Assert.Equal(SwipeDirection.Left, swipe.Direction);
    }

    // ---------- タップ ----------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void QuickTap_ReportsFingerCount(int fingers)
    {
        var s = new TouchScript();
        var pts = Enumerable.Range(1, fingers).Select(i => (i, 50.0 + (i * 15), 60.0)).ToArray();
        s.Frame(pts);
        s.Frame(pts);
        s.Lift();
        // 1本指は「タップしてドラッグ」（既定オン）の受付時間が過ぎてから確定する。
        s.Wait(500);
        var tap = Assert.Single(s.Sink.Of<Tapped>());
        Assert.Equal(fingers, tap.Fingers);
    }

    [Fact]
    public void LongTouch_IsNotTap()
    {
        var s = new TouchScript();
        for (int i = 0; i < 30; i++)
        {
            s.Frame((1, 50, 60));
        }

        s.Lift();
        Assert.Empty(s.Sink.Of<Tapped>());
    }

    [Fact]
    public void MovingTouch_IsNotTap()
    {
        var s = new TouchScript();
        s.Move([(1, 50, 60, 56, 60)], steps: 5);
        s.Lift();
        Assert.Empty(s.Sink.Of<Tapped>());
    }

    [Fact]
    public void TapToClickDisabled_NoTap()
    {
        var settings = new AppSettings();
        settings.TapClick.TapToClick = false;
        var s = new TouchScript(settings);
        s.Frame((1, 50, 60));
        s.Lift();
        Assert.Empty(s.Sink.Of<Tapped>());
    }

    [Fact]
    public void TwoFingerDoubleTap_WhenBound_FiresDoubleTapInsteadOfTwoTaps()
    {
        var settings = new AppSettings();
        settings.TapClick.TwoFingerDoubleTap = new ActionBinding(ActionType.ZoomReset);
        var s = new TouchScript(settings);
        s.Frame((1, 50, 60), (2, 70, 60));
        s.Lift();
        s.Wait(80);
        s.Frame((1, 50, 60), (2, 70, 60));
        s.Lift();
        s.Wait(500);
        Assert.Single(s.Sink.Of<DoubleTapped>());
        Assert.Empty(s.Sink.Of<Tapped>());
    }

    [Fact]
    public void TwoFingerSingleTap_WhenDoubleTapBound_IsDelayedThenFires()
    {
        var settings = new AppSettings();
        settings.TapClick.TwoFingerDoubleTap = new ActionBinding(ActionType.ZoomReset);
        var s = new TouchScript(settings);
        s.Frame((1, 50, 60), (2, 70, 60));
        s.Lift();
        Assert.Empty(s.Sink.Of<Tapped>());
        s.Wait(400);
        Assert.Equal(2, Assert.Single(s.Sink.Of<Tapped>()).Fingers);
    }

    [Fact]
    public void TapToDrag_SecondTouchHoldsLeftButton()
    {
        var settings = new AppSettings();
        settings.TapClick.TapToDrag = true;
        var s = new TouchScript(settings);
        s.Frame((1, 50, 60));
        s.Lift();
        s.Wait(50);
        s.Move([(1, 50, 60, 70, 60)], steps: 10);
        var down = s.Sink.Of<ButtonChanged>().Single();
        Assert.True(down.IsDown);
        Assert.True(s.Sink.Of<PointerMoved>().Any());
        s.Lift();
        var buttons = s.Sink.Of<ButtonChanged>().ToList();
        Assert.Equal(2, buttons.Count);
        Assert.False(buttons[1].IsDown);
        Assert.Empty(s.Sink.Of<Tapped>());
    }

    [Fact]
    public void TapToDrag_SingleTapStillClicksAfterWindow()
    {
        var settings = new AppSettings();
        settings.TapClick.TapToDrag = true;
        var s = new TouchScript(settings);
        s.Frame((1, 50, 60));
        s.Lift();
        s.Wait(400);
        Assert.Single(s.Sink.Of<Tapped>());
        Assert.Empty(s.Sink.Of<ButtonChanged>());
    }

    // ---------- 物理クリック ----------

    [Theory]
    [InlineData(1, MouseButtonKind.Left)]
    [InlineData(2, MouseButtonKind.Right)]
    [InlineData(3, MouseButtonKind.Middle)]
    public void PhysicalClick_MapsByFingerCount(int fingers, MouseButtonKind expected)
    {
        var s = new TouchScript();
        var pts = Enumerable.Range(1, fingers).Select(i => (i, 50.0 + (i * 15), 60.0)).ToArray();
        s.Frame(false, pts);
        s.Frame(true, pts);
        s.Frame(true, pts);
        s.Frame(false, pts);
        s.Lift();
        var b = s.Sink.Of<ButtonChanged>().ToList();
        Assert.Equal(2, b.Count);
        Assert.Equal(expected, b[0].Button);
        Assert.True(b[0].IsDown);
        Assert.Equal(expected, b[1].Button);
        Assert.False(b[1].IsDown);
        Assert.Empty(s.Sink.Of<Tapped>());
    }

    [Fact]
    public void ClickAndDrag_MovesPointerWhileHeld()
    {
        var s = new TouchScript();
        s.Frame(true, (1, 50, 60));
        s.Move([(1, 50, 60, 80, 60)], steps: 10, button: true);
        s.Frame(false, (1, 80, 60));
        Assert.True(s.Sink.Of<PointerMoved>().Sum(p => p.Dx) > 0);
        Assert.Equal(2, s.Sink.Of<ButtonChanged>().Count());
    }

    [Fact]
    public void ThumbHoldsClick_IndexDrags()
    {
        var s = new TouchScript();
        s.Frame(true, (1, 60, 100));
        s.Move([(1, 60, 100, 60, 100), (2, 80, 50, 110, 50)], steps: 10, button: true);
        Assert.Equal(MouseButtonKind.Left, s.Sink.Of<ButtonChanged>().First().Button);
        Assert.True(s.Sink.Of<PointerMoved>().Sum(p => p.Dx) > 0);
        Assert.Empty(s.Sink.Of<Scrolled>());
    }

    [Fact]
    public void CornerRightClick_WhenEnabled()
    {
        var settings = new AppSettings();
        settings.TapClick.BottomRightCornerRightClick = true;
        var s = new TouchScript(settings);
        s.Frame(true, (1, 150, 110));
        Assert.Equal(MouseButtonKind.Right, s.Sink.Of<ButtonChanged>().First().Button);
    }

    // ---------- 2本指の高速スワイプ ----------

    [Theory]
    [InlineData(30, SwipeDirection.Right)]
    [InlineData(-30, SwipeDirection.Left)]
    public void TwoFingerFastSwipe_FiresOnLiftWithoutInertia(double dx, SwipeDirection expected)
    {
        var settings = new AppSettings();
        settings.Swipe.TwoFingerFastSwipe = true; // 既定は「動作なし」
        var s = new TouchScript(settings);
        // 30mm を約 90ms で払う（約 330mm/秒）。
        s.Move([(1, 70, 50, 70 + dx, 50), (2, 70, 70, 70 + dx, 70)], steps: 8);
        s.Lift();
        var swipe = Assert.Single(s.Sink.Of<Swiped>());
        Assert.Equal(2, swipe.Fingers);
        Assert.Equal(expected, swipe.Direction);
        Assert.False(s.Sink.Of<ScrollEnded>().Single().InertiaStarted);
    }

    [Fact]
    public void TwoFingerSlowHorizontalMove_IsJustScroll()
    {
        var s = new TouchScript();
        s.Move([(1, 70, 50, 100, 50), (2, 70, 70, 100, 70)], steps: 60);
        s.Lift();
        Assert.Empty(s.Sink.Of<Swiped>());
        Assert.NotEmpty(s.Sink.Of<Scrolled>());
    }

    [Fact]
    public void TwoFingerFastVerticalFlick_IsNotSwipe()
    {
        var s = new TouchScript();
        s.Move([(1, 60, 80, 60, 40), (2, 80, 80, 80, 40)], steps: 8);
        s.Lift();
        Assert.Empty(s.Sink.Of<Swiped>());
        Assert.True(s.Sink.Of<ScrollEnded>().Single().InertiaStarted);
    }

    [Fact]
    public void TwoFingerFastSwipe_Disabled_FallsBackToInertia()
    {
        var settings = new AppSettings();
        settings.Swipe.TwoFingerFastSwipe = false;
        var s = new TouchScript(settings);
        s.Move([(1, 70, 50, 100, 50), (2, 70, 70, 100, 70)], steps: 8);
        s.Lift();
        Assert.Empty(s.Sink.Of<Swiped>());
    }

    /// <summary>2本指スクロールとピンチを Windows に任せ、払う操作だけを本アプリが処理する設定。</summary>
    private static AppSettings SwipeOnlySettings()
    {
        var settings = new AppSettings();
        settings.Scroll.Enabled = false;
        settings.Pinch.TwoFinger.Enabled = false;
        settings.Swipe.TwoFingerFastSwipe = true;
        return settings;
    }

    [Theory]
    [InlineData(30, SwipeDirection.Right)]
    [InlineData(-30, SwipeDirection.Left)]
    public void TwoFingerFastSwipe_FiresWhenWindowsOwnsScroll(double dx, SwipeDirection expected)
    {
        var s = new TouchScript(SwipeOnlySettings());
        s.Move([(1, 70, 50, 70 + dx, 50), (2, 70, 70, 70 + dx, 70)], steps: 8);
        s.Frame((1, 70 + dx, 50)); // 実機では2本の指が少しずれて離れる。
        s.Lift();
        var swipe = Assert.Single(s.Sink.Of<Swiped>());
        Assert.Equal(2, swipe.Fingers);
        Assert.Equal(expected, swipe.Direction);

        // スクロールは Windows が出すので、本アプリからは何も出さない。
        Assert.Empty(s.Sink.Of<Scrolled>());
        Assert.Empty(s.Sink.Of<ScrollEnded>());
    }

    [Theory]
    [InlineData(30, 0, 60)] // ゆっくり横へ
    [InlineData(0, 30, 8)]  // 速く縦へ
    [InlineData(8, 0, 4)]   // 距離が足りない
    public void TwoFingerMove_WhenWindowsOwnsScroll_IsNotSwipe(double dx, double dy, int steps)
    {
        var s = new TouchScript(SwipeOnlySettings());
        s.Move([(1, 70, 40, 70 + dx, 40 + dy), (2, 70, 60, 70 + dx, 60 + dy)], steps);
        s.Lift();
        Assert.Empty(s.Sink.Of<Swiped>());
        Assert.Empty(s.Sink.Of<Scrolled>());
    }

    [Fact]
    public void TwoFingerFastSwipe_AddingThirdFinger_IsNotSwipe()
    {
        var s = new TouchScript(SwipeOnlySettings());
        s.Move([(1, 50, 50, 80, 50), (2, 50, 70, 80, 70)], steps: 8);
        s.Frame((1, 80, 50), (2, 80, 70), (3, 95, 60));
        s.Lift();
        Assert.Empty(s.Sink.Of<Swiped>());
    }

    // ---------- 3本指ドラッグ ----------

    [Fact]
    public void ThreeFingerDrag_HoldsButtonMovesAndDropsOnLift()
    {
        var s = new TouchScript();
        s.Move([(1, 50, 60, 70, 60), (2, 65, 60, 85, 60), (3, 80, 60, 100, 60)], steps: 15);
        var down = s.Sink.Of<ButtonChanged>().Single();
        Assert.Equal(MouseButtonKind.Left, down.Button);
        Assert.True(down.IsDown);
        Assert.True(s.Sink.Of<PointerMoved>().Sum(p => p.Dx) > 0);
        Assert.Empty(s.Sink.Of<Swiped>());
        Assert.Contains("3本指ドラッグ", s.Engine.StateName);

        // 1本離した時点でドロップ（既定）。
        s.Frame((1, 70, 60), (2, 85, 60));
        var buttons = s.Sink.Of<ButtonChanged>().ToList();
        Assert.Equal(2, buttons.Count);
        Assert.False(buttons[1].IsDown);
        int moves = s.Sink.Of<PointerMoved>().Count();
        s.Move([(1, 70, 60, 80, 60), (2, 85, 60, 95, 60)], steps: 5);
        s.Lift();
        Assert.Equal(moves, s.Sink.Of<PointerMoved>().Count());
        Assert.Empty(s.Sink.Of<Tapped>());
    }

    [Fact]
    public void ThreeFingerDrag_WithoutDropOnLift_ContinuesUntilAllUp()
    {
        var settings = new AppSettings();
        settings.ThreeFingerDrag.DropWhenFingerLifted = false;
        var s = new TouchScript(settings);
        s.Move([(1, 50, 60, 70, 60), (2, 65, 60, 85, 60), (3, 80, 60, 100, 60)], steps: 15);
        int moves = s.Sink.Of<PointerMoved>().Count();
        s.Move([(1, 70, 60, 90, 60)], steps: 10);
        Assert.Single(s.Sink.Of<ButtonChanged>());
        Assert.True(s.Sink.Of<PointerMoved>().Count() > moves);
        s.Lift();
        var buttons = s.Sink.Of<ButtonChanged>().ToList();
        Assert.Equal(2, buttons.Count);
        Assert.False(buttons[1].IsDown);
    }

    [Fact]
    public void ThreeFingerDrag_DoesNotBlockThreeFingerPinch()
    {
        var s = new TouchScript();
        s.Move([(1, 70, 50, 55, 40), (2, 90, 50, 105, 40), (3, 80, 65, 80, 80)], steps: 20);
        Assert.Single(s.Sink.Of<PinchStarted>());
        Assert.Empty(s.Sink.Of<ButtonChanged>());
    }

    [Fact]
    public void ThreeFingerDrag_ResetReleasesButton()
    {
        var s = new TouchScript();
        s.Move([(1, 50, 60, 70, 60), (2, 65, 60, 85, 60), (3, 80, 60, 100, 60)], steps: 15);
        s.Engine.Reset();
        Assert.False(s.Sink.Of<ButtonChanged>().Last().IsDown);
    }

    [Fact]
    public void FourFingerTap_IsRecognized()
    {
        var s = new TouchScript();
        var pts = Enumerable.Range(1, 4).Select(i => (i, 40.0 + (i * 15), 60.0)).ToArray();
        s.Frame(pts);
        s.Frame(pts);
        s.Lift();
        Assert.Equal(4, Assert.Single(s.Sink.Of<Tapped>()).Fingers);
    }

    // ---------- 安全策 ----------

    [Fact]
    public void StaleFrames_ReleaseHeldButton()
    {
        var s = new TouchScript();
        s.Frame(true, (1, 50, 60));
        s.Wait(2000);
        var b = s.Sink.Of<ButtonChanged>().ToList();
        Assert.Equal(2, b.Count);
        Assert.False(b[1].IsDown);
    }

    [Fact]
    public void Reset_EndsPinchAndReleasesButtons()
    {
        var s = new TouchScript();
        s.Move([(1, 70, 57, 50, 57), (2, 90, 57, 110, 57)], steps: 20);
        s.Engine.Reset();
        Assert.Single(s.Sink.Of<PinchEnded>());
        Assert.Equal(0, s.Engine.FingerCount);
    }

    [Fact]
    public void PalmRejection_IgnoresLargeContacts()
    {
        var settings = new AppSettings();
        settings.PalmRejection.MaxTouchMajor = 30;
        var s = new TouchScript(settings);
        // TouchScript の接触サイズは 40 → すべて手のひら扱い。
        s.Move([(1, 50, 60, 70, 60)], steps: 10);
        s.Lift();
        Assert.Empty(s.Sink.Events);
    }

    [Fact]
    public void BottomEdgeIgnore_FiltersRestingThumb()
    {
        var settings = new AppSettings();
        settings.PalmRejection.IgnoreBottomEdgeMm = 15;
        var s = new TouchScript(settings);
        // 手前端の親指 + 人差し指の移動 → 1本指のポインタ移動として扱われる。
        s.Move([(1, 60, 110, 60, 110), (2, 80, 50, 100, 50)], steps: 10);
        Assert.True(s.Sink.Of<PointerMoved>().Sum(p => p.Dx) > 0);
        Assert.Empty(s.Sink.Of<Scrolled>());
    }
}
