using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Connection;
using MagicTrackpadWin.Core.Gestures;
using MagicTrackpadWin.Core.Input;
using MagicTrackpadWin.Core.Ui;

namespace MagicTrackpadWin.Core.Tests;

/// <summary>アクセント色から作る色のテスト。</summary>
public class AccentPaletteTests
{
    // 見本（緑）の値。計算で作った色が、見本と見分けがつかない範囲に入ることを確かめる。
    [Theory]
    [InlineData("#40840A")]
    [InlineData("#3F840A")]
    public void Green_MatchesMockup(string accent)
    {
        var p = AccentPalette.From(Rgb.FromHex(accent));
        AssertNear("#E9F1E2", p.Weak);
        AssertNear("#2B5C05", p.WeakText);
        AssertNear("#35700A", p.Hover);
        Assert.Equal(Rgb.White, p.OnAccent);
    }

    // 明るい黄・水色から暗い紺・黒まで、どの色でも文字が読める。
    [Theory]
    [InlineData("#FFB900")]
    [InlineData("#00B7C3")]
    [InlineData("#0078D4")]
    [InlineData("#E81123")]
    [InlineData("#767676")]
    [InlineData("#001133")]
    [InlineData("#FFFFFF")]
    [InlineData("#000000")]
    public void AnyAccent_StaysReadable(string accent)
    {
        var p = AccentPalette.From(Rgb.FromHex(accent));
        Assert.True(Rgb.Contrast(p.WeakText, p.Weak) >= 4.5, $"薄い地の文字が読めない: {p}");
        Assert.True(Rgb.Contrast(p.OnAccent, p.Accent) >= 3, $"アクセント色の上の文字が読めない: {p}");
    }

    [Fact]
    public void Rgb_ParsesHexAndRegistryValue()
    {
        Assert.Equal(new Rgb(0x3F, 0x84, 0x0A), Rgb.FromAbgr(0xFF0A843F));   // Windows の AccentColor の並び（ABGR）
        Assert.Equal("#3F840A", Rgb.FromAbgr(0xFF0A843F).ToString());
        Assert.Equal(21, Rgb.Contrast(Rgb.White, Rgb.Black), 3);
        Assert.Throws<FormatException>(() => Rgb.FromHex("緑"));
    }

    private static void AssertNear(string expected, Rgb actual)
    {
        var e = Rgb.FromHex(expected);
        int diff = new[] { e.R - actual.R, e.G - actual.G, e.B - actual.B }.Max(Math.Abs);
        Assert.True(diff <= 3, $"見本 {e} に対して {actual}（差 {diff}）");
    }
}

/// <summary>通知領域のアイコンの寸法のテスト。</summary>
public class TrayIconGeometryTests
{
    [Fact]
    public void Size28_IsExactlyTheMockup()
    {
        var g = TrayIconGeometry.For(28);
        Assert.Equal(2, g.Stroke);
        Assert.Equal(new Box(2, 5, 24, 18), g.Frame);
        Assert.Equal(4, g.FrameRadius, 6);
        Assert.Equal([new Dot(8.5, 16), new Dot(14, 12), new Dot(19.5, 16)], g.Fingers);
        Assert.Equal(2.3, g.FingerRadius, 6);
        Assert.Equal([new Box(10, 10, 3, 8), new Box(15, 10, 3, 8)], g.PauseBars);
        Assert.Equal((new Dot(5, 24), new Dot(23, 4)), g.Slash);
        Assert.Equal(new Dot(20.5, 19.5), g.Badge);
        Assert.Equal(6.5, g.BadgeRadius, 6);
        Assert.Equal(8.2, g.BadgeCutRadius, 6);
    }

