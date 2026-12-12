using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Gestures;
using MagicTrackpadWin.Core.Logging;

namespace MagicTrackpadWin.Core.Tests;

public class ZoomMathTests
{
    [Fact]
    public void Accumulator_DoublingProducesConfiguredSteps()
    {
        var acc = new ZoomStepAccumulator(stepsPerDoubling: 4, maxStepsPerSecond: 1000, maxBacklogSteps: 10);
        acc.Add(Math.Log(2));
        int total = 0;
        double now = 0;
        for (int i = 0; i < 10; i++)
        {
            total += acc.Drain(now += 10);
        }

        Assert.Equal(4, total);
    }

    [Fact]
    public void Accumulator_ZoomOutGivesNegativeSteps()
    {
        var acc = new ZoomStepAccumulator(2, 1000, 10);
        acc.Add(-Math.Log(4));
        int total = 0;
        double now = 0;
        for (int i = 0; i < 10; i++)
        {
            total += acc.Drain(now += 10);
        }

        Assert.Equal(-4, total);
    }

    [Fact]
    public void Accumulator_RateLimitsSteps()
    {
        var acc = new ZoomStepAccumulator(stepsPerDoubling: 10, maxStepsPerSecond: 10, maxBacklogSteps: 10);
        acc.Add(Math.Log(2));
        int total = 0;
        for (double t = 0; t < 500; t += 5)
        {
            total += acc.Drain(t);
        }

        // 0.5 秒で最大 5 回まで。
        Assert.InRange(total, 4, 5);
    }

    [Fact]
    public void Accumulator_SmallDeltasCarryOver()
    {
        var acc = new ZoomStepAccumulator(4, 1000, 10);
        int total = 0;
        double now = 0;
        for (int i = 0; i < 100; i++)
        {
            acc.Add(Math.Log(2) / 100);
            total += acc.Drain(now += 10);
        }

        Assert.Equal(4, total);
    }

    [Fact]
    public void Accumulator_BacklogIsCapped()
    {
        var acc = new ZoomStepAccumulator(10, 1, maxBacklogSteps: 3);
        acc.Add(Math.Log(16));
        Assert.Equal(3, acc.Accumulated, 6);
    }

    [Fact]
    public void Fractional_QuantizedOnlyEmitsMultiples()
    {
        var f = new FractionalAccumulator();
        Assert.Equal(0, f.AddQuantized(100, 120));
        Assert.Equal(120, f.AddQuantized(30, 120));
        Assert.Equal(0, f.AddQuantized(-20, 120));
        Assert.Equal(-120, f.AddQuantized(-130, 120));
    }

    [Fact]
    public void Fractional_KeepsRemainder()
    {
        var f = new FractionalAccumulator();
        int sum = 0;
        for (int i = 0; i < 10; i++)
        {
            sum += f.Add(0.35);
        }

        Assert.Equal(3, sum);
    }

    [Fact]
    public void Magnifier_ZoomKeepsCursorPointFixed()
    {
        var m = new MagnifierViewModel(0, 0, 1920, 1080);
        m.ZoomAt(960, 540, Math.Log(2), 8);
        Assert.Equal(2, m.Level, 6);
        Assert.Equal(480, m.OffsetX, 6);
        Assert.Equal(270, m.OffsetY, 6);
        // カーソル位置 (960,540) は表示上も (960,540) のまま。
        Assert.Equal(960, (960 - m.OffsetX) * m.Level, 6);
    }

    [Fact]
    public void Magnifier_ClampsLevelAndOffset()
    {
        var m = new MagnifierViewModel(0, 0, 1000, 1000);
        m.ZoomAt(0, 0, Math.Log(100), 4);
        Assert.Equal(4, m.Level, 6);
        Assert.Equal(0, m.OffsetX, 6);
        m.ZoomAt(0, 0, -Math.Log(100), 4);
        Assert.Equal(1, m.Level, 6);
        Assert.False(m.IsZoomed);
    }

    [Fact]
    public void Magnifier_FollowsCursorNearEdge()
    {
        var m = new MagnifierViewModel(0, 0, 1000, 1000);
        m.ZoomAt(500, 500, Math.Log(2), 8);
        Assert.True(m.Follow(999, 500));
        Assert.Equal(500, m.OffsetX, 6);
        Assert.False(m.Follow(800, 500));
    }

