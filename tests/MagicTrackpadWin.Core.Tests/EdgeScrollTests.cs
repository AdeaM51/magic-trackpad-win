using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Gestures;
using MagicTrackpadWin.Core.Input;
using MagicTrackpadWin.Core.Logging;

namespace MagicTrackpadWin.Core.Tests;

/// <summary>
/// 端スクロールの判定。トラックパッドは 160.0×114.9mm（左上が原点）なので、既定の幅 10mm では、右の端は X が 150 以上、下の端は Y が 104.9 以上。
/// </summary>
public class EdgeScrollEngineTests
{
    /// <param name="app">旧方式（本アプリがポインタを動かす）か。既定は PTP 経由（Windows が動かす）。</param>
    private static TouchScript Script(bool right = true, bool bottom = true, bool app = false, Action<AppSettings>? change = null)
    {
        var s = new AppSettings();
        s.EdgeScroll.Right.Enabled = right;
        s.EdgeScroll.Bottom.Enabled = bottom;
        s.Pointer.Enabled = app;
        s.TapClick.TapToDrag = false;
        change?.Invoke(s);
        return new TouchScript(s);
    }

    private static void Slide(TouchScript t, double x0, double y0, double x1, double y1, int id = 0, int steps = 20) =>
        t.Move([(id, x0, y0, x1, y1)], steps);

    private static (double X, double Y) Sum(TouchScript t) => (t.Sink.Of<Scrolled>().Sum(s => s.WheelX), t.Sink.Of<Scrolled>().Sum(s => s.WheelY));

    private static PointerHoldChanged[] Holds(TouchScript t) => [.. t.Sink.Of<PointerHoldChanged>()];

    [Fact]
    public void RightEdge_ScrollsVerticallyOnly()
    {
        var t = Script();
        Slide(t, 155, 30, 158, 70);
        Assert.Equal("端スクロール", t.Engine.StateName);
        Assert.All(t.Sink.Of<Scrolled>(), s => Assert.Equal((ScrollSource.RightEdge, 0.0), (s.Source, s.WheelX)));
        Assert.Equal(40 * GestureEngine.EdgeWheelUnitsPerMm, Sum(t).Y, 6); // 動き始めの分も入る。指を下へ → 内容も下へ（上スクロール）
    }

    [Fact]
    public void BottomEdge_ScrollsHorizontallyOnly()
    {
        var t = Script();
        Slide(t, 40, 110, 100, 108);
        Assert.All(t.Sink.Of<Scrolled>(), s => Assert.Equal((ScrollSource.BottomEdge, 0.0), (s.Source, s.WheelY)));
        Assert.Equal(-60 * GestureEngine.EdgeWheelUnitsPerMm, Sum(t).X, 6); // 指を右へ → 内容も右へ（左スクロール）
    }

    [Fact]
    public void SpeedAndDirection_FollowEdgeSettings()
    {
        var t = Script(change: s =>
        {
            (s.EdgeScroll.Right.Speed, s.EdgeScroll.NaturalScrolling) = (2.0, false);
            (s.Scroll.Speed, s.Scroll.NaturalScrolling) = (5.0, true); // 2本指の設定は使わない
        });
        Slide(t, 155, 30, 155, 70);
        Assert.Equal(-40 * 2 * GestureEngine.EdgeWheelUnitsPerMm, Sum(t).Y, 6);
    }

    [Fact]
    public void KeepsScrolling_AfterLeavingTheEdge()
    {
        var t = Script();
        Slide(t, 155, 30, 155, 50);
        Slide(t, 155, 50, 120, 70);
        Assert.Equal(40 * GestureEngine.EdgeWheelUnitsPerMm, Sum(t).Y, 6);
    }

    // 触れた直後だけななめに見えても（実機の記録にある動き）、そのあと端に沿えばスクロールにする。待っていた間に動いた分も送る。
    [Fact]
    public void DiagonalStart_WaitsForTheDirection()
    {
        var t = Script();
        Slide(t, 155, 30, 156.3, 31.4, steps: 4); // 1.9mm。しきい値（1.5mm）は超えたが、縦は横の 1.2 倍に届かない
        Assert.Equal("端に触れて判定中", t.Engine.StateName);
        Slide(t, 156.3, 31.4, 157, 70);
        Assert.Equal("端スクロール", t.Engine.StateName);
        Assert.Equal(40 * GestureEngine.EdgeWheelUnitsPerMm, Sum(t).Y, 6);
    }

    // 指を下ろす間に、接触の中心が奥へ 3mm ほどずれ、そのあと右へなぞった動き（実機の記録、2026-12-13）。向きが決まるまで待って、スクロールにする。
    [Fact]
    public void LandingShift_IsNotTakenAsLeavingTheEdge()
    {
        var t = Script();
        (double X, double Y)[] path =
        [
            (85.11, 112.77), (85.82, 111.81), (86.45, 111.16), (87.00, 110.64), (87.48, 110.23), (87.95, 109.98),
            (88.47, 109.80), (89.14, 109.66), (89.98, 109.57), (91.81, 109.30), (93.66, 109.18), (95.87, 109.05),
        ];
        foreach (var (x, y) in path)
        {
            t.Frame((0, x, y));
        }

        Assert.Equal("端スクロール", t.Engine.StateName);
        Assert.Equal(-(95.87 - 85.11) * GestureEngine.EdgeWheelUnitsPerMm, Sum(t).X, 6);
        Assert.Equal([new(true)], Holds(t));
    }