    // 100%・125%・150%・175%・200%・250%・300% の通知領域と、そのほかの半端な大きさ。
    [Theory]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(20)]
    [InlineData(21)]
    [InlineData(24)]
    [InlineData(28)]
    [InlineData(32)]
    [InlineData(35)]
    [InlineData(40)]
    [InlineData(48)]
    [InlineData(64)]
    public void AnySize_EdgesSitOnPixelsAndShapeIsSymmetric(int size)
    {
        var g = TrayIconGeometry.For(size);
        double left = g.Frame.X - (g.Stroke / 2.0), top = g.Frame.Y - (g.Stroke / 2.0);
        double right = g.Frame.Right + (g.Stroke / 2.0), bottom = g.Frame.Bottom + (g.Stroke / 2.0);
        Assert.All([left, top, right, bottom], v => Assert.Equal(Math.Round(v), v, 9));
        Assert.True(left >= 1 && top >= 1 && right <= size - 1 && bottom <= size - 1);
        Assert.Equal(left, size - right, 9);
        Assert.Equal(top, size - bottom, 9);
        Assert.True(g.Frame.Width > g.Frame.Height);

        // 指の点は、枠の内側に、左右対称に収まる。
        Assert.Equal(size / 2.0, g.Fingers[1].X, 9);
        Assert.Equal(g.Fingers[1].X - g.Fingers[0].X, g.Fingers[2].X - g.Fingers[1].X, 9);
        Assert.All(g.Fingers, f =>
        {
            Assert.True(f.X - g.FingerRadius >= left + g.Stroke && f.X + g.FingerRadius <= right - g.Stroke);
            Assert.True(f.Y - g.FingerRadius >= top + g.Stroke && f.Y + g.FingerRadius <= bottom - g.Stroke);
        });
        Assert.True(g.Fingers[1].X - g.Fingers[0].X > g.FingerRadius * 2, "点どうしがくっつかない");

        // 一時停止の棒も画素の境目に乗る。
        Assert.All(g.PauseBars, b => Assert.All([b.X, b.Y, b.Right, b.Bottom], v => Assert.Equal(Math.Round(v), v, 9)));
        Assert.Equal(g.PauseBars[0].X, size - g.PauseBars[1].Right, 9);
        Assert.True(g.PauseBars[1].X - g.PauseBars[0].Right >= 1);
        Assert.True(g.PauseBars[0].Y >= top + g.Stroke && g.PauseBars[0].Bottom <= bottom - g.Stroke);

        // 注意の印は、はみ出さない。
        Assert.True(g.Badge.X + g.BadgeRadius <= size && g.Badge.Y + g.BadgeRadius <= size);
    }

    [Fact]
    public void TooSmall_IsRejected() => Assert.Throws<ArgumentOutOfRangeException>(() => TrayIconGeometry.For(4));
}

/// <summary>状態（接続中・一時停止・未接続・注意）と文言のテスト。</summary>
public class AppStatusTests
{
    private static AppStatusInput Input(
        ConnectionState state = ConnectionState.Active,
        bool paused = false,
        long frames = 0,
        bool mouse = false,
        double now = 0,
        bool reconnect = true,
        TrackpadLink link = TrackpadLink.Usb) =>
        new(state, paused, "Magic Trackpad", link, frames, mouse, reconnect, now);

    [Fact]
    public void Connected_ShowsModelAndLink()
    {
        var s = new AppStatusTracker().Update(Input());
        Assert.Equal(new AppStatus(AppStatusKind.Connected, "接続中", "Magic Trackpad（USB）", "接続中（USB）"), s);
        Assert.Equal("Magic Trackpad（Bluetooth）", new AppStatusTracker().Update(Input(link: TrackpadLink.Bluetooth)).Detail);
        Assert.Equal("トラックパッド", AppStatusTracker.DeviceName(null, TrackpadLink.Unknown));
    }

    [Fact]
    public void Paused_WinsOverConnection()
    {
        var t = new AppStatusTracker();
        Assert.Equal(AppStatusKind.Paused, t.Update(Input(paused: true)).Kind);
        Assert.Equal("一時停止中（USB）", t.Update(Input(paused: true)).Line);
        Assert.Equal("一時停止中（未接続）", t.Update(Input(ConnectionState.Searching, paused: true)).Line);
    }

    [Theory]
    [InlineData(ConnectionState.Searching, true, "トラックパッドを探しています")]
    [InlineData(ConnectionState.Opening, true, "トラックパッドを探しています")]
    [InlineData(ConnectionState.Initializing, true, "トラックパッドを探しています")]
    [InlineData(ConnectionState.WaitingRetry, true, "トラックパッドを探しています")]
    [InlineData(ConnectionState.Suspended, true, "スリープ中です")]
    [InlineData(ConnectionState.Stopped, false, "自動でつなぎ直さない設定です")]
    public void Disconnected_ExplainsWhatItIsDoing(ConnectionState state, bool reconnect, string detail)
    {
        var s = new AppStatusTracker().Update(Input(state, reconnect: reconnect));
        Assert.Equal((AppStatusKind.Disconnected, "未接続", detail), (s.Kind, s.Title, s.Detail));
        Assert.Contains(detail, s.Line);
    }

