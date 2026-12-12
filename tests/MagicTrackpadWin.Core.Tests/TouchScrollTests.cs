using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Gestures;
using MagicTrackpadWin.Core.Logging;

namespace MagicTrackpadWin.Core.Tests;

internal sealed class FakeCursorProcess : ICursorProcessProvider
{
    public string? Name { get; set; }
    public int Calls { get; private set; }

    public string? GetProcessNameAtCursor()
    {
        Calls++;
        return Name;
    }
}

internal sealed class FakeTouchScroll : ITouchScrollBackend
{
    public bool Available { get; set; } = true;
    public List<string> Calls { get; } = new();
    public double TotalX { get; private set; }
    public double TotalY { get; private set; }
    public double PixelsPerNotch { get; private set; }
    public bool NeedsTick { get; private set; }

    public bool Begin(double pixelsPerNotch, double nowMs)
    {
        Calls.Add("begin");
        PixelsPerNotch = pixelsPerNotch;
        NeedsTick = Available;
        return Available;
    }

    public void Update(double wheelX, double wheelY, double nowMs)
    {
        Calls.Add("update");
        TotalX += wheelX;
        TotalY += wheelY;
    }

    public void End(double nowMs)
    {
        Calls.Add("end");
        NeedsTick = false;
    }

    public void Tick(double nowMs) => Calls.Add("tick");
}

public class TouchScrollPolicyTests
{
    [Theory]
    [InlineData("StartMenuExperienceHost", true)]
    [InlineData("startmenuexperiencehost.exe", true)]
    [InlineData("SearchHost", true)]
    [InlineData("ShellExperienceHost", true)]
    [InlineData("SystemSettings", true)]
    [InlineData("CalculatorApp", true)]
    [InlineData("WinStore.App", true)]
    [InlineData("WinStore.App.exe", true)]
    [InlineData("Photos", true)]
    [InlineData("Time", true)]
    [InlineData("Microsoft.Media.Player", true)]
    [InlineData("Notepad", false)]
    [InlineData("explorer", false)]
    [InlineData("WindowsTerminal", false)]
    [InlineData("msedge", false)]
    [InlineData("lightroom", false)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void DefaultTargetsAreShellSurfaces(string? process, bool expected) =>
        Assert.Equal(expected, TouchScrollPolicy.ShouldUseTouch(new ScrollSettings(), process));

    [Fact]
    public void EmptyListAlwaysUsesWheel()
    {
        var s = new ScrollSettings { TouchScrollProcesses = "" };
        Assert.False(TouchScrollPolicy.ShouldUseTouch(s, "StartMenuExperienceHost"));
    }

    [Fact]
    public void CustomListIsUsed()
    {
        var s = new ScrollSettings { TouchScrollProcesses = "foo.exe; Bar" };
        Assert.True(TouchScrollPolicy.ShouldUseTouch(s, "bar"));
        Assert.True(TouchScrollPolicy.ShouldUseTouch(s, "FOO"));
        Assert.False(TouchScrollPolicy.ShouldUseTouch(s, "StartMenuExperienceHost"));
    }
}

public class TouchScrollModelTests
{
    private static readonly (double, double, double, double) Screen = (0, 0, 1920, 1080);

    [Fact]
    public void ScrollUpMovesFingerDown()
    {
        var m = new TouchScrollModel(500, 500, 60, Screen);
        Assert.False(m.Apply(0, 120));
        Assert.Equal((500, 560), m.Point());
    }

    [Fact]
    public void ScrollRightMovesFingerLeft()
    {
        var m = new TouchScrollModel(500, 500, 60, Screen);
        Assert.False(m.Apply(60, 0));
        Assert.Equal((470, 500), m.Point());
    }