    // 指を下ろした直後に、接触の中心が内側へ 2mm ほどずれ、そのあと下へなぞった動き（実機で見た形、2026-12-14）。離れる動きと早合点しない。
    [Fact]
    public void LandingShiftAwayFromTheEdge_IsNotTakenAsLeavingEither()
    {
        var t = Script();
        (double X, double Y)[] path =
        [
            (155.0, 40.8), (153.3, 40.8), (153.0, 40.8), (152.9, 40.9), (152.8, 41.3), (152.8, 41.9),
            (153.0, 42.9), (153.1, 43.6), (153.6, 45.1), (154.0, 46.3), (154.5, 47.4),
        ];
        foreach (var (x, y) in path)
        {
            t.Frame((0, x, y));
        }

        Assert.Equal("端スクロール", t.Engine.StateName);
        Assert.Equal((47.4 - 40.8) * GestureEngine.EdgeWheelUnitsPerMm, Sum(t).Y, 6);
        Assert.Equal([new(true)], Holds(t));
    }

    // 少し内側に触れて、端まで滑らせてからなぞる動き（実機で見た形、2026-12-14）。端へ近づく動きは、離れる動きに数えない。近づいている間は、ポインタを止めたまま待つ。
    [Theory]
    [InlineData(154.4, 49.3, 159.2, 49.5, 159.0, 38.0, 0, 38.0 - 49.3)]
    [InlineData(60.0, 109.0, 60.3, 114.5, 90.0, 114.3, -(90.0 - 60.0), 0)]
    public void SlidingToTheEdgeFirst_IsNotLeaving(double x0, double y0, double x1, double y1, double x2, double y2, double alongX, double alongY)
    {
        var t = Script();
        Slide(t, x0, y0, x1, y1);
        Assert.Equal("端に触れて判定中", t.Engine.StateName);
        Slide(t, x1, y1, x2, y2);
        Assert.Equal("端スクロール", t.Engine.StateName);
        Assert.Equal(alongX * GestureEngine.EdgeWheelUnitsPerMm, Sum(t).X, 6);
        Assert.Equal(alongY * GestureEngine.EdgeWheelUnitsPerMm, Sum(t).Y, 6);
        Assert.Equal([new(true)], Holds(t));
    }

    // はっきり端から離れる動きは、指を下ろすときのずれ（3mm）を超えたら、ポインタに戻す。ななめのままなら、しきい値からさらに 3mm 動くまで待って、大きいほうの向きで決める。
    [Theory]
    [InlineData(153.3, 50.2, "端に触れて判定中")]
    [InlineData(152.1, 50.2, "端に触れて判定中")]
    [InlineData(151.9, 50.2, "ポインタ移動")]
    [InlineData(153.7, 48.8, "端に触れて判定中")]
    [InlineData(151.9, 47.2, "端に触れて判定中")]
    [InlineData(151.6, 46.9, "ポインタ移動")]
    [InlineData(151.9, 46.6, "端スクロール")]
    public void DiagonalMove_IsDecidedAfterAnotherThreeMillimeters(double x1, double y1, string state)
    {
        var t = Script();
        Slide(t, 155, 50, x1, y1);
        Assert.Equal(state, t.Engine.StateName);
    }

    // 中央から端へ動かしたときは、ふつうのポインタ移動のまま。端を無視していて、指が途中で消えたように見えるときも同じ。
    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void FromCenterToEdge_NeverScrolls(double ignoreMm)
    {
        var t = Script(change: s => (s.PalmRejection.IgnoreSideEdgeMm, s.PalmRejection.IgnoreBottomEdgeMm) = (ignoreMm, ignoreMm));
        Slide(t, 100, 50, 157, 50);
        Slide(t, 157, 50, 157, 112);
        Slide(t, 157, 112, 60, 112);
        t.Lift();
        t.Wait(300);
        Assert.Empty(t.Sink.Of<Scrolled>());
        Assert.Empty(Holds(t));
    }

    [Fact]
    public void FromEdgeToCenter_BecomesPointerMove()
    {
        var t = Script(app: true);
        Slide(t, 155, 50, 100, 52);
        Assert.Equal("ポインタ移動", t.Engine.StateName);
        Assert.Empty(t.Sink.Of<Scrolled>());
        Assert.NotEmpty(t.Sink.Of<PointerMoved>());
    }

    // 右下の角は両方の端にあたるので、動いた向きで決まる。
    [Theory]
    [InlineData(155, 70, ScrollSource.RightEdge)]
    [InlineData(110, 110, ScrollSource.BottomEdge)]
    [InlineData(159, 110, ScrollSource.BottomEdge)] // 右へ動けば下端、下へ動けば右端。どちらも、もう一方の端へ近づくだけの動きとは見ない
    [InlineData(155, 114, ScrollSource.RightEdge)]
    public void Corner_IsDecidedByDirection(double x1, double y1, ScrollSource expected)
    {
        var t = Script();
        Slide(t, 155, 110, x1, y1);
        Assert.NotEmpty(t.Sink.Of<Scrolled>());
        Assert.All(t.Sink.Of<Scrolled>(), s => Assert.Equal(expected, s.Source));
    }