    [Fact]
    public void Attention_NeedsTwentySecondsWithoutDataWhileUsedAsMouse()
    {
        var t = new AppStatusTracker();
        Assert.Equal(AppStatusKind.Connected, t.Update(Input(mouse: true, now: 0)).Kind);
        Assert.Equal(AppStatusKind.Connected, t.Update(Input(mouse: true, now: 19_000)).Kind);
        Assert.Equal(AppStatusKind.Connected, t.Update(Input(mouse: false, now: 60_000)).Kind);   // 触っていないだけなら出さない
        Assert.Equal(AppStatusKind.Attention, t.Update(Input(mouse: true, now: 61_000)).Kind);
        Assert.Equal(AppStatusKind.Attention, t.Update(Input(mouse: false, now: 70_000)).Kind);    // 出たり消えたりしない
        Assert.Equal(AppStatusKind.Connected, t.Update(Input(frames: 1, now: 71_000)).Kind);       // 届いたら消える
        Assert.Equal(AppStatusKind.Connected, t.Update(Input(frames: 1, mouse: true, now: 200_000)).Kind);
    }

    [Fact]
    public void Attention_IsJudgedAgainAfterReconnect()
    {
        var t = new AppStatusTracker();
        t.Update(Input(frames: 0, now: 0));
        t.Update(Input(frames: 500, now: 1_000));
        t.Update(Input(ConnectionState.Searching, frames: 500, now: 2_000));
        Assert.Equal(AppStatusKind.Connected, t.Update(Input(frames: 500, mouse: true, now: 3_000)).Kind);
        // つなぎ直したあとに1つも届かなければ、前の接続で届いていても注意を出す。
        Assert.Equal(AppStatusKind.Attention, t.Update(Input(frames: 500, mouse: true, now: 24_000)).Kind);
        Assert.Equal(AppStatusKind.Disconnected, t.Update(Input(ConnectionState.Searching, frames: 500, mouse: true, now: 25_000)).Kind);
        Assert.Equal(AppStatusKind.Connected, t.Update(Input(frames: 500, mouse: true, now: 26_000)).Kind);
    }

    [Fact]
    public void LostNotice_DependsOnLink()
    {
        Assert.Contains("USB", AppStatusTracker.LostNotice(TrackpadLink.Usb));
        Assert.Contains("Bluetooth", AppStatusTracker.LostNotice(TrackpadLink.Bluetooth));
        Assert.Equal(AppStatusKind.Disconnected, AppStatus.Starting.Kind);
    }
}

/// <summary>3本指の「ドラッグ・スワイプ・使わない」のテスト。</summary>
public class ThreeFingerMoveTests
{
    [Fact]
    public void Default_IsDrag_AndOldSettingsKeepTheirMeaning()
    {
        Assert.Equal(ThreeFingerMove.Drag, ThreeFingerMoves.Get(new AppSettings()));

        // 新しい項目がない今までの設定ファイル: ドラッグがオフならスワイプのまま動く。
        var old = SettingsSerializer.Deserialize("""{ "SchemaVersion": 3, "ThreeFingerDrag": { "Enabled": false }, "Swipe": { "ThreeFingerUp": { "Type": "MiddleClick" } } }""");
        Assert.Equal(ThreeFingerMove.Swipe, ThreeFingerMoves.Get(old));
        Assert.Equal(ActionType.MiddleClick, old.Swipe.ThreeFingerUp.Type);

        // ボタンが「なし」のドラッグは何もしないので、ドラッグとはみなさない。
        var none = new AppSettings();
        none.ThreeFingerDrag.Button = MouseButtonKind.None;
        Assert.Equal(ThreeFingerMove.Swipe, ThreeFingerMoves.Get(none));
    }

