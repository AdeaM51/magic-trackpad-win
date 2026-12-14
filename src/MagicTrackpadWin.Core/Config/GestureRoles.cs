using System.ComponentModel;
using MagicTrackpadWin.Core.Actions;

namespace MagicTrackpadWin.Core.Config;

/// <summary>ジェスチャを誰が処理するか（Windows のタッチパッド設定から自動で決まる）。</summary>
[TypeConverter(typeof(JapaneseEnumConverter))]
public enum GestureOwner
{
    [Description("Windows")] Windows,
    [Description("本アプリ")] App,
}

/// <summary>「ジェスチャ」の画面に並べるジェスチャの種類。</summary>
[TypeConverter(typeof(JapaneseEnumConverter))]
public enum GestureKind
{
    [Description("1本指で移動（ポインタ）")] PointerMove,
    [Description("押し込みクリック")] PhysicalClick,
    [Description("1本指タップ")] OneFingerTap,
    [Description("2本指タップ")] TwoFingerTap,
    [Description("3本指タップ")] ThreeFingerTap,
    [Description("4本指タップ")] FourFingerTap,
    [Description("2本指ダブルタップ")] TwoFingerDoubleTap,
    [Description("タップしてドラッグ")] TapToDrag,
    [Description("右端で縦スクロール")] RightEdgeScroll,
    [Description("下端で横スクロール")] BottomEdgeScroll,
    [Description("2本指スクロール")] TwoFingerScroll,
    [Description("2本指ピンチ")] TwoFingerPinch,
    [Description("3本指ピンチ")] ThreeFingerPinch,
    [Description("2本指で払う")] TwoFingerFastSwipe,
    [Description("3本指ドラッグ")] ThreeFingerDrag,
    [Description("3本指スワイプ")] ThreeFingerSwipe,
    [Description("4本指スワイプ")] FourFingerSwipe,
}

/// <summary>ジェスチャ1種類の説明（画面表示と Windows 側の設定との対応）。</summary>
/// <param name="Fingers">指の本数（画面の分類用）。</param>
/// <param name="WindowsSetting">Windows の 設定 &gt; Bluetooth とデバイス &gt; タッチパッド での項目名。null なら Windows に同じ機能がない（常に本アプリ）。</param>
/// <param name="IsFixed">PTP 接続時は Windows が必ず処理し、本アプリからは変えられない。</param>
public sealed record GestureInfo(GestureKind Kind, int Fingers, string? WindowsSetting, bool IsFixed)
{
    public string Label => JapaneseEnumConverter.GetLabel(Kind);
}

/// <summary>操作の行に添える一言。</summary>
/// <param name="Warning">注意の色で出すか（困ったことが起きる組み合わせ）。</param>
public sealed record GestureHint(string Text, bool Warning);

/// <summary>
/// ジェスチャの一覧（表示順）と、担当の決め方・注意文・動作の要約。
/// 担当は保存しない（v3 で廃止）。PTP 接続中は Windows のタッチパッド設定でオンの操作を Windows が、オフの操作を本アプリが処理する。
/// </summary>
public static class GestureCatalog
{
    public static IReadOnlyList<GestureInfo> Items { get; } =
    [
        new(GestureKind.PointerMove, 1, "（オフにできません）", true),
        new(GestureKind.PhysicalClick, 1, "（オフにできません）", true),
        new(GestureKind.OneFingerTap, 1, "タップ > 1 本の指でタップしてシングル クリックする", false),
        new(GestureKind.TapToDrag, 1, "タップ > 2 回タップしてドラッグすると複数選択", false),
        new(GestureKind.RightEdgeScroll, 1, "スクロールとズーム > シングルフィンガー スクロール", false),
        new(GestureKind.BottomEdgeScroll, 1, null, false),
        new(GestureKind.TwoFingerTap, 2, "タップ > 2 本の指でタップして右クリックする", false),
        new(GestureKind.TwoFingerScroll, 2, "スクロールとズーム > 2 本の指をドラッグしてスクロールする", false),
        new(GestureKind.TwoFingerPinch, 2, "スクロールとズーム > ピンチ操作によるズーム", false),
        new(GestureKind.TwoFingerFastSwipe, 2, null, false),
        new(GestureKind.TwoFingerDoubleTap, 2, null, false),
        new(GestureKind.ThreeFingerTap, 3, "3 本指ジェスチャ > タップ", false),
        new(GestureKind.ThreeFingerDrag, 3, null, false),
        new(GestureKind.ThreeFingerPinch, 3, null, false),
        new(GestureKind.ThreeFingerSwipe, 3, "3 本指ジェスチャ > スワイプ", false),
        new(GestureKind.FourFingerTap, 4, "4 本指ジェスチャ > タップ", false),
        new(GestureKind.FourFingerSwipe, 4, "4 本指ジェスチャ > スワイプ", false),
    ];