    [Fact]
    public void RegripsBeyondMaxTravelFromOppositeSide()
    {
        var m = new TouchScrollModel(500, 500, 60, Screen, maxTravelPx: 250);
        for (int i = 0; i < 4; i++)
        {
            Assert.False(m.Apply(0, 120)); // 240 px
        }

        Assert.True(m.Apply(0, 120)); // 300 px で持ち替え
        Assert.Equal(500 - 200, m.Point().Y); // 反対側（上）から置き直す
        Assert.False(m.Apply(0, 120));
        Assert.Equal(360, m.Point().Y);
    }

    [Fact]
    public void StaysInsideScreen()
    {
        var m = new TouchScrollModel(1915, 1075, 60, Screen);
        var (x, y) = m.Point();
        Assert.InRange(x, 0, 1911);
        Assert.InRange(y, 0, 1071);
        Assert.True(m.Apply(0, 120)); // 下端を越えるので持ち替え
        Assert.InRange(m.Point().Y, 0, 1071);
    }
}

public class ActionRouterTouchScrollTests
{
    private static (ActionRouter Router, FakeInjector Injector, FakeTouchScroll Touch, FakeCursorProcess Cursor) Create(string? process)
    {
        var inj = new FakeInjector();
        var touch = new FakeTouchScroll();
        var cursor = new FakeCursorProcess { Name = process };
        var router = new ActionRouter(inj, new ZoomBackendProvider([]), new FakeForeground(), new FixedPointerOwnership(true), new AppSettings(), () => 0, NullLog.Instance, touch, cursor);
        return (router, inj, touch, cursor);
    }

    [Fact]
    public void StartMenuUsesTouchInsteadOfWheel()
    {
        var (router, inj, touch, _) = Create("StartMenuExperienceHost");
        router.OnGesture(new Scrolled(0, 60, false));
        router.OnGesture(new Scrolled(0, 60, false));
        router.OnGesture(new ScrollEnded(false));

        Assert.Equal(["begin", "update", "update", "end"], touch.Calls);
        Assert.Equal(120, touch.TotalY);
        Assert.Equal(60, touch.PixelsPerNotch);
        Assert.DoesNotContain(inj.Calls, c => c.StartsWith("wheel"));
    }

    [Fact]
    public void OtherAppsKeepUsingWheel()
    {
        var (router, inj, touch, _) = Create("msedge");
        router.OnGesture(new Scrolled(0, 120, false));
        router.OnGesture(new ScrollEnded(false));

        Assert.Empty(touch.Calls);
        Assert.Contains(inj.Calls, c => c.StartsWith("wheel"));
    }

    [Fact]
    public void LiftsVirtualFingerWhenFingersLiftAndSkipsOwnInertia()
    {
        var (router, inj, touch, cursor) = Create("StartMenuExperienceHost");
        router.OnGesture(new Scrolled(0, 60, false));
        router.OnGesture(new ScrollEnded(true));

        // 実際の指を離した時点で仮想の指も離す。
        Assert.Equal(["begin", "update", "end"], touch.Calls);
        Assert.False(router.IsTouchScrolling);
        Assert.False(router.NeedsTick);

        // 本アプリの慣性はホイールにも合成タッチにも出さない。
        router.OnGesture(new Scrolled(0, 30, true));
        router.OnGesture(new Scrolled(0, 20, true));
        router.OnGesture(new ScrollEnded(false));
        Assert.Equal(["begin", "update", "end"], touch.Calls);
        Assert.DoesNotContain(inj.Calls, c => c.StartsWith("wheel"));
        Assert.Equal(1, cursor.Calls);
    }

    [Fact]
    public void NewScrollDuringSkippedInertiaIsDecidedAgain()
    {
        var (router, inj, touch, cursor) = Create("StartMenuExperienceHost");
        router.OnGesture(new Scrolled(0, 60, false));
        router.OnGesture(new ScrollEnded(true));
        cursor.Name = "msedge";
        router.OnGesture(new Scrolled(0, 120, false));

        Assert.Equal(2, cursor.Calls);
        Assert.Contains(inj.Calls, c => c.StartsWith("wheel"));
    }

