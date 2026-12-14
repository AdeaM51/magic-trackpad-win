using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Input;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Core.Ui;

namespace MagicTrackpadWin.Core.Tests;

/// <summary>文の折り返しのテスト。全角は14、半角は7の幅で測る。</summary>
public class LineBreakerTests
{
    private const string Sample =
        "Windows の3本指スワイプも一緒に動きます。Windows の設定の「3 本指ジェスチャ > スワイプ」を「なし」にしてください。" +
        "オフにすると、3本指で動かしても何も起きません（3本指タップとピンチは、これまでどおり使えます）。";

    private static double Measure(string text) => text.Sum(c => c < 0x250 ? 7.0 : 14.0);

    // どの幅でも、文字は失われず、幅に収まり、行の頭と終わりに来てはいけない文字が来ない。
    [Fact]
    public void AnyWidth_KeepsTextAndRules()
    {
        for (int width = 120; width <= 900; width += 7)
        {
            var lines = LineBreaker.Break(Sample, width, Measure);
            Assert.Equal(Sample.Replace(" ", string.Empty), string.Concat(lines).Replace(" ", string.Empty));
            Assert.All(lines, l =>
            {
                Assert.True(Measure(l) <= width, $"幅 {width} に収まらない: {l}");
                Assert.DoesNotContain(l[0], "、。）」ーゃゅょっ");
                Assert.DoesNotContain(l[^1], "（「");
            });
        }
    }

    [Fact]
    public void Words_AreNotSplit()
    {
        Assert.Equal(["設定の", "Windows を", "開く"], LineBreaker.Break("設定のWindows を開く", 7 * 10, Measure));
        Assert.Equal(["Ctrl +", "Shift"], LineBreaker.Break("Ctrl + Shift", 7 * 8, Measure));
    }

    [Fact]
    public void FitsOrBlank_IsOneLine()
    {
        Assert.Equal(["短い文。"], LineBreaker.Break("短い文。", 100, Measure));
        Assert.Equal([""], LineBreaker.Break(string.Empty, 100, Measure));
        Assert.Equal(["1行目", "2行目"], LineBreaker.Break("1行目\n2行目", 500, Measure));
    }

    // 窓をいちばん狭くしても、止まらずに最後まで進む。
    [Fact]
    public void TooNarrow_StillAdvances()
    {
        Assert.Equal(["あ", "い", "う"], LineBreaker.Break("あいう", 1, Measure));
        Assert.Equal("lightroom.exe", string.Concat(LineBreaker.Break("lightroom.exe", 30, Measure)));
    }
}

/// <summary>板に映す指のテスト。</summary>
public class LivePadTests
{
    private static TouchFrame Frame(double ms, params (int Id, double X, double Y)[] fingers) =>
        new(ms, fingers.Select(f => new TouchContact(f.Id, f.X, f.Y, 40, 30, 10, 0, true)).ToArray(), false);

    [Fact]
    public void ShowsFingersAndKeepsLastPositionsAfterLift()
    {
        var pad = new LivePad();
        Assert.False(pad.Update(null));
        Assert.Empty(pad.Points);

        Assert.True(pad.Update(Frame(0, (1, 10, 20), (2, 30, 20), (3, 50, 20))));
        Assert.Equal((true, 3), (pad.Touching, pad.Fingers));

        // 3本が少しずつずれて離れても、3つの点を残す。
        Assert.True(pad.Update(Frame(1000, (1, 11, 21), (2, 31, 21), (3, 51, 21))));
        Assert.True(pad.Update(Frame(1011, (2, 32, 22), (3, 52, 22))));
        Assert.True(pad.Update(Frame(1022, (3, 53, 23))));
        Assert.Equal(1, pad.Fingers);
        Assert.True(pad.Update(TouchFrame.Empty(1033)));
        Assert.Equal((false, 0), (pad.Touching, pad.Fingers));
        Assert.Equal([new Point2(11, 21), new Point2(32, 22), new Point2(53, 23)], pad.Points.OrderBy(p => p.X));
    }