    public static GestureInfo Get(GestureKind kind) => Items.First(i => i.Kind == kind);

    /// <summary>
    /// そのジェスチャを誰が処理するか。
    /// PTP でない（旧方式）ときは Windows がタッチを処理しないため、すべて本アプリ。
    /// PTP 接続中: 固定のもの（ポインタ・押し込み）は Windows。Windows に同じ機能がないものは本アプリ。
    /// それ以外は Windows 側がオンなら Windows、オフなら本アプリ。Windows の設定を読めないときは二重に動かないよう Windows とみなす。
    /// 右端の縦スクロールだけは逆で、Windows が「右側」で受け持つと分かったときだけ Windows、ほかは本アプリ（この設定がない Windows が多いため）。
    /// </summary>
    public static GestureOwner Owner(GestureKind kind, bool precisionTouchpad, WindowsTouchpadState windows)
    {
        var info = Get(kind);
        if (!precisionTouchpad)
        {
            return GestureOwner.App;
        }

        if (info.IsFixed)
        {
            return GestureOwner.Windows;
        }

        if (info.WindowsSetting is null)
        {
            return GestureOwner.App;
        }

        return windows.IsOn(kind) == false ? GestureOwner.App : GestureOwner.Windows;
    }

    /// <summary>本アプリが処理する場合に、何かの動作が割り当てられているか（「動作なし」なら false）。</summary>
    public static bool HasAction(GestureKind kind, AppSettings s)
    {
        var tc = s.TapClick;
        var sw = s.Swipe;
        return kind switch
        {
            GestureKind.PointerMove => s.Pointer.Enabled,
            GestureKind.PhysicalClick => true,
            GestureKind.OneFingerTap => tc.OneFingerTap.Type != ActionType.None,
            GestureKind.TwoFingerTap => tc.TwoFingerTap.Type != ActionType.None,
            GestureKind.ThreeFingerTap => tc.ThreeFingerTap.Type != ActionType.None,
            GestureKind.FourFingerTap => tc.FourFingerTap.Type != ActionType.None,
            GestureKind.TwoFingerDoubleTap => tc.TwoFingerDoubleTap.Type != ActionType.None,
            GestureKind.TapToDrag => tc.TapToDrag,
            GestureKind.RightEdgeScroll => s.EdgeScroll.Right.Enabled,
            GestureKind.BottomEdgeScroll => s.EdgeScroll.Bottom.Enabled,
            GestureKind.TwoFingerScroll => s.Scroll.Enabled,
            GestureKind.TwoFingerPinch => s.Pinch.TwoFinger.Mode != ZoomMode.Disabled,
            GestureKind.ThreeFingerPinch => s.Pinch.ThreeFinger.Mode != ZoomMode.Disabled,
            GestureKind.TwoFingerFastSwipe => sw.TwoFingerFastSwipe && (sw.TwoFingerLeft.Type != ActionType.None || sw.TwoFingerRight.Type != ActionType.None),
            GestureKind.ThreeFingerDrag => s.ThreeFingerDrag.Enabled && s.ThreeFingerDrag.Button != MouseButtonKind.None,
            GestureKind.ThreeFingerSwipe => sw.ThreeFingerEnabled && new[] { sw.ThreeFingerUp, sw.ThreeFingerDown, sw.ThreeFingerLeft, sw.ThreeFingerRight }.Any(b => b.Type != ActionType.None),
            GestureKind.FourFingerSwipe => new[] { sw.FourFingerUp, sw.FourFingerDown, sw.FourFingerLeft, sw.FourFingerRight }.Any(b => b.Type != ActionType.None),
            _ => false,
        };
    }

    /// <summary>
    /// 操作の行に添える一言（なければ null）。Windows の操作との重なりは注意、知っておくとよいことは説明にする。
    /// 3本指の「ドラッグ・スワイプ・使わない」は、選んでいる動きについての注意になる。
    /// </summary>
    public static GestureHint? Hint(GestureKind kind, AppSettings s, bool precisionTouchpad, WindowsTouchpadState windows)
    {
        bool windowsSwipes = Owner(GestureKind.ThreeFingerSwipe, precisionTouchpad, windows) == GestureOwner.Windows;
        string toNone = $"Windows の設定の「{Get(GestureKind.ThreeFingerSwipe).WindowsSetting}」を「なし」にしてください。";
        switch (kind)
        {
            case GestureKind.ThreeFingerDrag or GestureKind.ThreeFingerSwipe when windowsSwipes:
                return ThreeFingerMoves.Get(s) switch
                {
                    ThreeFingerMove.Drag => new GestureHint("Windows の3本指スワイプも一緒に動きます。" + toNone, true),
                    ThreeFingerMove.Swipe => new GestureHint("いまは Windows が3本指スワイプを受け持っているため、ここの割り当ては使われません。使うには、" + toNone, true),
                    _ => null,
                };
            case GestureKind.ThreeFingerPinch when windowsSwipes && HasAction(kind, s):
                return new GestureHint("Windows の3本指スワイプも一緒に動きます。" + toNone, true);
            case GestureKind.TwoFingerDoubleTap when HasAction(kind, s):
                return Owner(GestureKind.TwoFingerTap, precisionTouchpad, windows) == GestureOwner.Windows
                    ? new GestureHint("Windows が2本指タップで右クリックを出すため、右クリックも2回出ます。", true)
                    : new GestureHint("2本指タップの右クリックが、少し遅れて出ます。", false);
            default:
                return null;
        }
    }

