using System.Text.Json.Nodes;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Gestures;
using MagicTrackpadWin.Core.Input;

namespace MagicTrackpadWin.Core.Tests;

/// <summary>担当の自動判定（Windows のタッチパッド設定に連動）・動作なし・v3 への移行のテスト。</summary>
public class GestureRoleTests
{
    private static WindowsTouchpadState Windows(params (string Name, int Value)[] values) =>
        new(values.Append((@"Status\Enabled", 1)).ToDictionary(v => v.Item1, v => v.Item2));

    /// <summary>本アプリに多くの操作を任せたときの Windows 設定（3本指・4本指タップと3本指スワイプは「なし」、スクロールとピンチはオフ）。</summary>
    private static WindowsTouchpadState UserWindows() => Windows(
        ("ThreeFingerTapEnabled", 0), ("FourFingerTapEnabled", 0), ("ThreeFingerSlideEnabled", 0), ("PanEnabled", 0), ("ZoomEnabled", 0));

    [Fact]
    public void Owner_FollowsWindowsSetting()
    {
        var w = UserWindows();
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.TwoFingerScroll, true, w));
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.TwoFingerPinch, true, w));
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.ThreeFingerTap, true, w));
        Assert.Equal(GestureOwner.Windows, GestureCatalog.Owner(GestureKind.OneFingerTap, true, w));
        Assert.Equal(GestureOwner.Windows, GestureCatalog.Owner(GestureKind.FourFingerSwipe, true, w));
        // Windows に同じ機能がないものは常に本アプリ、固定のものは常に Windows。
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.ThreeFingerDrag, true, Windows()));
        Assert.Equal(GestureOwner.Windows, GestureCatalog.Owner(GestureKind.PointerMove, true, w));
    }

    [Fact]
    public void Owner_LegacyIsAlwaysApp_UnreadableWindowsIsTreatedAsWindows()
    {
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.PointerMove, false, Windows()));
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.TwoFingerScroll, false, Windows()));
        var unreadable = new WindowsTouchpadState(null);
        Assert.Equal(GestureOwner.Windows, GestureCatalog.Owner(GestureKind.TwoFingerScroll, true, unreadable));
        Assert.Equal(GestureOwner.App, GestureCatalog.Owner(GestureKind.ThreeFingerDrag, true, unreadable));
    }

    [Fact]
    public void Apply_TurnsOffWindowsOwnedAndKeepsUserChoices()
    {
        var s = new AppSettings();
        s.TapClick.ThreeFingerTap = new ActionBinding(ActionType.None);
        s.AppProfiles.Add(new AppProfile { ProcessNames = "lightroom", OverrideTwoFingerPinch = true, OverrideThreeFingerPinch = true });
        var w = UserWindows();
        var e = GestureCoordination.Apply(s, precisionTouchpad: true, w);

        Assert.True(e.Scroll.Enabled);
        Assert.True(e.Pinch.TwoFinger.Enabled);
        Assert.True(e.AppProfiles[0].OverrideTwoFingerPinch);
        Assert.True(e.ThreeFingerDrag.Enabled);
        Assert.Equal(ActionType.None, e.TapClick.ThreeFingerTap.Type);   // 本アプリ担当で「動作なし」
        Assert.Equal(ActionType.None, e.TapClick.OneFingerTap.Type);     // Windows 担当なので出さない
        Assert.Equal("Win+W", e.TapClick.FourFingerTap.Keys);
        Assert.Equal(ActionType.None, e.Swipe.FourFingerUp.Type);        // Windows 担当
        Assert.False(e.TapClick.TapToDrag);
        Assert.False(e.Pointer.Enabled);
        Assert.Equal(MouseButtonKind.None, e.TapClick.OneFingerClick);

        // Windows 側でスクロール・ピンチをオンに戻すと、本アプリは出さない。
        var e2 = GestureCoordination.Apply(s, precisionTouchpad: true, Windows());
        Assert.False(e2.Scroll.Enabled);
        Assert.False(e2.Pinch.TwoFinger.Enabled);
        Assert.False(e2.AppProfiles[0].OverrideTwoFingerPinch);
        Assert.True(e2.AppProfiles[0].OverrideThreeFingerPinch);

        // 元は変えない。
        Assert.True(s.TapClick.TapToDrag);
        Assert.Equal(ActionType.LeftClick, s.TapClick.OneFingerTap.Type);
    }

    [Fact]
    public void Apply_NoActionStaysOffEvenWhenAppOwns()
    {
        var s = new AppSettings();
        s.Scroll.Enabled = false;
        s.ThreeFingerDrag.Enabled = false;
        s.Pinch.TwoFinger.Mode = ZoomMode.Disabled;
        var e = GestureCoordination.Apply(s, precisionTouchpad: true, UserWindows());
        Assert.False(e.Scroll.Enabled);
        Assert.False(e.ThreeFingerDrag.Enabled);
        Assert.Equal(ZoomMode.Disabled, e.Pinch.TwoFinger.Mode);
        Assert.False(GestureCatalog.HasAction(GestureKind.TwoFingerScroll, s));
        Assert.Equal("動作なし", GestureCatalog.Summary(GestureKind.TwoFingerPinch, s));
    }

    [Fact]
    public void Apply_FastSwipeWorksEvenWhenThreeAndFourFingerSwipesAreWindows()
    {
        var s = new AppSettings();
        s.Swipe.TwoFingerFastSwipe = true;
        var e = GestureCoordination.Apply(s, precisionTouchpad: true, Windows());
        Assert.True(e.Swipe.Enabled);
        Assert.True(e.Swipe.TwoFingerFastSwipe);
        Assert.Equal(ActionType.None, e.Swipe.ThreeFingerUp.Type);
    }

    [Fact]
    public void WindowsState_MissingValuesAreOn_ZeroIsOff()
    {
        var w = Windows(("TapsEnabled", 1), ("ThreeFingerSlideEnabled", 0), ("ZoomEnabled", 0));
        Assert.True(w.IsOn(GestureKind.OneFingerTap));
        Assert.True(w.IsOn(GestureKind.TwoFingerScroll));
        Assert.False(w.IsOn(GestureKind.ThreeFingerSwipe));
        Assert.False(w.IsOn(GestureKind.TwoFingerPinch));
        Assert.Null(w.TryIsOn(GestureKind.ThreeFingerDrag));

        var tapsOff = Windows(("TapsEnabled", 0));
        Assert.False(tapsOff.IsOn(GestureKind.TwoFingerTap));
        Assert.False(tapsOff.IsOn(GestureKind.TapToDrag));

        var disabled = new WindowsTouchpadState(new Dictionary<string, int> { [@"Status\Enabled"] = 0 });
        Assert.False(disabled.IsOn(GestureKind.FourFingerSwipe));

        Assert.Null(new WindowsTouchpadState(null).IsOn(GestureKind.OneFingerTap));
    }

    [Fact]
    public void WindowsState_SameAs_DetectsChanges()
    {
        Assert.True(UserWindows().SameAs(UserWindows()));
        Assert.False(UserWindows().SameAs(Windows()));
        Assert.False(Windows(("PanEnabled", 0)).SameAs(Windows(("PanEnabled", 1))));
        Assert.True(new WindowsTouchpadState(null).SameAs(new WindowsTouchpadState(null)));
    }

    [Fact]
    public void Summary_DescribesCurrentAction()
    {
        var s = new AppSettings();
        Assert.Contains("Win+W", GestureCatalog.Summary(GestureKind.FourFingerTap, s));
        Assert.Contains("左ボタン", GestureCatalog.Summary(GestureKind.ThreeFingerDrag, s));
        s.AppProfiles.Add(new AppProfile { ProcessNames = "lightroom.exe", OverrideTwoFingerPinch = true });
        Assert.Contains("アプリ別 1 件", GestureCatalog.Summary(GestureKind.TwoFingerPinch, s));
        Assert.All(GestureCatalog.Items, i => Assert.False(string.IsNullOrEmpty(GestureCatalog.Summary(i.Kind, s))));
        Assert.Equal(15, GestureCatalog.Items.Count);
    }

    [Fact]
    public void Migrator_V1ToV3_KeepsOffFlagsAsNoAction()
    {
        var root = JsonNode.Parse("""
            {
              "SchemaVersion": 1,
              "General": { "ShareGesturesWithWindows": true },
              "Scroll": { "Enabled": false },
              "Pinch": { "ThreeFinger": { "Enabled": false } },
              "Swipe": { "Enabled": true }
            }
            """)!.AsObject();
        var messages = SettingsMigrator.Migrate(root);
        Assert.Equal(3, root["SchemaVersion"]!.GetValue<int>());
        Assert.Equal(2, messages.Count);
        Assert.Null(root["General"]!["ShareGesturesWithWindows"]);
        Assert.Null(root["Roles"]);

        var s = SettingsSerializer.Deserialize(root.ToJsonString());
        Assert.False(s.Scroll.Enabled);
        Assert.Equal(ZoomMode.Disabled, s.Pinch.ThreeFinger.Mode);
        Assert.True(s.Pinch.ThreeFinger.Enabled);
        Assert.NotEqual(ZoomMode.Disabled, s.Pinch.TwoFinger.Mode);
        Assert.True(s.ThreeFingerDrag.Enabled);
        // v2 の既定で「使わない」だったもの。
        Assert.False(s.Swipe.TwoFingerFastSwipe);
        Assert.Equal(ActionType.None, s.Swipe.ThreeFingerUp.Type);
        Assert.Equal("Win+Tab", s.Swipe.FourFingerUp.Keys);
    }

    [Fact]
    public void Migrator_V2ToV3_ConvertsRolesAndDragSpeed()
    {
        var root = JsonNode.Parse("""
            {
              "SchemaVersion": 2,
              "Roles": { "OneFingerTap": "Off", "TwoFingerScroll": "App", "TwoFingerPinch": "Off", "ThreeFingerDrag": "App",
                         "FourFingerSwipe": "Off", "TwoFingerFastSwipe": "App", "TapToDrag": "Windows" },
              "Pointer": { "Speed": 1.2, "Acceleration": 0.5 },
              "ThreeFingerDrag": { "Speed": 2.0 },
              "TapClick": { "TapToDrag": false }
            }
            """)!.AsObject();
        var messages = SettingsMigrator.Migrate(root);
        Assert.Single(messages);
        var s = SettingsSerializer.Deserialize(root.ToJsonString());
        Assert.Equal(AppSettings.CurrentSchemaVersion, s.SchemaVersion);
        Assert.Equal(ActionType.None, s.TapClick.OneFingerTap.Type);
        Assert.Equal(ActionType.RightClick, s.TapClick.TwoFingerTap.Type);
        Assert.True(s.Scroll.Enabled);
        Assert.Equal(ZoomMode.Disabled, s.Pinch.TwoFinger.Mode);
        Assert.Equal(ActionType.None, s.Swipe.FourFingerLeft.Type);
        Assert.True(s.Swipe.TwoFingerFastSwipe);
        Assert.True(s.TapClick.TapToDrag);
        Assert.Equal(2.4, s.ThreeFingerDrag.Speed, 6);
        Assert.Equal(0.5, s.ThreeFingerDrag.Acceleration, 6);
    }

    [Fact]
    public void Migrator_V2ToV3_UntouchedDragSpeedBecomesNewDefault()
    {
        var root = JsonNode.Parse("""{ "SchemaVersion": 2, "Roles": {}, "Pointer": { "Speed": 1.0 }, "ThreeFingerDrag": { "Speed": 1.0 } }""")!.AsObject();
        SettingsMigrator.Migrate(root);
        var s = SettingsSerializer.Deserialize(root.ToJsonString());
        Assert.Equal(1.5, s.ThreeFingerDrag.Speed, 6);
        Assert.Equal(1.0, s.ThreeFingerDrag.Acceleration, 6);
    }

    // ---------- スクロールの速さの上限・ドラッグの速さ ----------

    private static double ScrollAmount(double limit, double distanceMm, int steps)
    {
        var settings = new AppSettings();
        settings.Scroll.SpeedLimitMmPerSec = limit;
        settings.Scroll.Inertia = false;
        var s = new TouchScript(settings);
        s.Move([(1, 60, 90, 60, 90 - distanceMm), (2, 80, 90, 80, 90 - distanceMm)], steps: steps);
        s.Lift();
        return Math.Abs(s.Sink.Of<Scrolled>().Sum(x => x.WheelY));
    }

    [Fact]
    public void ScrollSpeedLimit_CapsFastMovementButNotSlow()
    {
        // ゆっくり（40mm を 40 フレーム ≒ 91mm/秒）: 上限 400 では変わらない。
        Assert.Equal(ScrollAmount(0, 40, 40), ScrollAmount(400, 40, 40), 6);
        // 速く（40mm を 5 フレーム ≒ 727mm/秒）: 上限 200 で明らかに減る。
        double unlimited = ScrollAmount(0, 40, 5);
        double limited = ScrollAmount(200, 40, 5);
        Assert.True(limited < unlimited * 0.6, $"limited={limited}, unlimited={unlimited}");
        Assert.True(limited > 0);
    }

    [Fact]
    public void ScrollSpeedLimit_CapsInertiaVelocity()
    {
        double Inertia(double limit)
        {
            var settings = new AppSettings();
            settings.Scroll.SpeedLimitMmPerSec = limit;
            var s = new TouchScript(settings);
            s.Move([(1, 60, 80, 60, 40), (2, 80, 80, 80, 40)], steps: 8);
            s.Lift();
            s.Wait(3000);
            return Math.Abs(s.Sink.Of<Scrolled>().Where(x => x.IsInertia).Sum(x => x.WheelY));
        }

        Assert.True(Inertia(150) < Inertia(0));
    }

    [Fact]
    public void LimitLength_KeepsDirection()
    {
        var v = GestureEngine.LimitLength(new Point2(30, 40), 10);
        Assert.Equal(6, v.X, 6);
        Assert.Equal(8, v.Y, 6);
        Assert.Equal(new Point2(3, 4), GestureEngine.LimitLength(new Point2(3, 4), 10));
    }

    [Fact]
    public void ThreeFingerDrag_UsesOwnSpeedNotPointerSpeed()
    {
        double Travel(Action<AppSettings> configure)
        {
            var settings = new AppSettings();
            configure(settings);
            var s = new TouchScript(settings);
            s.Move([(1, 50, 50, 50, 50), (2, 60, 50, 60, 50), (3, 70, 50, 70, 50)], steps: 2);
            s.Move([(1, 50, 50, 50, 80), (2, 60, 50, 60, 80), (3, 70, 50, 70, 80)], steps: 30);
            return s.Sink.Of<PointerMoved>().Sum(m => m.Dy);
        }

        double baseline = Travel(_ => { });
        Assert.Equal(baseline, Travel(x => x.Pointer.Speed = 3.0), 6);
        Assert.True(Travel(x => x.ThreeFingerDrag.Speed = 3.0) > baseline * 1.5);
        Assert.True(Travel(x => x.ThreeFingerDrag.Acceleration = 0) <= baseline);
    }
}