    [Fact]
    public void FingerLiftedLongBefore_IsNotKept_AndNextTouchStartsFresh()
    {
        var pad = new LivePad();
        pad.Update(Frame(0, (1, 10, 10), (2, 20, 10)));
        pad.Update(Frame(500, (1, 12, 10)));
        pad.Update(TouchFrame.Empty(510));
        Assert.Equal([new Point2(12, 10)], pad.Points);

        pad.Update(Frame(520, (5, 80, 40)));
        pad.Update(TouchFrame.Empty(530));
        Assert.Equal([new Point2(80, 40)], pad.Points);
    }

    // 同じデータと、触れていない間のデータでは、描き直さない。
    [Fact]
    public void NothingNew_NeedsNoRedraw()
    {
        var pad = new LivePad();
        var frame = Frame(0, (1, 10, 10));
        Assert.True(pad.Update(frame));
        Assert.False(pad.Update(frame));
        Assert.True(pad.Update(TouchFrame.Empty(10)));
        Assert.False(pad.Update(TouchFrame.Empty(20)));
    }
}

/// <summary>触れている指の大きさの文のテスト。</summary>
public class TouchSizesTests
{
    private static TouchFrame Frame(params (double X, double Size, bool Down)[] fingers) =>
        new(0, fingers.Select((f, i) => new TouchContact(i, f.X, 50, f.Size, f.Size, 10, 0, f.Down)).ToArray(), false);

    [Fact]
    public void ShowsEachFingerFromTheLeft_AndKeepsTheLargestAfterLift()
    {
        var sizes = new TouchSizes();
        Assert.False(sizes.Update(null));
        Assert.False(sizes.Update(TouchFrame.Empty(0))); // まだ一度も触れていない
        Assert.Equal("触れていません", sizes.Text);

        Assert.True(sizes.Update(Frame((80, 41.6, true), (20, 38, true))));
        Assert.Equal("38・42", sizes.Text);
        Assert.True(sizes.Update(Frame((80, 120, true), (20, 38, true))));
        Assert.True(sizes.Update(Frame((80, 9, true), (20, 0, false)))); // 離しかけの小さな値は残さない
        Assert.Equal("9", sizes.Text);
        Assert.True(sizes.Update(TouchFrame.Empty(0)));
        Assert.Equal("最大 120", sizes.Text);
        Assert.False(sizes.Update(TouchFrame.Empty(0)));

        // 次に触れたら、数え直す。
        sizes.Update(Frame((10, 30, true)));
        sizes.Update(TouchFrame.Empty(0));
        Assert.Equal("最大 30", sizes.Text);
    }

    [Fact]
    public void SameSizes_NeedNoRedraw()
    {
        var sizes = new TouchSizes();
        var frame = Frame((10, 30.2, true));
        Assert.True(sizes.Update(frame));
        Assert.False(sizes.Update(frame));
        Assert.False(sizes.Update(Frame((11, 30.4, true))));
    }
}

/// <summary>スライダーの目盛りと値の対応のテスト。</summary>
public class SliderScaleTests
{
    [Fact]
    public void Speed_MovesByTenth()
    {
        var scale = SliderScale.Of(SettingField.Of(typeof(ScrollSettings), nameof(ScrollSettings.Speed)));
        Assert.Equal((0.1, 5.0), (scale.ToValue(0), scale.ToValue(scale.Last)));
        Assert.Equal("1.0", scale.Text(1));
        Assert.Equal(1.0, scale.ToValue(scale.ToTick(1.0)));
        for (int tick = 0; tick <= scale.Last; tick++)
        {
            Assert.Equal(tick, scale.ToTick(scale.ToValue(tick)));
        }
    }