    [Fact]
    public void TouchPinch_RegripsAtLimits()
    {
        var t = new TouchPinchModel(500, 500, 100, minSpreadPx: 30, maxSpreadPx: 300);
        Assert.False(t.Apply(Math.Log(2)));
        Assert.Equal(100, t.HalfSpread, 6);
        Assert.True(t.Apply(Math.Log(2)));
        Assert.True(t.HalfSpread < 100);
        var p = t.Points();
        Assert.Equal(500, (p.X1 + p.X2) / 2);
    }

    [Fact]
    public void StepZoomBackend_SendsStepsInDirection()
    {
        var steps = new List<int>();
        var b = new StepZoomBackend(ZoomMode.CtrlPlusMinus, (s, _) => steps.Add(s));
        var settings = new PinchGestureSettings { StepsPerDoubling = 2, MaxStepsPerSecond = 120 };
        b.Begin(new ZoomContext(settings, 2, null), 0);
        double now = 0;
        for (int i = 0; i < 20; i++)
        {
            b.Update(Math.Log(2) / 10, now += 20);
        }

        b.End(now);
        // 2 倍を 2 回 = 4 倍 → 2 ステップ/倍 × 2 = 4 ステップ。
        Assert.Equal(4, steps.Count);
        Assert.All(steps, s => Assert.Equal(1, s));
    }

    [Fact]
    public void CtrlWheel_HighResolutionSendsFineDeltas()
    {
        var inj = new FakeInjector();
        var b = new CtrlWheelZoomBackend(inj);
        var settings = new PinchGestureSettings { StepsPerDoubling = 4, WheelResolution = WheelResolution.HighResolution };
        b.Begin(new ZoomContext(settings, 2, null), 0);
        for (int i = 0; i < 10; i++)
        {
            b.Update(Math.Log(2) / 10, i * 10);
        }

        Assert.InRange(inj.TotalCtrlWheel, 478, 480);
        Assert.Contains(inj.Calls, c => c != "ctrlwheel 120" && c.StartsWith("ctrlwheel", StringComparison.Ordinal));
    }

    [Fact]
    public void CtrlWheel_NotchSendsMultiplesOf120()
    {
        var inj = new FakeInjector();
        var b = new CtrlWheelZoomBackend(inj);
        var settings = new PinchGestureSettings { StepsPerDoubling = 4, WheelResolution = WheelResolution.Notch, MaxStepsPerSecond = 120 };
        b.Begin(new ZoomContext(settings, 2, null), 0);
        for (int i = 0; i < 40; i++)
        {
            b.Update(Math.Log(2) / 40, i * 20);
        }

        Assert.Equal(480, inj.TotalCtrlWheel);
        Assert.All(inj.Calls, c => Assert.Equal("ctrlwheel 120", c));
    }
}

public class ActionRouterTests
{
    private static (ActionRouter Router, FakeInjector Injector, Dictionary<ZoomMode, FakeZoomBackend> Zooms, FakeForeground Fg) Create(AppSettings settings, bool appOwnsPointer = true)
    {
        var inj = new FakeInjector();
        var zooms = Enum.GetValues<ZoomMode>().Where(m => m != ZoomMode.Disabled).ToDictionary(m => m, m => new FakeZoomBackend(m));
        var fg = new FakeForeground();
        var router = new ActionRouter(inj, new ZoomBackendProvider(zooms.Values), fg, new FixedPointerOwnership(appOwnsPointer), settings, () => 0, NullLog.Instance);
        return (router, inj, zooms, fg);
    }

    [Fact]
    public void PinchUsesDefaultModeForFingerCount()
    {
        var (router, _, zooms, _) = Create(new AppSettings());
        router.OnGesture(new PinchStarted(2, default));
        router.OnGesture(new PinchUpdated(2, 0.1, 0.1));
        router.OnGesture(new PinchEnded(2));
        Assert.Equal(["begin", "update", "end"], zooms[ZoomMode.CtrlWheel].Calls);

        router.OnGesture(new PinchStarted(3, default));
        router.OnGesture(new PinchEnded(3));
        Assert.Equal(["begin", "end"], zooms[ZoomMode.MagnifierKeys].Calls);
    }