    [Fact]
    public void WheelAppsKeepOwnInertia()
    {
        var (router, inj, _, _) = Create("msedge");
        router.OnGesture(new Scrolled(0, 120, false));
        router.OnGesture(new ScrollEnded(true));
        router.OnGesture(new Scrolled(0, 120, true));
        router.OnGesture(new ScrollEnded(false));

        Assert.Equal(2, inj.Calls.Count(c => c.StartsWith("wheel")));
    }

    [Fact]
    public void DecidesAgainForNextScroll()
    {
        var (router, inj, touch, cursor) = Create("StartMenuExperienceHost");
        router.OnGesture(new Scrolled(0, 60, false));
        router.OnGesture(new ScrollEnded(false));
        cursor.Name = "msedge";
        router.OnGesture(new Scrolled(0, 120, false));
        router.OnGesture(new ScrollEnded(false));

        Assert.Equal(["begin", "update", "end"], touch.Calls);
        Assert.Contains(inj.Calls, c => c.StartsWith("wheel"));
    }

    [Fact]
    public void FallsBackToWheelWhenTouchUnavailable()
    {
        var (router, inj, touch, _) = Create("StartMenuExperienceHost");
        touch.Available = false;
        router.OnGesture(new Scrolled(0, 120, false));
        router.OnGesture(new ScrollEnded(false));

        Assert.Equal(["begin"], touch.Calls);
        Assert.Contains(inj.Calls, c => c.StartsWith("wheel"));
    }

    [Fact]
    public void LightroomGetsWholeNotches()
    {
        var (router, inj, touch, _) = Create("Lightroom");
        for (int i = 0; i < 6; i++)
        {
            router.OnGesture(new Scrolled(0, 30, false));
        }

        router.OnGesture(new ScrollEnded(false));

        // 30 × 6 × 速さ 0.7 = 126 → 120 を1回だけ送り、細かい量は送らない。
        Assert.Equal(["wheel 120,0"], inj.Calls.Where(c => c.StartsWith("wheel")).ToList());
        Assert.Empty(touch.Calls);
    }

    [Fact]
    public void OtherAppsKeepHighResolutionWheel()
    {
        var (router, inj, _, _) = Create("msedge");
        router.OnGesture(new Scrolled(0, 30, false));
        router.OnGesture(new Scrolled(0, 30, false));

        Assert.Equal(["wheel 30,0", "wheel 30,0"], inj.Calls.Where(c => c.StartsWith("wheel")).ToList());
    }

    [Fact]
    public void LightroomIsSlowerThanOtherApps()
    {
        var (router, inj, _, _) = Create("Lightroom");
        for (int i = 0; i < 10; i++)
        {
            router.OnGesture(new Scrolled(0, 120, false));
        }

        // 1200 × 0.7 = 840 → 7ノッチ（他のアプリなら 10ノッチ）。
        Assert.Equal(7, inj.Calls.Count(c => c == "wheel 120,0"));
    }

    [Theory]
    [InlineData("Lightroom", WheelResolution.HighResolution, true)]
    [InlineData("lightroom.exe", WheelResolution.HighResolution, true)]
    [InlineData("msedge", WheelResolution.HighResolution, false)]
    [InlineData("msedge", WheelResolution.Notch, true)]
    [InlineData(null, WheelResolution.HighResolution, false)]
    public void NotchPolicy(string? process, WheelResolution resolution, bool expected) =>
        Assert.Equal(expected, TouchScrollPolicy.ShouldUseNotch(new ScrollSettings { WheelResolution = resolution }, process));

    [Fact]
    public void ReleaseAllLiftsVirtualFinger()
    {
        var (router, _, touch, _) = Create("StartMenuExperienceHost");
        router.OnGesture(new Scrolled(0, 60, false));
        Assert.True(router.NeedsTick);
        router.ReleaseAll();

        Assert.Equal("end", touch.Calls[^1]);
        Assert.False(router.NeedsTick);
    }
}