    [Fact]
    public void SpeedLimit_RightEndIsUnlimited()
    {
        var scale = SliderScale.SpeedLimit;
        Assert.Equal((100.0, 1500.0, 0.0), (scale.ToValue(0), scale.ToValue(14), scale.ToValue(scale.Last)));
        Assert.Equal((3, "400 mm/秒"), (scale.ToTick(400), scale.Text(400)));
        Assert.Equal((scale.Last, "制限なし"), (scale.ToTick(0), scale.Text(0)));
        Assert.Equal((0, 14), (scale.ToTick(30), scale.ToTick(1500)));
        for (int tick = 0; tick <= scale.Last; tick++)
        {
            Assert.Equal(tick, scale.ToTick(scale.ToValue(tick)));
        }
    }
}

/// <summary>「細かい判定の調整」に出す項目のテスト。</summary>
public class GestureTuningTests
{
    private static readonly string[] Taps = [nameof(TapClickSettings.TapMaxDurationMs), nameof(TapClickSettings.TapMaxMovementMm)];

    private static string[] Names(AppSettings s, params GestureKind[] kinds) =>
        GestureTuning.For(kinds, s).SelectMany(g => g.Items).Select(i => i.Field.Name).ToArray();

    // いままで変えられた項目は、すべて残っている。
    [Fact]
    public void EveryGesture_KeepsItsItems()
    {
        var s = new AppSettings();
        Assert.Equal(Taps, Names(s, GestureKind.OneFingerTap));
        Assert.Equal(Taps, Names(s, GestureKind.FourFingerTap));
        Assert.Equal([.. Taps, nameof(TapClickSettings.DoubleTapWindowMs)], Names(s, GestureKind.TwoFingerDoubleTap));
        Assert.Equal([.. Taps, nameof(TapClickSettings.TapDragWindowMs)], Names(s, GestureKind.TapToDrag));
        Assert.Equal(
            [
                nameof(ScrollSettings.StartThresholdMm), nameof(ScrollSettings.AxisLock), nameof(ScrollSettings.InertiaFriction),
                nameof(ScrollSettings.InertiaMinVelocity), nameof(ScrollSettings.WheelResolution), nameof(PinchSettings.DominanceRatio),
            ],
            Names(s, GestureKind.TwoFingerScroll));
        Assert.Equal(
            [nameof(SwipeSettings.TwoFingerFastSwipeMinSpeed), nameof(SwipeSettings.TwoFingerFastSwipeMinDistanceMm), nameof(SwipeSettings.TwoFingerFastSwipeMaxDurationMs)],
            Names(s, GestureKind.TwoFingerFastSwipe));
        Assert.Equal([nameof(SwipeSettings.ThresholdMm), nameof(PinchSettings.DominanceRatio)], Names(s, GestureKind.FourFingerSwipe));

        string[] drag = [nameof(ThreeFingerDragSettings.Button), nameof(ThreeFingerDragSettings.StartThresholdMm), nameof(PinchSettings.DominanceRatio)];
        Assert.Equal(drag, Names(s, GestureKind.ThreeFingerDrag));
        ThreeFingerMoves.Set(s, ThreeFingerMove.Swipe);
        Assert.Equal([nameof(SwipeSettings.ThresholdMm), nameof(PinchSettings.DominanceRatio)], Names(s, GestureKind.ThreeFingerSwipe));
        ThreeFingerMoves.Set(s, ThreeFingerMove.Off);
        Assert.Empty(Names(s, GestureKind.ThreeFingerDrag, GestureKind.ThreeFingerSwipe));
    }

    // ピンチは、いまの方式で効く項目だけを出す。方式を切り替えれば、どの項目にも届く。
    [Fact]
    public void Pinch_ShowsOnlyItemsThatMatter()
    {
        Assert.Empty(GestureTuning.PinchFields(ZoomMode.Disabled));
        Assert.Contains(nameof(PinchGestureSettings.WheelResolution), GestureTuning.PinchFields(ZoomMode.CtrlWheel));
        Assert.DoesNotContain(nameof(PinchGestureSettings.ZoomInKeys), GestureTuning.PinchFields(ZoomMode.CtrlWheel));
        Assert.DoesNotContain(nameof(PinchGestureSettings.StepsPerDoubling), GestureTuning.PinchFields(ZoomMode.TouchPinch));
        Assert.Contains(nameof(PinchGestureSettings.MaxMagnification), GestureTuning.PinchFields(ZoomMode.ScreenMagnification));

        var all = SettingField.Of(typeof(PinchGestureSettings)).Select(f => f.Name);
        var reachable = Enum.GetValues<ZoomMode>().SelectMany(GestureTuning.PinchFields)
            .Append(nameof(PinchGestureSettings.Enabled)).Append(nameof(PinchGestureSettings.Mode));
        Assert.Equal(all.Order(), reachable.Distinct().Order());
        Assert.Equal(Enum.GetValues<ZoomMode>().Order(), GestureCatalog.ZoomModes.Order());
    }