    [Fact]
    public void Set_KeepsAssignmentsWhenSwitchingBackAndForth()
    {
        var s = new AppSettings();
        s.ThreeFingerDrag.Button = MouseButtonKind.Middle;
        s.ThreeFingerDrag.Speed = 2.5;
        s.Swipe.ThreeFingerUp = new ActionBinding(ActionType.MiddleClick);
        foreach (var move in new[] { ThreeFingerMove.Swipe, ThreeFingerMove.Off, ThreeFingerMove.Drag, ThreeFingerMove.Off, ThreeFingerMove.Swipe, ThreeFingerMove.Drag })
        {
            ThreeFingerMoves.Set(s, move);
            Assert.Equal(move, ThreeFingerMoves.Get(s));
        }

        Assert.Equal(MouseButtonKind.Middle, s.ThreeFingerDrag.Button);
        Assert.Equal(2.5, s.ThreeFingerDrag.Speed);
        Assert.Equal(ActionType.MiddleClick, s.Swipe.ThreeFingerUp.Type);

        // ボタンが「なし」のままドラッグを選んだら、左ボタンにする（選んだのに何も起きない状態を作らない）。
        s.ThreeFingerDrag.Button = MouseButtonKind.None;
        ThreeFingerMoves.Set(s, ThreeFingerMove.Drag);
        Assert.Equal(MouseButtonKind.Left, s.ThreeFingerDrag.Button);
    }

    [Fact]
    public void MenuSwitch_OffThenOn_ComesBackToDrag()
    {
        var s = new AppSettings();
        ThreeFingerMoves.Set(s, ThreeFingerMove.Swipe);
        Assert.Equal("オフの間は3本指スワイプが使えます", ThreeFingerMoves.MenuHelp(s));
        ThreeFingerMoves.Set(s, ThreeFingerMove.Off);
        Assert.Equal("いまは3本指を使わない設定です", ThreeFingerMoves.MenuHelp(s));
        ThreeFingerMoves.Set(s, ThreeFingerMove.Drag);
        Assert.Equal(ThreeFingerMove.Drag, ThreeFingerMoves.Get(s));
    }

    [Fact]
    public void Help_MatchesMockup()
    {
        var s = new AppSettings();
        Assert.Equal("左ボタンを押したまま動かすのと同じ動きです。ドラッグとスワイプは、どちらか一方だけ使えます。", ThreeFingerMoves.Help(s));
        ThreeFingerMoves.Set(s, ThreeFingerMove.Swipe);
        Assert.StartsWith("払った向きごとに、決めた動きをします。", ThreeFingerMoves.Help(s));
        ThreeFingerMoves.Set(s, ThreeFingerMove.Off);
        Assert.StartsWith("3本指で動かしても何も起きません。", ThreeFingerMoves.Help(s));
    }

    [Fact]
    public void Summary_TellsTheChosenMove()
    {
        var s = new AppSettings();
        Assert.Equal("左ボタンでドラッグ", ThreeFingerMoves.Summary(s));
        ThreeFingerMoves.Set(s, ThreeFingerMove.Swipe);
        Assert.StartsWith("スワイプ（上: タスクビュー / 下: デスクトップを表示", ThreeFingerMoves.Summary(s));
        ThreeFingerMoves.Set(s, ThreeFingerMove.Off);
        Assert.Equal("使わない", ThreeFingerMoves.Summary(s));
    }

    [Fact]
    public void Off_RecognizesNoMove_ButTapAndPinchStillWork()
    {
        var settings = new AppSettings();
        ThreeFingerMoves.Set(settings, ThreeFingerMove.Off);
        Assert.False(GestureCatalog.HasAction(GestureKind.ThreeFingerSwipe, settings));
        Assert.False(GestureCatalog.HasAction(GestureKind.ThreeFingerDrag, settings));

        var s = new TouchScript(settings);
        s.Move([(1, 50, 60, 80, 60), (2, 65, 60, 95, 60), (3, 80, 60, 110, 60)], steps: 15);
        s.Lift();
        Assert.Empty(s.Sink.Of<Swiped>());
        Assert.Empty(s.Sink.Of<ButtonChanged>());
        Assert.Empty(s.Sink.Of<Tapped>());

        s.Wait(1000);
        s.Frame((1, 50, 60), (2, 65, 60), (3, 80, 60));
        s.Frame((1, 50, 60), (2, 65, 60), (3, 80, 60));
        s.Lift();
        Assert.Equal(3, Assert.Single(s.Sink.Of<Tapped>()).Fingers);

        s.Wait(1000);
        s.Move([(1, 70, 50, 55, 40), (2, 90, 50, 105, 40), (3, 80, 65, 80, 80)], steps: 20);
        Assert.Single(s.Sink.Of<PinchStarted>());

        // 4本指スワイプには影響しない。
        var four = new TouchScript(settings);
        four.Move([(1, 50, 60, 30, 60), (2, 65, 60, 45, 60), (3, 80, 60, 60, 60), (4, 95, 60, 75, 60)], steps: 15);
        Assert.Equal(4, Assert.Single(four.Sink.Of<Swiped>()).Fingers);
    }