    /// <summary>Windows が受け持つ操作の説明（「一覧」で選んだとき）。</summary>
    public static string WindowsNote(GestureKind kind, WindowsTouchpadState windows)
    {
        var info = Get(kind);
        if (info.IsFixed)
        {
            return "この操作は Windows が必ず受け持つため、ここでは変えられません。" +
                (kind == GestureKind.PointerMove ? "速さは Windows の「カーソルの速度」で変えます。" : string.Empty);
        }

        return (windows.Available ? "いまは Windows が受け持っています。" : "Windows の設定を読めないため、Windows が受け持っているとみなしています。") +
            $"Windows の設定の「{info.WindowsSetting}」を{(kind == GestureKind.RightEdgeScroll ? "「右側」以外" : "オフ")}にすると、ここで変えられます。";
    }

    /// <summary>「一覧」の、名前の下に出す要約。3本指のドラッグは、スワイプと合わせた「3本指で動かす」を表す。</summary>
    public static string ListSummary(GestureKind kind, AppSettings s, bool precisionTouchpad, WindowsTouchpadState windows) =>
        Owner(kind, precisionTouchpad, windows) == GestureOwner.Windows ? "Windows が受け持つ" :
        kind == GestureKind.ThreeFingerDrag ? ThreeFingerMoves.Summary(s) : Summary(kind, s);

    /// <summary>「動作」欄に出す要約（本アプリが処理する場合の動作）。</summary>
    public static string Summary(GestureKind kind, AppSettings s)
    {
        if (!HasAction(kind, s) && kind is not GestureKind.PointerMove and not GestureKind.PhysicalClick)
        {
            return "動作なし";
        }

        return kind switch
        {
            GestureKind.PointerMove => "ポインタ移動",
            GestureKind.PhysicalClick => $"1本指: {Button(s.TapClick.OneFingerClick)} / 2本指: {Button(s.TapClick.TwoFingerClick)} / 3本指: {Button(s.TapClick.ThreeFingerClick)}",
            GestureKind.OneFingerTap => ActionText.Describe(s.TapClick.OneFingerTap),
            GestureKind.TwoFingerTap => ActionText.Describe(s.TapClick.TwoFingerTap),
            GestureKind.ThreeFingerTap => ActionText.Describe(s.TapClick.ThreeFingerTap),
            GestureKind.FourFingerTap => ActionText.Describe(s.TapClick.FourFingerTap),
            GestureKind.TwoFingerDoubleTap => ActionText.Describe(s.TapClick.TwoFingerDoubleTap),
            GestureKind.TapToDrag => "左ボタンでドラッグ",
            GestureKind.RightEdgeScroll => Edge("縦スクロール", s.EdgeScroll.Right),
            GestureKind.BottomEdgeScroll => Edge("横スクロール", s.EdgeScroll.Bottom),
            GestureKind.TwoFingerScroll => $"スクロール（速さ {s.Scroll.Speed:0.0}）",
            GestureKind.TwoFingerPinch => JapaneseEnumConverter.GetShortLabel(s.Pinch.TwoFinger.Mode) + PerAppSuffix(s),
            GestureKind.ThreeFingerPinch => JapaneseEnumConverter.GetShortLabel(s.Pinch.ThreeFinger.Mode),
            GestureKind.TwoFingerFastSwipe => $"左: {ActionText.Name(s.Swipe.TwoFingerLeft)} / 右: {ActionText.Name(s.Swipe.TwoFingerRight)}",
            GestureKind.ThreeFingerDrag => $"{JapaneseEnumConverter.GetLabel(s.ThreeFingerDrag.Button)}でドラッグ",
            GestureKind.ThreeFingerSwipe => Directions(s.Swipe, 3),
            GestureKind.FourFingerSwipe => Directions(s.Swipe, 4),
            _ => string.Empty,
        };

        static string Button(MouseButtonKind button) => JapaneseEnumConverter.GetLabel(button);

        static string Edge(string follow, EdgeStripSettings e) => $"{(e.Motion == EdgeScrollMotion.Auto ? "オートスクロール" : follow)}（速さ {e.Speed:0.0}）";

        static string Directions(SwipeSettings w, int n) =>
            $"上: {ActionText.Name(w.Get(n, SwipeDirection.Up))} / 下: {ActionText.Name(w.Get(n, SwipeDirection.Down))} / 左: {ActionText.Name(w.Get(n, SwipeDirection.Left))} / 右: {ActionText.Name(w.Get(n, SwipeDirection.Right))}";

        static string PerAppSuffix(AppSettings s)
        {
            int n = s.AppProfiles.Count(p => p.Enabled && p.OverrideTwoFingerPinch);
            return n == 0 ? string.Empty : $"（アプリ別 {n} 件）";
        }
    }