    // ドラッグで押すボタンの「なし」は、「使わない」と同じ意味になるので、ここでは選べない。
    [Fact]
    public void Values_FollowDisplayOrder_AndDragHasNoNone()
    {
        var s = new AppSettings();
        var button = GestureTuning.For([GestureKind.ThreeFingerDrag], s).SelectMany(g => g.Items).First(i => i.Field.Name == nameof(ThreeFingerDragSettings.Button));
        Assert.Equal([MouseButtonKind.Left, MouseButtonKind.Right, MouseButtonKind.Middle], button.Values.Cast<MouseButtonKind>());
        Assert.Contains(MouseButtonKind.None, button.Field.Values.Cast<MouseButtonKind>());

        Assert.Equal(GestureCatalog.ZoomModes, SettingField.Of(typeof(PinchGestureSettings), nameof(PinchGestureSettings.Mode)).Values.Cast<ZoomMode>());
        Assert.Empty(SettingField.Of(typeof(PinchGestureSettings), nameof(PinchGestureSettings.Sensitivity)).Values);
    }

    // 複数の操作で同じ設定を使うとき（スワイプとピンチの判定の比率など）は、1回だけ出す。
    [Fact]
    public void SharedItem_AppearsOnce()
    {
        var s = new AppSettings();
        var items = GestureTuning.For(Enum.GetValues<GestureKind>(), s).SelectMany(g => g.Items).ToList();
        Assert.Equal(items.Count, items.Select(i => (i.Owner(s), i.Field.Name)).Distinct().Count());
        Assert.Contains(items, i => ReferenceEquals(i.Owner(s), s.Pinch.TwoFinger) && i.Field.Name == nameof(PinchGestureSettings.Sensitivity));
        Assert.Contains(items, i => ReferenceEquals(i.Owner(s), s.Pinch.ThreeFinger) && i.Field.Name == nameof(PinchGestureSettings.Sensitivity));
    }

    // アプリ別では、変えているピンチの項目だけを出す。感度は登録の箱にあるので、ここには出さない。
    [Fact]
    public void ForApp_ShowsOnlyTheChangedPinches()
    {
        var s = new AppSettings();
        s.AppProfiles.Add(new AppProfile { Name = "ほか" });
        s.AppProfiles.Add(new AppProfile { OverrideTwoFingerPinch = true, TwoFingerPinch = new PinchGestureSettings { Mode = ZoomMode.CtrlWheel } });
        IReadOnlyList<TuningGroup> Groups() => GestureTuning.ForApp(x => x.AppProfiles[1], s);

        var two = Assert.Single(Groups());
        Assert.Equal("2本指ピンチ", two.Title);
        Assert.Equal(GestureTuning.PinchFields(ZoomMode.CtrlWheel).Skip(1), two.Items.Select(i => i.Field.Name));
        Assert.All(two.Items, i => Assert.Same(s.AppProfiles[1].TwoFingerPinch, i.Owner(s)));

        s.AppProfiles[1].OverrideThreeFingerPinch = true;
        Assert.Equal(["2本指ピンチ", "3本指ピンチ"], Groups().Select(g => g.Title));
        s.AppProfiles[1].TwoFingerPinch.Mode = ZoomMode.Disabled;
        s.AppProfiles[1].ThreeFingerPinch.Enabled = false;
        Assert.Empty(Groups());
    }
}