    [Fact]
    public void PinchAppliesSensitivityAndInvert()
    {
        var settings = new AppSettings();
        settings.Pinch.TwoFinger.Sensitivity = 2.0;
        settings.Pinch.TwoFinger.InvertDirection = true;
        var (router, _, zooms, _) = Create(settings);
        router.OnGesture(new PinchStarted(2, default));
        router.OnGesture(new PinchUpdated(2, 0.1, 0.1));
        Assert.Equal(-0.2, zooms[ZoomMode.CtrlWheel].TotalLog, 6);
    }

    [Fact]
    public void AppProfileOverridesPinchForForegroundProcess()
    {
        var settings = new AppSettings();
        settings.AppProfiles.Add(new AppProfile
        {
            Name = "Photoshop",
            ProcessNames = "Photoshop.exe, figma",
            OverrideTwoFingerPinch = true,
            TwoFingerPinch = new PinchGestureSettings { Mode = ZoomMode.CustomKeys, ZoomInKeys = "Ctrl+Alt+=", ZoomOutKeys = "Ctrl+Alt+-" },
        });
        var (router, _, zooms, fg) = Create(settings);
        fg.Name = "photoshop";
        router.OnGesture(new PinchStarted(2, default));
        Assert.Single(zooms[ZoomMode.CustomKeys].Calls);
        Assert.Equal("Photoshop", zooms[ZoomMode.CustomKeys].Context!.ProcessName, ignoreCase: true);
        Assert.Empty(zooms[ZoomMode.CtrlWheel].Calls);
    }

    [Fact]
    public void DisabledPinchMode_DoesNothing()
    {
        var settings = new AppSettings();
        settings.Pinch.TwoFinger.Mode = ZoomMode.Disabled;
        var (router, _, zooms, _) = Create(settings);
        router.OnGesture(new PinchStarted(2, default));
        router.OnGesture(new PinchUpdated(2, 0.5, 0.5));
        Assert.All(zooms.Values, z => Assert.Empty(z.Calls));
    }

    [Fact]
    public void TapsMapToConfiguredActions()
    {
        var settings = new AppSettings();
        settings.TapClick.ThreeFingerTap = new ActionBinding(ActionType.KeyChord, "Ctrl+Shift+T");
        var (router, inj, _, _) = Create(settings);
        router.OnGesture(new Tapped(1));
        router.OnGesture(new Tapped(2));
        router.OnGesture(new Tapped(3));
        Assert.Equal(["click Left x1", "click Right x1", "keys Ctrl+Shift+T"], inj.Calls);
    }

    [Fact]
    public void FourFingerTapAndTwoFingerSwipe_UseDefaults()
    {
        var (router, inj, _, _) = Create(new AppSettings());
        router.OnGesture(new Tapped(4));
        router.OnGesture(new Swiped(2, SwipeDirection.Right));
        router.OnGesture(new Swiped(2, SwipeDirection.Left));
        Assert.Equal(["keys Win+W", "keys Alt+Left", "keys Alt+Right"], inj.Calls);
    }

    [Fact]
    public void SwipeExecutesKeyChord()
    {
        var (router, inj, _, _) = Create(new AppSettings());
        router.OnGesture(new Swiped(3, SwipeDirection.Up));
        Assert.Equal("keys Win+Tab", Assert.Single(inj.Calls));
    }

    [Fact]
    public void PointerSuppressedWhenDeviceOwnsPointer()
    {
        var (router, inj, _, _) = Create(new AppSettings(), appOwnsPointer: false);
        router.OnGesture(new PointerMoved(10, 5));
        router.OnGesture(new ButtonChanged(MouseButtonKind.Left, true));
        Assert.Empty(inj.Calls);
    }

    [Fact]
    public void PointerAccumulatesFractions()
    {
        var (router, inj, _, _) = Create(new AppSettings());
        for (int i = 0; i < 10; i++)
        {
            router.OnGesture(new PointerMoved(0.3, -0.25));
        }

        Assert.Equal(3, inj.TotalDx);
        Assert.Equal(-2, inj.TotalDy);
    }

    [Fact]
    public void ScrollHighResolutionPassesFineDeltas()
    {
        var (router, inj, _, _) = Create(new AppSettings());
        router.OnGesture(new Scrolled(0, -30.6, false));
        router.OnGesture(new Scrolled(10.2, 0, false));
        Assert.Equal(-30, inj.TotalWheel);
        Assert.Equal(10, inj.TotalHWheel);
    }