    // 片方だけ使うとき、もう片方の端はふつうの場所と同じ。ななめの動きも、どちらでもない。
    [Theory]
    [InlineData(false, true, 155, 30, 155, 70)]
    [InlineData(true, false, 40, 110, 100, 110)]
    [InlineData(true, true, 155, 30, 140, 45)]
    public void OtherwiseStaysPointer(bool right, bool bottom, double x0, double y0, double x1, double y1)
    {
        var t = Script(right, bottom);
        Slide(t, x0, y0, x1, y1);
        Assert.Empty(t.Sink.Of<Scrolled>());
        Assert.Equal("ポインタ移動", t.Engine.StateName);
    }

    [Fact]
    public void Off_ChangesNothing()
    {
        var t = Script(right: false, bottom: false);
        Slide(t, 155, 30, 155, 70);
        t.Lift();
        Slide(t, 40, 110, 100, 110);
        t.Lift();
        t.Wait(300);
        Assert.Empty(t.Sink.Events);
    }

    // なぞっている途中で力が入って押し込んでも、スクロールを続け、ポインタも止めたままにする（放すと、押したまま動いてドラッグになる）。
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PressWhileScrolling_KeepsScrolling(bool app)
    {
        var t = Script(app: app);
        Slide(t, 155, 30, 155, 60);
        t.Sink.Events.Clear();
        t.Move([(0, 155, 60, 155, 75)], 10, button: true);
        Assert.Equal("端スクロール", t.Engine.StateName);
        Slide(t, 155, 75, 155, 90);
        Assert.Equal("端スクロール", t.Engine.StateName);
        Assert.Equal([new(MouseButtonKind.Left, true), new(MouseButtonKind.Left, false)], t.Sink.Of<ButtonChanged>());
        Assert.Equal(30 * GestureEngine.EdgeWheelUnitsPerMm, Sum(t).Y, 6);
        Assert.DoesNotContain(t.Sink.Events, e => e is ScrollEnded or PointerHoldChanged or PointerMoved);
    }

    // 押したまま指を離したり、2本目の指が触れたりしても、スクロールは1回だけ終わり、ボタンは押したままにならない。
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PressWhileScrolling_EndsCleanly(bool second)
    {
        var t = Script(change: s => s.EdgeScroll.Inertia = false);
        Slide(t, 155, 30, 155, 60);
        t.Frame(true, (0, 155, 60));
        if (second)
        {
            t.Frame(true, (0, 155, 60), (1, 120, 60));
            Assert.Equal("ドラッグ", t.Engine.StateName);
        }

        t.Lift();
        Assert.Equal([new(false)], t.Sink.Of<ScrollEnded>());
        Assert.Equal([new(MouseButtonKind.Left, true), new(MouseButtonKind.Left, false)], t.Sink.Of<ButtonChanged>());
        Assert.Equal([new(true), new(false, !second)], Holds(t));
        Assert.Equal("待機", t.Engine.StateName);
    }

    // 先に押し込んでから動かしたときは、端でもふつうのドラッグ。
    [Fact]
    public void PressBeforeSliding_IsDrag()
    {
        var t = Script();
        t.Frame((0, 155, 30));
        t.Move([(0, 155, 30, 155, 70)], 20, button: true);
        Assert.Equal("ドラッグ", t.Engine.StateName);
        Assert.Empty(t.Sink.Of<Scrolled>());
        Assert.Equal([new(true), new(false)], Holds(t));
    }

    [Fact]
    public void SecondFinger_EndsScroll()
    {
        var t = Script();
        Slide(t, 155, 30, 155, 60);
        t.Sink.Events.Clear();
        t.Frame((0, 155, 60), (1, 120, 60));
        Assert.Equal([new ScrollEnded(false), new PointerHoldChanged(false)], t.Sink.Events);
        Assert.Equal("2本指・判定中", t.Engine.StateName);
    }

    [Fact]
    public void TwoFingersFromTheEdge_AreTwoFingerScroll()
    {
        var t = Script();
        t.Frame((0, 155, 30));
        t.Move([(0, 155, 30, 155, 60), (1, 135, 30, 135, 60)], 20);
        Assert.NotEmpty(t.Sink.Of<Scrolled>());
        Assert.All(t.Sink.Of<Scrolled>(), s => Assert.Equal(ScrollSource.TwoFingers, s.Source));
    }

    // 指が1本のまま、別の指に入れ替わったとき。前の指の続きにはしない。
    [Fact]
    public void FingerSwap_IsTreatedAsLifted()
    {
        var t = Script();
        Slide(t, 155, 30, 155, 60);
        double before = Sum(t).Y;
        Slide(t, 80, 20, 80, 60, id: 1);
        Assert.Equal(before, Sum(t).Y);
        Assert.Equal(new ScrollEnded(false), t.Sink.Of<ScrollEnded>().Last());
        Assert.Equal("ポインタ移動", t.Engine.StateName);

        // 入れ替わった指も端にあれば、その指で新しく始める（2本の指の位置の差は、スクロールにしない）。
        var edge = Script();
        Slide(edge, 155, 30, 155, 60);
        Slide(edge, 155, 100, 155, 80, id: 1);
        Assert.Equal((30 - 20) * GestureEngine.EdgeWheelUnitsPerMm, Sum(edge).Y, 6);
    }