/// <summary>窓の項目と「すべての項目」の分類のテスト。</summary>
public class SettingSectionsTests
{
    [Fact]
    public void All_CoversEverySettingOnce()
    {
        var s = new AppSettings();
        var owners = typeof(AppSettings).GetProperties()
            .Where(p => p.PropertyType.IsClass && p.Name != nameof(AppSettings.AppProfiles))
            .Select(p => p.GetValue(s));
        Assert.Equal(owners, SettingSections.All.Select(x => x.Owner(s)));
        Assert.Equal(
            ["全般", "ポインタ", "スクロール", "端スクロール", "タップ / クリック", "ピンチ / ズーム", "スワイプ", "3本指ドラッグ", "クリックの感触", "誤タッチ防止", "接続"],
            SettingSections.All.Select(x => x.Title));
    }

    // 画面に出す項目は、もれなく1回ずつ、どれかのまとまりに入る。中の項目も、本物の設定につながっている。
    [Fact]
    public void Groups_CoverEveryFieldOnce()
    {
        var s = new AppSettings();
        static IEnumerable<(object Owner, string Name)> Leaves(object owner) => SettingField.Of(owner.GetType()).SelectMany(f =>
            f.HasFields ? Leaves(f.Property.GetValue(owner)!) : [(owner, f.Name)]);
        var expected = SettingSections.All.SelectMany(x => Leaves(x.Owner(s)))
            .Where(f => f is not { Owner: PinchGestureSettings, Name: nameof(PinchGestureSettings.Enabled) }); // 全体の設定では使わない値
        var shown = SettingSections.All.SelectMany(x => x.Groups()).SelectMany(g => g.Fields.Select(f => (g.Owner(s), f.Name)));
        Assert.Equal(expected, shown);
    }

    [Fact]
    public void Groups_SplitByCategoryAndNestedSettings()
    {
        static SettingSection Section(string title) => SettingSections.All.Single(x => x.Title == title);
        string[] Titles(string section) => [.. Section(section).Groups().Select(g => g.Title)];
        Assert.Equal(["2本指ピンチ", "3本指ピンチ", "ピンチ / ズーム（共通）"], Titles("ピンチ / ズーム"));
        Assert.Equal(["スワイプ", "2本指で払う", "3本指スワイプ", "4本指スワイプ"], Titles("スワイプ"));
        Assert.Equal(["タップ", "物理クリック"], Titles("タップ / クリック"));
        Assert.Equal(["右端で縦スクロール", "下端で横スクロール", "端スクロール（共通）"], Titles("端スクロール"));

        // 分類の説明は、いちばん上のまとまりだけに添える。
        var swipe = Section("スワイプ");
        Assert.Equal([swipe.Help, null, null, null], swipe.Groups().Select(g => g.Note));
    }

    [Fact]
    public void Find_PrefersPageAndIgnoresUnknownName()
    {
        Assert.Equal((WindowPage.General, null), SettingSections.Find("全般"));
        Assert.Equal((WindowPage.Diagnostics, null), SettingSections.Find("診断とログ"));
        Assert.Equal((WindowPage.AllSettings, "誤タッチ防止"), SettingSections.Find("誤タッチ防止") is { } x ? (x.Page, x.Section?.Title) : default);
        Assert.Null(SettingSections.Find("ない名前"));
    }
}

/// <summary>アプリ別の登録と、最初の状態に戻す操作のテスト。</summary>
public class SettingsEditsTests
{
    private static WindowsTouchpadState Windows(bool pinch) => new(new Dictionary<string, int> { [@"Status\Enabled"] = 1, ["ZoomEnabled"] = pinch ? 1 : 0 });