    [Fact]
    public void ScrollNotchModeQuantizes()
    {
        var settings = new AppSettings();
        settings.Scroll.WheelResolution = WheelResolution.Notch;
        var (router, inj, _, _) = Create(settings);
        for (int i = 0; i < 5; i++)
        {
            router.OnGesture(new Scrolled(0, -50, false));
        }

        Assert.Equal(-240, inj.TotalWheel);
    }

    [Fact]
    public void ReleaseAll_ReleasesHeldButtonsAndEndsZoom()
    {
        var (router, inj, zooms, _) = Create(new AppSettings());
        router.OnGesture(new ButtonChanged(MouseButtonKind.Left, true));
        router.OnGesture(new PinchStarted(2, default));
        router.ReleaseAll();
        Assert.Contains("button Left up", inj.Calls);
        Assert.Contains("end", zooms[ZoomMode.CtrlWheel].Calls);
    }

    [Fact]
    public void ZoomActions_SendExpectedChords()
    {
        var (router, inj, zooms, _) = Create(new AppSettings());
        router.Execute(new ActionBinding(ActionType.ZoomReset));
        router.Execute(new ActionBinding(ActionType.MagnifierZoomIn));
        router.Execute(new ActionBinding(ActionType.ScreenZoomReset));
        Assert.Equal("keys Ctrl+0", inj.Calls[0]);
        Assert.StartsWith("keys Win+", inj.Calls[1], StringComparison.Ordinal);
        Assert.Contains("reset", zooms[ZoomMode.ScreenMagnification].Calls);
    }

    [Fact]
    public void EndToEnd_EnginePinchDrivesCtrlWheel()
    {
        var settings = new AppSettings();
        var inj = new FakeInjector();
        double clock = 0;
        var router = new ActionRouter(inj, new ZoomBackendProvider(StandardZoomBackends.Create(inj)), new FakeForeground(), new FixedPointerOwnership(true), settings, () => clock, NullLog.Instance);
        var engine = new GestureEngine(router, settings);
        double now = 0;
        for (int i = 0; i <= 40; i++)
        {
            double t = i / 40.0;
            now += 11;
            clock = now;
            engine.Process(new Input.TouchFrame(now, [new Input.TouchContact(1, 70 - (20 * t), 57, 40, 30, 10, 0, true), new Input.TouchContact(2, 90 + (20 * t), 57, 40, 30, 10, 0, true)], false));
            router.Tick(now);
        }

        Assert.True(inj.TotalCtrlWheel >= 240, $"ctrl wheel = {inj.TotalCtrlWheel}");
        Assert.All(inj.Calls, c => Assert.StartsWith("ctrlwheel", c, StringComparison.Ordinal));
    }
}

public class KeyChordTests
{
    [Theory]
    [InlineData("Ctrl+Shift+T", true, true, false, false, 'T')]
    [InlineData("win+tab", false, false, false, true, 0x09)]
    [InlineData("Alt+Left", false, false, true, false, 0x25)]
    [InlineData("Ctrl+=", true, false, false, false, 0xBB)]
    [InlineData("Ctrl++", true, false, false, false, 0xBB)]
    [InlineData("Ctrl+NumpadAdd", true, false, false, false, 0x6B)]
    [InlineData("F5", false, false, false, false, 0x74)]
    public void Parse_Valid(string text, bool ctrl, bool shift, bool alt, bool win, int vk)
    {
        Assert.True(KeyChord.TryParse(text, out var chord, out var error), error);
        Assert.Equal(new KeyChord(ctrl, shift, alt, win, vk), chord);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Ctrl+Foo")]
    [InlineData("A+B")]
    public void Parse_Invalid(string text)
    {
        Assert.False(KeyChord.TryParse(text, out _, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void ToString_RoundTrips()
    {
        var chord = KeyChord.Parse("ctrl+win+right");
        Assert.Equal(chord, KeyChord.Parse(chord.ToString()));
    }

    [Fact]
    public void ExtendedKeys_IncludeArrowsAndWin()
    {
        Assert.True(KeyChord.IsExtendedKey(0x25));
        Assert.True(KeyChord.IsExtendedKey(KeyChord.VkLWin));
        Assert.False(KeyChord.IsExtendedKey('A'));
    }
}