    // 「端を無視」の範囲でも、1本指でなぞればスクロールになる。タップと、端に沿わない動きは、無視したまま。
    [Fact]
    public void IgnoredEdge_OnlySlidesAreUsed()
    {
        static TouchScript Ignoring() => Script(app: true, change: s => s.PalmRejection.IgnoreSideEdgeMm = 10);
        var slide = Ignoring();
        Slide(slide, 157, 30, 157, 70);
        Assert.Equal(40 * GestureEngine.EdgeWheelUnitsPerMm, Sum(slide).Y, 6);

        var tap = Ignoring();
        tap.Frame((0, 157, 50));
        tap.Frame((0, 157, 50));
        tap.Lift();
        tap.Wait(500);
        Assert.Empty(tap.Sink.Events);

        var across = Ignoring();
        Slide(across, 157, 50, 151, 50);
        across.Lift();
        across.Wait(500);
        Assert.Empty(across.Sink.Events);
        Assert.Equal(0, across.Engine.FingerCount);

        // 無視しない設定なら、端のタップもふつうのタップになる。
        var normal = Script(app: true);
        normal.Frame((0, 157, 50));
        normal.Lift();
        normal.Wait(500);
        Assert.Equal([new Tapped(1)], normal.Sink.Events);
    }

    // 端に親指を置いたまま（無視したまま）、ほかの指でポインタを動かせること。
    [Fact]
    public void IgnoredEdge_RestingFingerDoesNotCount()
    {
        var t = Script(app: true, change: s => s.PalmRejection.IgnoreBottomEdgeMm = 10);
        t.Frame((0, 80, 110));
        t.Frame((0, 80, 110));
        t.Move([(0, 80, 110, 80, 110), (1, 60, 40, 90, 60)], 10);
        Assert.Equal(1, t.Engine.FingerCount);
        Assert.Equal("ポインタ移動", t.Engine.StateName);
        Assert.NotEmpty(t.Sink.Of<PointerMoved>());
        Assert.Empty(t.Sink.Of<Scrolled>());
    }

    [Fact]
    public void Palm_IsIgnoredAtTheEdgeToo()
    {
        var t = Script(change: s => s.PalmRejection.MaxTouchMajor = 40); // 試験の指の大きさは 40
        Slide(t, 155, 30, 155, 70);
        Assert.Empty(t.Sink.Events);
    }

    // Windows の「タップしてドラッグ」と重ならないよう、タップの直後だけは端スクロールを始めない。
    [Theory]
    [InlineData(50, false)]
    [InlineData(400, true)]
    public void RightAfterTap_DoesNotStart(double waitMs, bool scrolls)
    {
        var t = Script();
        t.Frame((0, 80, 50));
        t.Lift();
        t.Wait(waitMs);
        Slide(t, 155, 30, 155, 70);
        Assert.Equal(scrolls, t.Sink.Of<Scrolled>().Any());
    }

    // 「タップしてドラッグ」を Windows も本アプリも使っていなければ、重ならないので、タップの直後でも始める（端に軽く触れて、すぐなぞり直したとき）。
    [Theory]
    [InlineData(1, false, false)] // Windows が使っている
    [InlineData(0, true, false)] // 本アプリが使っている
    [InlineData(0, false, true)] // どちらも使っていない
    public void RightAfterTap_StartsWhenNobodyUsesTapDrag(int windowsTapDrag, bool appTapDrag, bool scrolls)
    {
        var s = new AppSettings();
        s.EdgeScroll.Right.Enabled = true;
        s.TapClick.TapToDrag = appTapDrag;
        var windows = new WindowsTouchpadState(new Dictionary<string, int> { [@"Status\Enabled"] = 1, ["TapAndDrag"] = windowsTapDrag });
        var t = new TouchScript(GestureCoordination.Apply(s, precisionTouchpad: true, windows));
        t.Frame((0, 155, 50));
        t.Lift();
        t.Wait(50);
        Slide(t, 155, 30, 155, 70);
        Assert.Equal(scrolls, t.Sink.Of<Scrolled>().Any());
    }

    [Fact]
    public void Inertia_KeepsAxisAndSpeedOfTheEdge()
    {
        static double Glide(double speed)
        {
            var t = Script(change: s => s.EdgeScroll.Right.Speed = speed);
            Slide(t, 155, 30, 157, 70);
            t.Sink.Events.Clear();
            t.Lift();
            Assert.Equal([new ScrollEnded(true), new PointerHoldChanged(false, Linger: true)], t.Sink.Events);
            t.Wait(100);
            Assert.All(t.Sink.Of<Scrolled>(), s => Assert.Equal((true, ScrollSource.RightEdge, 0.0), (s.IsInertia, s.Source, s.WheelX)));
            double sum = Sum(t).Y;

            // 触れたら止まる。
            t.Frame((1, 80, 50));
            int count = t.Sink.Of<Scrolled>().Count();
            t.Wait(50);
            Assert.Equal(count, t.Sink.Of<Scrolled>().Count());
            return sum;
        }

        double one = Glide(1);
        Assert.True(one > 0);
        Assert.Equal(one * 2, Glide(2), 6);
    }

    [Fact]
    public void Inertia_CanBeTurnedOff()
    {
        var t = Script(change: s => s.EdgeScroll.Inertia = false);
        Slide(t, 155, 30, 155, 70);
        t.Lift();
        Assert.Equal(new ScrollEnded(false), t.Sink.Of<ScrollEnded>().Single());
    }