    [Fact]
    public void AddApp_CopiesPinchAndChangesOnlyTheMode()
    {
        var s = new AppSettings();
        s.Pinch.TwoFinger.Sensitivity = 2;
        Assert.Null(SettingsEdits.AddApp(s, "Ｌｉｇｈｔｒｏｏｍ.exe、 photoshop.exe"));

        var p = Assert.Single(s.AppProfiles);
        Assert.Equal(("Lightroom", true, true, false), (p.Name, p.Enabled, p.OverrideTwoFingerPinch, p.OverrideThreeFingerPinch));
        Assert.Equal(["lightroom", "photoshop"], p.ProcessNameList);
        Assert.Equal((ZoomMode.TouchPinch, 2.0), (p.TwoFingerPinch.Mode, p.TwoFingerPinch.Sensitivity));
        Assert.Equal(s.Pinch.ThreeFinger.Mode, p.ThreeFingerPinch.Mode);

        // 写しなので、登録のほうを変えても全体の設定は変わらない。
        p.TwoFingerPinch.Sensitivity = 3;
        Assert.Equal((2.0, ZoomMode.CtrlWheel), (s.Pinch.TwoFinger.Sensitivity, s.Pinch.TwoFinger.Mode));

        s.Pinch.TwoFinger.Mode = ZoomMode.TouchPinch;
        Assert.Null(SettingsEdits.AddApp(s, "chrome"));
        Assert.Equal(ZoomMode.CtrlWheel, s.AppProfiles[1].TwoFingerPinch.Mode);
    }

    [Fact]
    public void AddApp_ExplainsWhyItCannotAdd()
    {
        var s = new AppSettings();
        Assert.Contains("名前を入れて", SettingsEdits.AddApp(s, "  "));
        Assert.Contains("名前を入れて", SettingsEdits.AddApp(s, "，、"));
        Assert.Null(SettingsEdits.AddApp(s, "lightroom.exe"));
        Assert.Contains("もう登録されています", SettingsEdits.AddApp(s, "photoshop.exe, LIGHTROOM"));
        Assert.Single(s.AppProfiles);
    }

    [Fact]
    public void AppWarning_TellsWhenRegistrationHasNoEffect()
    {
        var p = new AppProfile { ProcessNames = "lightroom.exe", OverrideTwoFingerPinch = true };
        Assert.Null(SettingsEdits.AppWarning(p, true, Windows(pinch: false)));
        Assert.Contains("Windows が2本指ピンチを受け持っている", SettingsEdits.AppWarning(p, true, Windows(pinch: true)));
        Assert.Null(SettingsEdits.AppWarning(p, false, Windows(pinch: true)));   // PTP でなければ、いつもこのアプリが受け持つ

        p.OverrideTwoFingerPinch = false;
        Assert.Null(SettingsEdits.AppWarning(p, true, Windows(pinch: true)));
        p.ProcessNames = " , ";
        Assert.Contains("空なので", SettingsEdits.AppWarning(p, true, Windows(pinch: false)));
        p.Enabled = false;
        Assert.Null(SettingsEdits.AppWarning(p, true, Windows(pinch: false)));   // 自分でオフにした登録には、注意を出さない
    }

    [Fact]
    public void RestoreDefaults_KeepsOnlyTheLook()
    {
        var s = new AppSettings();
        s.General.GesturesLayout = GesturesLayout.ByFingerCount;
        s.General.StartWithWindows = true;
        s.Scroll.Speed = 3;
        ThreeFingerMoves.Set(s, ThreeFingerMove.Swipe);
        SettingsEdits.AddApp(s, "lightroom.exe");
        SettingsEdits.RestoreDefaults(s);

        var expected = new AppSettings();
        expected.General.GesturesLayout = GesturesLayout.ByFingerCount;
        Assert.Equal(SettingsSerializer.Serialize(expected), SettingsSerializer.Serialize(s));
    }
}

/// <summary>操作の行に添える一言のテスト。</summary>
public class GestureHintTests
{
    private static WindowsTouchpadState Windows(int swipe = 1, int tap = 1) =>
        new(new Dictionary<string, int> { [@"Status\Enabled"] = 1, ["ThreeFingerSlideEnabled"] = swipe, ["TwoFingerTapEnabled"] = tap });