    [Fact]
    public void Off_LeftoverTwoFingersDoNotTurnIntoAnotherGesture()
    {
        // 3本指で払って1本だけ先に離れても、残りの2本を「2本指で払う」やスクロールと取り違えない。
        static TouchScript Flick(ThreeFingerMove move)
        {
            var settings = new AppSettings();
            settings.Swipe.TwoFingerFastSwipe = true;
            ThreeFingerMoves.Set(settings, move);
            var s = new TouchScript(settings);
            s.Move([(1, 100, 60, 80, 60), (2, 115, 60, 95, 60), (3, 130, 60, 110, 60)], steps: 6);
            s.Move([(1, 80, 60, 50, 60), (2, 95, 60, 65, 60)], steps: 8);
            s.Lift();
            return s;
        }

        var off = Flick(ThreeFingerMove.Off);
        Assert.Empty(off.Sink.Of<Swiped>());
        Assert.Empty(off.Sink.Of<Scrolled>());
        Assert.Equal(3, Assert.Single(Flick(ThreeFingerMove.Swipe).Sink.Of<Swiped>()).Fingers);

        // 指をすべて離したあとは、2本指の操作がふだんどおり使える。
        off.Wait(1000);
        off.Move([(1, 80, 60, 50, 60), (2, 95, 60, 65, 60)], steps: 8);
        off.Lift();
        Assert.Equal(2, Assert.Single(off.Sink.Of<Swiped>()).Fingers);
    }
}

/// <summary>「元に戻す」の履歴のテスト。</summary>
public class SettingsHistoryTests
{
    [Fact]
    public void Pop_ReturnsChangesOneByOne()
    {
        var h = new SettingsHistory();
        var s = new AppSettings();
        Assert.False(h.CanUndo);
        Assert.Null(h.Pop());

        h.Push(s);
        s.Scroll.Speed = 2;
        h.Push(s);
        s.Scroll.Speed = 3;

        Assert.Equal(2, h.Pop()!.Scroll.Speed);
        Assert.Equal(new AppSettings().Scroll.Speed, h.Pop()!.Scroll.Speed);
        Assert.False(h.CanUndo);
    }

    [Fact]
    public void Push_KeepsCopyAndForgetsOldest()
    {
        var h = new SettingsHistory(capacity: 2);
        var s = new AppSettings();
        foreach (double speed in new[] { 1.0, 2.0, 3.0 })
        {
            s.Pointer.Speed = speed;
            h.Push(s);
        }

        s.Pointer.Speed = 4;   // 積んだあとに変えても、積んだ写しは変わらない
        Assert.Equal(2, h.Count);
        Assert.Equal(3, h.Pop()!.Pointer.Speed);
        Assert.Equal(2, h.Pop()!.Pointer.Speed);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SettingsHistory(0));
    }

    [Fact]
    public void Rewrite_KeepsPauseAndLayoutOutOfUndo()
    {
        var h = new SettingsHistory();
        var s = new AppSettings();
        h.Push(s);
        s.Scroll.Speed = 2;

        // スクロールの速さを変えたあとで一時停止した。速さを戻しても、一時停止は続く。
        h.Rewrite(x => x.General.Enabled = false);
        var back = h.Pop()!;
        Assert.Equal(new AppSettings().Scroll.Speed, back.Scroll.Speed);
        Assert.False(back.General.Enabled);
    }

    [Fact]
    public void Change_ReturnsNullWhenNothingChanged_AndNeverTouchesTheOriginal()
    {
        var s = new AppSettings();
        Assert.Null(SettingsHistory.Change(s, x => x.General.Enabled = s.General.Enabled));

        var next = SettingsHistory.Change(s, x => x.Scroll.Speed = 99)!;
        Assert.Equal(5.0, next.Scroll.Speed);   // 範囲に収まる
        Assert.Equal(new AppSettings().Scroll.Speed, s.Scroll.Speed);
        Assert.Null(SettingsHistory.Change(next, x => x.Scroll.Speed = 100));   // 補正すると同じ値なら、変更なし
    }
}