    // ポインタは、端に触れたらすぐ止める（Windows が動かし始める前に）。終わり方がどれでも、必ず放す。
    [Fact]
    public void Hold_StartsAtTouch_AndAlwaysEnds()
    {
        static TouchScript Held(bool scrolling = true)
        {
            var t = Script();
            t.Frame((0, 155, 30));
            Assert.Equal([new PointerHoldChanged(true)], Holds(t));
            if (scrolling)
            {
                Slide(t, 155, 30, 155, 60);
                Assert.Single(Holds(t));
            }

            return t;
        }

        static void EndsWith(TouchScript t, bool linger) => Assert.Equal([new(true), new(false, linger)], Holds(t));

        var lift = Held();
        lift.Lift();
        EndsWith(lift, linger: true); // 離した直後に遅れて届く移動も捨てる

        var press = Held(scrolling: false);
        press.Frame(true, (0, 155, 30));
        EndsWith(press, linger: false);

        var second = Held();
        second.Frame((0, 155, 60), (1, 120, 60));
        EndsWith(second, linger: false);

        var pointer = Held(scrolling: false);
        Slide(pointer, 155, 30, 130, 30);
        EndsWith(pointer, linger: false);

        var reset = Held();
        reset.Engine.Reset();
        EndsWith(reset, linger: false);

        var silent = Held(); // 指を離した知らせが届かなかったとき
        silent.Wait(silent.Settings.Connection.StaleFrameTimeoutMs + 50);
        EndsWith(silent, linger: true);
    }

    // 端に置いたままの指では、0.5秒で放す（ほかのマウスまで止めないため）。動き始めたら、また止める。
    [Fact]
    public void Hold_IsReleasedForRestingFinger()
    {
        var t = Script();
        Slide(t, 155, 30, 155.1, 30.1, steps: 30);
        Assert.Equal([new(true)], Holds(t));
        Slide(t, 155.1, 30.1, 155, 30, steps: 30);
        Assert.Equal([new(true), new(false)], Holds(t));
        t.Frame((0, 155, 31));
        Assert.Equal([new(true), new(false), new(true)], Holds(t));
    }

    [Fact]
    public void Hold_IsNotNeeded_WhenAppMovesPointer()
    {
        var t = Script(app: true);
        Slide(t, 155, 30, 155, 70);
        t.Lift();
        Assert.Empty(Holds(t));
    }

    // ---- オートスクロール（離すまで進み続ける） ----

    private static TouchScript Auto(Action<AppSettings>? change = null) => Script(change: s =>
    {
        (s.EdgeScroll.Right.Motion, s.EdgeScroll.Bottom.Motion) = (EdgeScrollMotion.Auto, EdgeScrollMotion.Auto);
        change?.Invoke(s);
    });

    /// <summary>右端で、触れた場所から 12mm 下へ動かして止めたところ。速さは1秒に 720（下へ進むので、ホイールは負）。</summary>
    private static TouchScript Held(Action<AppSettings>? change = null)
    {
        var t = Auto(change);
        Slide(t, 155, 30, 155, 42);
        t.Sink.Events.Clear();
        return t;
    }

    // 速さは、触れた場所からの距離で決まる。2mm までは遊び。遠くでは頭打ち。
    [Theory]
    [InlineData(1.9, 1, 0)]
    [InlineData(-2, 1, 0)]
    [InlineData(5, 1, 64.8)]
    [InlineData(12, 1, 720)]
    [InlineData(-12, 1, -720)]
    [InlineData(12, 2, 1440)]
    [InlineData(32, 1, 6480)]
    [InlineData(60, 1, 9600)]
    [InlineData(-60, 5, -9600)]
    public void Auto_IsFasterFartherFromTheStart(double offsetMm, double speed, double perSec) =>
        Assert.Equal(perSec, GestureEngine.AutoScrollPerSec(offsetMm, speed), 6);

    // 進む量は時間だけで決まり、フレームで進めても、定期処理で進めても、交互に進めても同じ。
    [Fact]
    public void Auto_MovesWithTime_HoweverItIsDriven()
    {
        static double PerSec(Action<TouchScript> drive)
        {
            var t = Held();
            double start = t.Now;
            drive(t);
            Assert.All(t.Sink.Of<Scrolled>(), s => Assert.True(s.WheelY < 0)); // 一瞬でも逆へ動かさない
            return Sum(t).Y / (t.Now - start) * 1000;
        }

        Assert.Equal(-720, PerSec(t => Slide(t, 155, 42, 155, 42)), 6);
        Assert.Equal(-720, PerSec(t => t.Wait(80)), 6);
        Assert.Equal(-720, PerSec(t =>
        {
            for (int i = 0; i < 20; i++)
            {
                t.Wait(8);
                t.Frame((0, 155, 42));
            }
        }), 6);

        // フレームの時刻が、先に済んだ定期処理より少し前になることがある。その分を2回進めたり、戻したりしない。
        Assert.Equal(-720, PerSec(t =>
        {
            for (int i = 0; i < 20; i++)
            {
                t.Engine.Tick(t.Now + TouchScript.FrameMs + 2);
                t.Frame((0, 155, 42));
            }

            t.Wait(8);
        }), 6);
    }