    [Fact]
    public void ThreeFingers_WarnOnlyWhileWindowsAlsoSwipes()
    {
        var s = new AppSettings();
        var drag = GestureCatalog.Hint(GestureKind.ThreeFingerDrag, s, true, Windows());
        Assert.True(drag!.Warning);
        Assert.Contains("一緒に動きます", drag.Text);
        Assert.Contains("「3 本指ジェスチャ > スワイプ」を「なし」に", drag.Text);
        Assert.True(GestureCatalog.Hint(GestureKind.ThreeFingerPinch, s, true, Windows())!.Warning);
        Assert.Null(GestureCatalog.Hint(GestureKind.ThreeFingerDrag, s, true, Windows(swipe: 0)));
        Assert.Null(GestureCatalog.Hint(GestureKind.ThreeFingerPinch, s, true, Windows(swipe: 0)));
        Assert.Null(GestureCatalog.Hint(GestureKind.ThreeFingerDrag, s, false, Windows()));   // PTP でなければ重ならない

        ThreeFingerMoves.Set(s, ThreeFingerMove.Swipe);
        Assert.Contains("使われません", GestureCatalog.Hint(GestureKind.ThreeFingerSwipe, s, true, Windows())!.Text);
        ThreeFingerMoves.Set(s, ThreeFingerMove.Off);
        Assert.Null(GestureCatalog.Hint(GestureKind.ThreeFingerSwipe, s, true, Windows()));
        s.Pinch.ThreeFinger.Mode = ZoomMode.Disabled;
        Assert.Null(GestureCatalog.Hint(GestureKind.ThreeFingerPinch, s, true, Windows()));
    }

    [Fact]
    public void DoubleTap_ExplainsDelayOrDoubleRightClick()
    {
        var s = new AppSettings();
        Assert.Null(GestureCatalog.Hint(GestureKind.TwoFingerDoubleTap, s, true, Windows()));
        s.TapClick.TwoFingerDoubleTap = new ActionBinding(ActionType.ZoomReset);
        Assert.True(GestureCatalog.Hint(GestureKind.TwoFingerDoubleTap, s, true, Windows())!.Warning);
        var delay = GestureCatalog.Hint(GestureKind.TwoFingerDoubleTap, s, true, Windows(tap: 0));
        Assert.False(delay!.Warning);
        Assert.Contains("遅れ", delay.Text);
    }

    [Fact]
    public void ListSummary_TellsWhoOrWhat()
    {
        var s = new AppSettings();
        var all = new WindowsTouchpadState(new Dictionary<string, int> { [@"Status\Enabled"] = 1 });
        Assert.Equal("Windows が受け持つ", GestureCatalog.ListSummary(GestureKind.TwoFingerScroll, s, true, all));
        Assert.Equal("左ボタンでドラッグ", GestureCatalog.ListSummary(GestureKind.ThreeFingerDrag, s, true, all));
        Assert.Equal("スクロール（速さ 1.0）", GestureCatalog.ListSummary(GestureKind.TwoFingerScroll, s, false, all));

        // 押し込みクリックは、いまの割り当てを出す。
        s.TapClick.TwoFingerClick = MouseButtonKind.None;
        Assert.Equal("1本指: 左ボタン / 2本指: なし / 3本指: 中ボタン", GestureCatalog.ListSummary(GestureKind.PhysicalClick, s, false, all));
    }

    [Fact]
    public void Flick_ReadsAsOnePhrase()
    {
        var s = new AppSettings();
        Assert.Equal("左へ払うと進む", ActionText.OnFlick(SwipeDirection.Left, s.Swipe.TwoFingerLeft));
        Assert.Equal("右へ払うと戻る", ActionText.OnFlick(SwipeDirection.Right, s.Swipe.TwoFingerRight));
        Assert.Equal("左へ払う: 動作なし", ActionText.OnFlick(SwipeDirection.Left, new ActionBinding(ActionType.None)));
    }

    [Fact]
    public void WindowsNote_TellsWhereToChange()
    {
        Assert.Contains("カーソルの速度", GestureCatalog.WindowsNote(GestureKind.PointerMove, Windows()));
        Assert.Contains("「4 本指ジェスチャ > スワイプ」をオフ", GestureCatalog.WindowsNote(GestureKind.FourFingerSwipe, Windows()));
        Assert.Contains("読めない", GestureCatalog.WindowsNote(GestureKind.FourFingerSwipe, new WindowsTouchpadState(null)));
    }
}