    /// <summary>ズーム方式の選択肢（表示順）。</summary>
    public static IReadOnlyList<ZoomMode> ZoomModes { get; } =
        [ZoomMode.CtrlWheel, ZoomMode.TouchPinch, ZoomMode.CtrlPlusMinus, ZoomMode.MagnifierKeys, ZoomMode.ScreenMagnification, ZoomMode.CustomKeys, ZoomMode.Disabled];
}

/// <summary>
/// Windows のタッチパッド設定（HKCU\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad）の読み取り結果。
/// 本アプリは読むだけで書き換えない。値がない項目は Windows の既定（オン）とみなす。
/// </summary>
public sealed class WindowsTouchpadState
{
    /// <summary>「シングルフィンガー スクロール」の値の名前（0 = 無効、1 = 左側、2 = 右側）。新しい Windows にだけある。</summary>
    public const string SingleFingerPanMode = "SingleFingerPanMode";
    private const int SingleFingerPanRight = 2;

    private readonly IReadOnlyDictionary<string, int> _values;

    /// <param name="values">値の名前 → 値。全体のオン/オフは "Status\Enabled"。読めなかった場合は null。</param>
    public WindowsTouchpadState(IReadOnlyDictionary<string, int>? values) => _values = values ?? new Dictionary<string, int>();

    /// <summary>設定を読めたか。</summary>
    public bool Available => _values.Count > 0;

    /// <summary>タッチパッド自体が Windows でオンか。</summary>
    public bool TouchpadEnabled => Flag(@"Status\Enabled");

    /// <summary>そのジェスチャが Windows 側でオンか（null = 読めない・Windows に同じ機能がない）。</summary>
    public bool? IsOn(GestureKind kind)
    {
        if (kind == GestureKind.RightEdgeScroll)
        {
            // ほかの項目と逆で、読めないときや値がないときは、Windows にこの機能がない（オフ）とみなす。
            return _values.TryGetValue(SingleFingerPanMode, out int side) && side == SingleFingerPanRight && TouchpadEnabled;
        }

        if (!Available)
        {
            return null;
        }

        bool on = kind switch
        {
            GestureKind.PointerMove or GestureKind.PhysicalClick => true,
            GestureKind.OneFingerTap => Flag("TapsEnabled"),
            GestureKind.TwoFingerTap => Flag("TapsEnabled") && Flag("TwoFingerTapEnabled"),
            GestureKind.ThreeFingerTap => Flag("ThreeFingerTapEnabled"),
            GestureKind.FourFingerTap => Flag("FourFingerTapEnabled"),
            GestureKind.TapToDrag => Flag("TapsEnabled") && Flag("TapAndDrag"),
            GestureKind.TwoFingerScroll => Flag("PanEnabled"),
            GestureKind.TwoFingerPinch => Flag("ZoomEnabled"),
            GestureKind.ThreeFingerSwipe => Flag("ThreeFingerSlideEnabled"),
            GestureKind.FourFingerSwipe => Flag("FourFingerSlideEnabled"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        return TouchpadEnabled && on;
    }

    /// <summary>読み取った値がまったく同じか（変更の検知用）。</summary>
    public bool SameAs(WindowsTouchpadState other) =>
        _values.Count == other._values.Count && _values.All(kv => other._values.TryGetValue(kv.Key, out int v) && v == kv.Value);

    /// <summary>Windows に同じ機能がないジェスチャでも例外にせず null を返す版。</summary>
    public bool? TryIsOn(GestureKind kind) => GestureCatalog.Get(kind).WindowsSetting is null ? null : IsOn(kind);

    // 値がなければ Windows の既定（オン）。0 ならオフ。3/4本指の項目は 0 =「なし」、それ以外 = 何かの動作。
    private bool Flag(string name) => !_values.TryGetValue(name, out int v) || v != 0;
}