    // 指を動かした側へ進む（マウスのオートスクロールと同じ）。ナチュラルスクロールの設定では変わらない。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Auto_GoesTowardTheFinger(bool natural)
    {
        var right = Auto(s => s.EdgeScroll.NaturalScrolling = natural);
        Slide(right, 155, 30, 157, 50);
        Assert.NotEmpty(right.Sink.Of<Scrolled>());
        Assert.All(right.Sink.Of<Scrolled>(), s => Assert.Equal((ScrollSource.RightEdge, 0.0, true, false), (s.Source, s.WheelX, s.WheelY < 0, s.IsInertia))); // 下へ

        var bottom = Auto(s => s.EdgeScroll.NaturalScrolling = natural);
        Slide(bottom, 40, 110, 60, 108);
        Assert.NotEmpty(bottom.Sink.Of<Scrolled>());
        Assert.All(bottom.Sink.Of<Scrolled>(), s => Assert.Equal((ScrollSource.BottomEdge, 0.0, true, false), (s.Source, s.WheelY, s.WheelX > 0, s.IsInertia))); // 右へ
    }

    // 触れた場所に戻すと止まり（指は離さない）、反対側へ動かすと逆へ進む。
    [Fact]
    public void Auto_StopsAtTheStart_AndReversesBeyondIt()
    {
        var t = Held();
        Slide(t, 155, 42, 155, 31.5);
        t.Sink.Events.Clear();
        Slide(t, 155, 31.5, 155, 28.5);
        Assert.Equal("端スクロール", t.Engine.StateName);
        Assert.Empty(t.Sink.Events);

        Slide(t, 155, 28.5, 155, 18);
        Assert.NotEmpty(t.Sink.Of<Scrolled>());
        Assert.All(t.Sink.Of<Scrolled>(), s => Assert.True(s.WheelY > 0));
    }

    // 始まるまでに動いた分は送らない。離したときは、その場で止まる（勢いを付けて離しても流れない）。
    [Fact]
    public void Auto_HasNoCatchUpAndNoInertia()
    {
        var t = Auto();
        t.Frame((0, 155, 30));
        t.Frame((0, 155, 42));
        Assert.Equal("端スクロール", t.Engine.StateName);
        Assert.Equal([new PointerHoldChanged(true)], t.Sink.Events);

        Slide(t, 155, 42, 155, 70);
        t.Sink.Events.Clear();
        t.Lift();
        t.Wait(300);
        Assert.Equal([new ScrollEnded(false), new PointerHoldChanged(false, Linger: true)], t.Sink.Events);
        Assert.Equal("待機", t.Engine.StateName);
    }

    [Fact]
    public void Auto_SecondFingerStopsIt()
    {
        var t = Held();
        t.Frame((0, 155, 42), (1, 120, 60));
        t.Wait(80);
        Assert.Equal([new ScrollEnded(false), new PointerHoldChanged(false)], t.Sink.Events);
    }

    // 指を止めたままでも、途中で押し込んでも、進み続けて、ポインタは止めたままにする。
    [Fact]
    public void Auto_KeepsGoingAndHoldingThePointer()
    {
        var t = Held();
        Slide(t, 155, 42, 155, 42, steps: 300); // 3秒あまり
        t.Move([(0, 155, 42, 155, 42)], 20, button: true);
        Slide(t, 155, 42, 155, 42);
        Assert.Equal("端スクロール", t.Engine.StateName);
        Assert.DoesNotContain(t.Sink.Events, e => e is ScrollEnded or PointerHoldChanged);
        Assert.Equal(-720 * (301 + 21 + 21) * TouchScript.FrameMs / 1000, Sum(t).Y, 6);
    }

    // 指の位置が届かなくなったら、0.1秒で止める（離した知らせが失われても、進み続けないように）。また届いたら続けるが、空いた時間の分をまとめて送らない。
    [Fact]
    public void Auto_PausesWhenPositionsStopArriving()
    {
        var t = Held();
        t.Wait(1000);
        Assert.Equal(-720 * 0.096, Sum(t).Y, 6); // 8ミリ秒ごとの定期処理のうち、100ミリ秒以内の12回分
        Assert.Equal("端スクロール", t.Engine.StateName);

        t.Sink.Events.Clear();
        t.Frame((0, 155, 42));
        Assert.Equal(-720 * 0.05, Sum(t).Y, 6);
    }

    // 動き方は端ごとに選べる。途中で設定を変えても、いまなぞっている分の動き方は変わらない。
    [Fact]
    public void Auto_IsChosenPerEdge_AndFixedWhileTouching()
    {
        static TouchScript RightOnly() => Auto(s => s.EdgeScroll.Bottom.Motion = EdgeScrollMotion.Follow);
        var bottom = RightOnly();
        Slide(bottom, 40, 110, 100, 108);
        Assert.Equal(-60 * GestureEngine.EdgeWheelUnitsPerMm, Sum(bottom).X, 6);

        var right = RightOnly();
        Slide(right, 155, 30, 155, 42);
        var changed = right.Settings.Clone();
        changed.EdgeScroll.Right.Motion = EdgeScrollMotion.Follow;
        right.Engine.UpdateSettings(changed);
        right.Sink.Events.Clear();
        Slide(right, 155, 42, 155, 42);
        Assert.Equal(-720 * 21 * TouchScript.FrameMs / 1000, Sum(right).Y, 6);
    }
}

/// <summary>端スクロールの受け持ち・調整欄・履歴の文言・送り方。</summary>
public class EdgeScrollIntegrationTests
{
    private static WindowsTouchpadState Windows(int? mode)
    {
        var values = new Dictionary<string, int> { [@"Status\Enabled"] = 1, ["PanEnabled"] = 1 };
        if (mode is { } value)
        {
            values[WindowsTouchpadState.SingleFingerPanMode] = value;
        }

        return new WindowsTouchpadState(values);
    }