/// <summary>ジェスチャの履歴の文言のテスト。</summary>
public class GestureNarratorTests
{
    private static List<string> Lines(IEnumerable<GestureEvent> events)
    {
        var n = new GestureNarrator();
        return events.Select(n.Describe).Where(x => x?.History is not null).Select(x => x!.History!).ToList();
    }

    [Fact]
    public void RealTouches_MakeOneLinePerOperation()
    {
        var s = new TouchScript();
        s.Move([(1, 50, 60, 70, 60), (2, 65, 60, 85, 60), (3, 80, 60, 100, 60)], steps: 15);
        s.Lift();
        s.Wait(1000);
        s.Frame((1, 50, 60), (2, 65, 60), (3, 80, 60));
        s.Frame((1, 50, 60), (2, 65, 60), (3, 80, 60));
        s.Lift();
        s.Wait(1000);
        s.Move([(1, 50, 60, 30, 60), (2, 65, 60, 45, 60), (3, 80, 60, 60, 60), (4, 95, 60, 75, 60)], steps: 15);
        s.Lift();
        Assert.Equal(["3本指ドラッグ", "3本指タップ", "4本指スワイプ（左）"], Lines(s.Sink.Events));
    }

    [Fact]
    public void Pinch_ShowsTotalScaleAtTheEnd_AndNameAtTheStart()
    {
        var n = new GestureNarrator();
        Assert.Equal(new GestureNote("3本指ピンチ", null), n.Describe(new PinchStarted(3, default)));
        Assert.Null(n.Describe(new PinchUpdated(3, 0.1, Math.Log(1.62))));
        Assert.Equal("3本指ピンチ（1.62倍）", n.Describe(new PinchEnded(3))!.History);

        // 次のピンチに、前の倍率を持ち越さない。
        n.Describe(new PinchStarted(2, default));
        Assert.Equal("2本指ピンチ（1.00倍）", n.Describe(new PinchEnded(2))!.History);
    }

    [Fact]
    public void Scroll_IsOneLineAtTheEnd()
    {
        var n = new GestureNarrator();
        Assert.Equal(new GestureNote("2本指スクロール", null), n.Describe(new Scrolled(0, 10, false)));
        Assert.Null(n.Describe(new Scrolled(0, 10, false)));
        Assert.Equal("2本指スクロール", n.Describe(new ScrollEnded(true))!.History);
        Assert.Null(n.Describe(new Scrolled(0, 3, true)));   // 慣性の分は残さない
        Assert.Null(n.Describe(new ScrollEnded(false)));
        Assert.Null(n.Describe(new PointerMoved(1, 1)));
    }

    [Fact]
    public void Names_MatchMockup()
    {
        var n = new GestureNarrator();
        Assert.Equal(new GestureNote("2本指で払う", "2本指で払う（右）"), n.Describe(new Swiped(2, SwipeDirection.Right)));
        Assert.Equal("3本指スワイプ（上）", n.Describe(new Swiped(3, SwipeDirection.Up))!.History);
        Assert.Equal("2本指ダブルタップ", n.Describe(new DoubleTapped(2))!.History);
        Assert.Equal("3本指ドラッグ（中ボタン）", n.Describe(new ButtonChanged(MouseButtonKind.Middle, true, ButtonSource.ThreeFingerDrag))!.History);
        Assert.Equal("タップしてドラッグ", n.Describe(new ButtonChanged(MouseButtonKind.Left, true, ButtonSource.TapDrag))!.History);
        Assert.Equal("押し込みクリック（右ボタン）", n.Describe(new ButtonChanged(MouseButtonKind.Right, true))!.History);
        Assert.Null(n.Describe(new ButtonChanged(MouseButtonKind.Left, false, ButtonSource.ThreeFingerDrag)));
        Assert.Equal("12:41:26 3本指ドラッグ", new GestureHistoryEntry(new DateTime(2026, 12, 12, 12, 41, 26), "3本指ドラッグ").ToString());
    }