/// <summary>文字で入れる設定項目（キー・16進・アプリの名前）のテスト。</summary>
public class SettingTextTests
{
    [Fact]
    public void Keys_AreShownAndTypedWithArrows()
    {
        var s = new PinchGestureSettings { ZoomInKeys = "Ctrl+Shift+Up" };
        var f = SettingField.Of(typeof(PinchGestureSettings), nameof(PinchGestureSettings.ZoomInKeys));
        Assert.Equal("Ctrl+Shift+↑", f.GetText(s));
        Assert.True(f.TryParseText(" Alt+→ ", out var value, out _));
        Assert.Equal(KeyChord.Parse("Alt+Right"), KeyChord.Parse(value));
        Assert.False(f.TryParseText("こわれた文字", out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Hex_IsCheckedAndMayBeEmpty()
    {
        var f = SettingField.Of(typeof(ClickFeelSettings), nameof(ClickFeelSettings.SilentOffReportHex));
        Assert.True(f.TryParseText("Ｆ２ 22 01", out var value, out _));
        Assert.Equal("F2 22 01", value);
        Assert.True(f.TryParseText(string.Empty, out value, out _));
        Assert.Equal(string.Empty, value);
        Assert.False(f.TryParseText("F2 ZZ", out _, out var error));
        Assert.Contains("16進", error);
    }

    // 設定の検証（SettingsValidator）が確かめる文字の項目は、画面でも同じように確かめる。
    [Fact]
    public void EveryCheckedText_HasItsFormat()
    {
        Type[] types = [typeof(ClickFeelSettings), typeof(PinchGestureSettings), typeof(ActionBinding), typeof(ScrollSettings), typeof(AppProfile)];
        var texts = types.SelectMany(SettingField.Of).Where(f => f.Type == typeof(string)).ToList();
        Assert.Equal(5, texts.Count(f => f.TextFormat == TextFormat.Hex));
        Assert.All(texts, f => Assert.Equal(
            f.Name.EndsWith("Hex", StringComparison.Ordinal) ? TextFormat.Hex :
            f.Name.EndsWith("Keys", StringComparison.Ordinal) ? TextFormat.Keys :
            f.Name.Contains("Process", StringComparison.Ordinal) ? TextFormat.AppNames : TextFormat.Plain,
            f.TextFormat));
    }

    [Fact]
    public void AppNames_AreTypedInAnyWidth()
    {
        var f = SettingField.Of(typeof(ScrollSettings), nameof(ScrollSettings.NotchWheelProcesses));
        Assert.True(f.TryParseText(" ｃｈｒｏｍｅ.exe、 b, ", out var value, out _));
        Assert.Equal("chrome.exe, b", value);
        Assert.True(f.TryParseText(" ", out value, out _));
        Assert.Equal(string.Empty, value);
    }
}

/// <summary>「診断とログ」に出す、ログの1行のテスト。</summary>
public class LogLineTests
{
    [Fact]
    public void Clock_AddsTheDateOnlyForOtherDays()
    {
        var e = new LogEntry(new DateTime(2026, 12, 12, 9, 5, 7), LogLevel.Info, "App", "始めました。");
        Assert.Equal("09:05:07", e.Clock(new DateTime(2026, 12, 12, 23, 59, 59)));
        Assert.Equal("12/12 09:05:07", e.Clock(new DateTime(2026, 12, 13, 0, 0, 1)));
    }

    [Fact]
    public void Message_IsOneLine_AndProblemsAreMarked()
    {
        var e = new LogEntry(DateTime.Now, LogLevel.Warning, "App", "1行目\r\n2行目\n3行目");
        Assert.Equal("1行目 2行目 3行目", e.OneLine);
        Assert.True(e.IsProblem);
        Assert.True((e with { Level = LogLevel.Error }).IsProblem);
        Assert.False((e with { Level = LogLevel.Info }).IsProblem);
    }
}