    private static AppSettings BothOn()
    {
        var s = new AppSettings();
        (s.EdgeScroll.Right.Enabled, s.EdgeScroll.Bottom.Enabled) = (true, true);
        return s;
    }

    [Theory]
    [InlineData(null, GestureOwner.App)] // この設定がない Windows
    [InlineData(0, GestureOwner.App)] // 無効
    [InlineData(1, GestureOwner.App)] // 左側
    [InlineData(2, GestureOwner.Windows)] // 右側
    public void RightEdge_IsWindowsOnlyWhenItUsesTheRightSide(int? mode, GestureOwner expected)
    {
        var windows = Windows(mode);
        Assert.Equal(expected, GestureCatalog.Owner(GestureKind.RightEdgeScroll, true, windows));
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.BottomEdgeScroll, true, windows));
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.RightEdgeScroll, false, windows)); // 旧方式

        var effective = GestureCoordination.Apply(BothOn(), true, windows);
        Assert.Equal((expected == GestureOwner.App, true), (effective.EdgeScroll.Right.Enabled, effective.EdgeScroll.Bottom.Enabled));
    }

    [Fact]
    public void RightEdge_IsApp_WhenWindowsSettingsAreUnreadableOrOff()
    {
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.RightEdgeScroll, true, new WindowsTouchpadState(null)));
        var off = new WindowsTouchpadState(new Dictionary<string, int> { [@"Status\Enabled"] = 0, [WindowsTouchpadState.SingleFingerPanMode] = 2 });
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.RightEdgeScroll, true, off));
    }

    [Fact]
    public void Texts_DescribeBothEdges()
    {
        var s = new AppSettings();
        Assert.Equal("動作なし", GestureCatalog.Summary(GestureKind.RightEdgeScroll, s)); // 既定はオフ
        s = BothOn();
        s.EdgeScroll.Bottom.Speed = 1.5;
        Assert.Equal("縦スクロール（速さ 1.0）", GestureCatalog.Summary(GestureKind.RightEdgeScroll, s));
        Assert.Equal("横スクロール（速さ 1.5）", GestureCatalog.Summary(GestureKind.BottomEdgeScroll, s));
        s.EdgeScroll.Bottom.Motion = EdgeScrollMotion.Auto;
        Assert.Equal("オートスクロール（速さ 1.5）", GestureCatalog.Summary(GestureKind.BottomEdgeScroll, s));
        Assert.EndsWith("「スクロールとズーム > シングルフィンガー スクロール」を「右側」以外にすると、ここで変えられます。", GestureCatalog.WindowsNote(GestureKind.RightEdgeScroll, Windows(2)));
    }

    [Fact]
    public void Tuning_ShowsOnlyTheEdgesInUse()
    {
        static string[] Titles(AppSettings s) =>
            [.. GestureTuning.For([GestureKind.RightEdgeScroll, GestureKind.BottomEdgeScroll], s).Select(g => $"{g.Title}: {string.Join("、", g.Items.Select(i => i.Field.Label))}")];
        const string Common = "端スクロール（共通）: ナチュラルスクロール、慣性スクロール、開始しきい値";
        var s = new AppSettings();
        Assert.Empty(Titles(s));
        s.EdgeScroll.Bottom.Enabled = true;
        Assert.Equal(["下端で横スクロール: 端の幅", Common], Titles(s));
        s.EdgeScroll.Right.Enabled = true;
        Assert.Equal(["右端で縦スクロール: 端の幅", "下端で横スクロール: 端の幅", Common], Titles(s));

        // 向きと慣性は、なぞった分だけ動く端が残っている間だけ出す。
        s.EdgeScroll.Right.Motion = EdgeScrollMotion.Auto;
        Assert.Equal(Common, Titles(s)[^1]);
        s.EdgeScroll.Bottom.Enabled = false;
        Assert.Equal(["右端で縦スクロール: 端の幅", "端スクロール（共通）: 開始しきい値"], Titles(s));
    }

    [Fact]
    public void Motion_IsSavedPerEdge_AndOldFilesKeepFollowing()
    {
        var s = BothOn();
        s.EdgeScroll.Right.Motion = EdgeScrollMotion.Auto;
        string json = SettingsSerializer.Serialize(s);
        Assert.Contains("\"Motion\": \"Auto\"", json);
        var back = SettingsSerializer.Deserialize(json);
        Assert.Equal((EdgeScrollMotion.Auto, EdgeScrollMotion.Follow), (back.EdgeScroll.Right.Motion, back.EdgeScroll.Bottom.Motion));

        var old = SettingsSerializer.Deserialize("""{ "SchemaVersion": 3, "EdgeScroll": { "Right": { "Enabled": true, "Speed": 1.5, "WidthMm": 10 } } }""");
        Assert.Equal((true, 1.5, EdgeScrollMotion.Follow), (old.EdgeScroll.Right.Enabled, old.EdgeScroll.Right.Speed, old.EdgeScroll.Right.Motion));
    }

    [Fact]
    public void Narrator_NamesTheEdge()
    {
        var narrator = new GestureNarrator();
        Assert.Equal(new GestureNote("右端で縦スクロール", null), narrator.Describe(new Scrolled(0, 40, false, ScrollSource.RightEdge)));
        Assert.Null(narrator.Describe(new Scrolled(0, 40, false, ScrollSource.RightEdge)));
        Assert.Null(narrator.Describe(new PointerHoldChanged(true)));
        Assert.Equal("右端で縦スクロール", narrator.Describe(new ScrollEnded(true))?.History);
        Assert.Null(narrator.Describe(new ScrollEnded(false)));
        Assert.Equal("下端で横スクロール", narrator.Describe(new Scrolled(40, 0, false, ScrollSource.BottomEdge))?.Name);
    }

    private sealed class FakeHold : IPointerHold
    {
        public List<string> Calls { get; } = new();

        public void Hold() => Calls.Add("hold");

        public void Release(bool linger) => Calls.Add(linger ? "linger" : "release");
    }

    private static (ActionRouter Router, FakeInjector Injector, FakeTouchScroll Touch, FakeHold Hold) Create(string? process)
    {
        var (injector, touch, hold) = (new FakeInjector(), new FakeTouchScroll(), new FakeHold());
        var router = new ActionRouter(
            injector, new ZoomBackendProvider([]), new FakeForeground(), new FixedPointerOwnership(false), new AppSettings(), () => 0, NullLog.Instance, touch, new FakeCursorProcess { Name = process }, hold);
        return (router, injector, touch, hold);
    }

    // 合成タッチの間はカーソルが消えるので、端スクロールは、どのアプリでもホイールで送る。
    [Fact]
    public void Router_NeverUsesTouch()
    {
        var (router, injector, touch, _) = Create("StartMenuExperienceHost");
        router.OnGesture(new Scrolled(0, 60, false, ScrollSource.RightEdge));
        router.OnGesture(new ScrollEnded(false));
        Assert.Empty(touch.Calls);
        Assert.Equal(60, injector.TotalWheel);

        router.OnGesture(new Scrolled(0, 60, false)); // 次の2本指スクロールは、これまでどおり
        Assert.Equal(["begin", "update"], touch.Calls);
    }

    // ゆっくりのオートスクロールは、1回に送る量が1に満たない。捨てずにためて送る。
    [Fact]
    public void Router_KeepsTheFractionsOfSlowAutoScroll()
    {
        var s = BothOn();
        s.EdgeScroll.Right.Motion = EdgeScrollMotion.Auto;
        s.Pointer.Enabled = false;
        var t = new TouchScript(s);
        t.Move([(0, 155, 30, 155, 35)], 20);
        t.Move([(0, 155, 35, 155, 35)], 180);
        Assert.All(t.Sink.Of<Scrolled>(), e => Assert.InRange(e.WheelY, -1, 0));

        var (router, injector, _, _) = Create(null);
        foreach (var e in t.Sink.Events)
        {
            router.OnGesture(e);
        }

        Assert.Equal((int)t.Sink.Of<Scrolled>().Sum(e => e.WheelY), injector.TotalWheel);
        Assert.InRange(injector.TotalWheel, -140, -125); // 5mm で約2秒
    }

    [Fact]
    public void Router_ExtendsHoldUntilReleased()
    {
        var (router, _, _, hold) = Create(null);
        Assert.False(router.NeedsTick);
        router.Tick(0);
        Assert.Empty(hold.Calls);

        router.OnGesture(new PointerHoldChanged(true));
        Assert.True(router.NeedsTick);
        router.Tick(8);
        router.OnGesture(new PointerHoldChanged(false, Linger: true));
        router.Tick(16);
        Assert.False(router.NeedsTick);
        Assert.Equal(["hold", "hold", "linger"], hold.Calls);

        router.ReleaseAll(); // もう放しているので、何もしない
        router.OnGesture(new PointerHoldChanged(true));
        router.ReleaseAll(); // 一時停止・切断のとき
        Assert.Equal(["hold", "hold", "linger", "hold", "release"], hold.Calls);
        Assert.False(router.NeedsTick);
    }

    [Fact]
    public void Lease_ExpiresByItself()
    {
        var lease = new PointerHoldLease();
        Assert.False(lease.IsActive(0));
        lease.Hold(1000);
        Assert.True(lease.IsActive(1000 + PointerHoldLease.LeaseMs - 1));
        Assert.False(lease.IsActive(1000 + PointerHoldLease.LeaseMs));

        lease.Release(1100, linger: true);
        Assert.True(lease.IsActive(1100 + PointerHoldLease.LingerMs - 1));
        Assert.False(lease.IsActive(1100 + PointerHoldLease.LingerMs));

        lease.Hold(2000);
        lease.Release(2010, linger: false);
        Assert.False(lease.IsActive(2010));
        lease.Release(5000, linger: true); // 止めていないときは、止め直さない
        Assert.False(lease.IsActive(5001));
    }

    // ほかのマウスが動いたら、その接触の間は止めない。次の接触では、また止める。
    [Fact]
    public void Lease_YieldsToOtherMouseUntilReleased()
    {
        var lease = new PointerHoldLease();
        Assert.False(lease.Yield(0)); // 止めていなければ、何もしない
        lease.Hold(100);
        Assert.True(lease.Yield(110));
        lease.Hold(118); // 期限の延長
        Assert.False(lease.IsActive(118));
        lease.Release(200, linger: true);
        Assert.False(lease.IsActive(201));

        lease.Hold(300);
        Assert.True(lease.IsActive(301));
        lease.Release(310, linger: true);
        Assert.True(lease.Yield(320)); // 離したあとの余分な間にほかのマウスが動いても、
        lease.Hold(400); // 次の接触には影響しない
        Assert.True(lease.IsActive(401));
    }
}