    [Fact]
    public void LiveText_ShowsFingersThenNameThenKeepsLast()
    {
        var t = new LiveGestureText();
        Assert.Equal(string.Empty, t.Update(0, null, 0));
        Assert.Equal("1本指", t.Update(1, null, 0));
        Assert.Equal("3本指", t.Update(3, null, 0));
        Assert.Equal("3本指", t.Update(2, null, 0));                 // 離し始めても、本数は減らさない
        Assert.Equal("3本指ドラッグ", t.Update(3, "3本指ドラッグ", 1));
        Assert.Equal("3本指ドラッグ", t.Update(0, "3本指ドラッグ", 1));   // 離したあとも残す
        Assert.Equal("2本指", t.Update(2, "3本指ドラッグ", 1));          // 次に触れたら本数から
        Assert.Equal("2本指スクロール", t.Update(2, "2本指スクロール", 2));
    }
}

/// <summary>動作とキーの書き方のテスト。</summary>
public class ActionTextTests
{
    [Theory]
    [InlineData("Alt+Right", "Alt+→", "進む")]
    [InlineData("alt+left", "Alt+←", "戻る")]
    [InlineData("Win+Tab", "Win+Tab", "タスクビュー")]
    [InlineData("Win+D", "Win+D", "デスクトップを表示")]
    [InlineData("Win+W", "Win+W", "ウィジェット")]
    [InlineData("Win+Ctrl+Right", "Ctrl+Win+→", "次のデスクトップ")]
    [InlineData("Ctrl+=", "Ctrl++", null)]
    [InlineData("Ctrl+numpadadd", "Ctrl+テンキー+", null)]
    [InlineData("ctrl+shift+f5", "Ctrl+Shift+F5", null)]
    [InlineData("こわれた文字", "こわれた文字", null)]
    [InlineData("", "", null)]
    public void Keys_AreReadable(string keys, string shown, string? meaning)
    {
        Assert.Equal(shown, ActionText.Keys(keys));
        Assert.Equal(meaning, ActionText.Meaning(keys));
    }

    [Fact]
    public void Describe_UsesMeaningWhenKnown()
    {
        Assert.Equal("タスクビュー（Win+Tab）", ActionText.Describe(new ActionBinding(ActionType.KeyChord, "Win+Tab")));
        Assert.Equal("Ctrl+Shift+F5", ActionText.Describe(new ActionBinding(ActionType.KeyChord, "Ctrl+Shift+F5")));
        Assert.Equal("キー入力（未設定）", ActionText.Describe(new ActionBinding(ActionType.KeyChord)));
        Assert.Equal("中クリック", ActionText.Describe(new ActionBinding(ActionType.MiddleClick, "Win+Tab")));
        Assert.Equal("動作なし", ActionText.Name(ActionType.None));
        Assert.Equal("進む", ActionText.Name(new ActionBinding(ActionType.KeyChord, "Alt+Right")));
        Assert.Equal("キー入力", ActionText.Name(new ActionBinding(ActionType.KeyChord, "Ctrl+F9")));
    }

    [Fact]
    public void EveryAction_HasShortUniqueName()
    {
        var names = Enum.GetValues<ActionType>().Select(ActionText.Name).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(names, n => Assert.True(n.Length is > 0 and <= 12, n));
    }

    [Fact]
    public void ShownKeys_CanBeTypedBack()
    {
        // キーの表示を押すと文字で編集できる。表示どおりに矢印を打っても読み取れること。
        string[] samples = ["Alt+Right", "Ctrl+Win+Left", "Win+Tab", "Ctrl+=", "Ctrl+-", "Ctrl+Shift+Up", "Alt+Down", "Ctrl+NumpadAdd", "Ctrl+NumpadSubtract", "Numpad5", "Shift+/", "BrowserBack", "F12", "Ctrl+0"];
        foreach (var keys in samples)
        {
            Assert.True(ActionText.TryParseKeys(ActionText.Keys(keys), out var typed, out var error), $"{keys}: {error}");
            Assert.Equal(KeyChord.Parse(keys), KeyChord.Parse(typed));
        }

        Assert.True(ActionText.TryParseKeys("Ａｌｔ ＋ →", out var wide, out _));
        Assert.Equal("Alt+→", ActionText.Keys(wide));
        Assert.False(ActionText.TryParseKeys("Ctrl+", out _, out var reason));
        Assert.Contains("キー", reason);
    }
}

/// <summary>設定項目の行を自動で作るための情報のテスト。</summary>
public class SettingFieldTests
{
    private static readonly Type[] Pages =
    [
        typeof(GeneralSettings), typeof(PointerSettings), typeof(ScrollSettings), typeof(TapClickSettings), typeof(PinchGestureSettings),
        typeof(PinchSettings), typeof(SwipeSettings), typeof(ThreeFingerDragSettings), typeof(ClickFeelSettings), typeof(PalmRejectionSettings),
        typeof(ConnectionSettings), typeof(AppProfile),
    ];

    [Fact]
    public void UnitIsSplitFromLabel()
    {
        var f = SettingField.Of(typeof(SwipeSettings), nameof(SwipeSettings.ThresholdMm));
        Assert.Equal(("判定距離", "mm", "スワイプ"), (f.Label, f.Unit, f.Group));
        Assert.Equal("4〜60 mm", f.RangeText);
        Assert.False(f.IsInteger);

        var ms = SettingField.Of(typeof(TapClickSettings), nameof(TapClickSettings.TapMaxDurationMs));
        Assert.Equal(("タップの最大時間", "ミリ秒"), (ms.Label, ms.Unit));
        Assert.True(ms.IsInteger);

        Assert.Equal(string.Empty, SettingField.Of(typeof(ScrollSettings), nameof(ScrollSettings.Speed)).Unit);
        Assert.Throws<ArgumentException>(() => SettingField.Of(typeof(ScrollSettings), "ない項目"));
    }

    [Fact]
    public void EveryNumber_HasLabelRangeAndUsableStep()
    {
        var fields = Pages.SelectMany(SettingField.Of).ToList();
        Assert.All(fields, f => Assert.False(string.IsNullOrWhiteSpace(f.Label)));
        Assert.All(fields.Where(f => f.IsNumber), f =>
        {
            Assert.NotNull(f.Min);
            Assert.NotNull(f.Max);
            Assert.True(f.Step > 0 && f.Step < f.Max - f.Min, f.Name);
        });
    }

    [Fact]
    public void TryParse_AcceptsFullWidthAndClampsToRange()
    {
        var f = SettingField.Of(typeof(SwipeSettings), nameof(SwipeSettings.ThresholdMm));
        Assert.True(f.TryParse("１２．５", out double v));
        Assert.Equal(12.5, v);
        Assert.True(f.TryParse(" 999 ", out v));
        Assert.Equal(60, v);
        Assert.False(f.TryParse("abc", out _));
        Assert.False(f.TryParse("", out _));
        Assert.False(f.TryParse("NaN", out _));

        var ms = SettingField.Of(typeof(TapClickSettings), nameof(TapClickSettings.TapMaxDurationMs));
        Assert.True(ms.TryParse("250.6", out v));
        Assert.Equal(251, v);
    }

    [Fact]
    public void GetAndSet_WorkOnIntAndDouble()
    {
        var s = new AppSettings();
        var mm = SettingField.Of(typeof(SwipeSettings), nameof(SwipeSettings.ThresholdMm));
        mm.SetNumber(s.Swipe, 20.25);
        Assert.Equal(20.25, s.Swipe.ThresholdMm);
        Assert.Equal("20.25", mm.Format(mm.GetNumber(s.Swipe)));

        var ms = SettingField.Of(typeof(TapClickSettings), nameof(TapClickSettings.TapMaxDurationMs));
        ms.SetNumber(s.TapClick, 301);
        Assert.Equal(301, s.TapClick.TapMaxDurationMs);
        Assert.Equal("301", ms.Format(ms.GetNumber(s.TapClick)));
        Assert.Equal(4.3, mm.Clamp(4.1 + 0.2));   // 足し算の端数を残さない
        Assert.Equal(4, mm.Clamp(0.5));           // 範囲の下限に収まる
    }
}
