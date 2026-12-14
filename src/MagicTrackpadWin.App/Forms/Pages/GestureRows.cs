using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Ui;

namespace MagicTrackpadWin.App.Forms.Pages;

/// <summary>操作の行の見せ方。</summary>
internal enum RowLook
{
    /// <summary>左に図を付ける。</summary>
    Card,

    /// <summary>図を大きくする（「本数で分ける」の「3本指で動かす」）。</summary>
    Large,

    /// <summary>図と操作の名前を省く（「一覧」の右側。すぐ上に図と名前があるため）。</summary>
    Detail,
}

/// <summary>
/// ジェスチャの操作1つぶんの行を作る。「ジェスチャ」の3つの見せ方で、同じ行を使う。
/// どの操作も「本アプリの行」と「Windows の行」を両方作っておき、いまの担当で出し分ける。
/// </summary>
internal sealed class GestureRows(IShell shell, PageKit kit, PageMemory memory)
{
    /// <summary>1行目の図と間隔の幅。2行目からは、このぶん下げてひと組に見せる（拡大率100%のとき）。</summary>
    private const int FigureIndent = 84 + 16;

    private UiStyle Style => shell.Style;

    private AppSettings Settings => shell.Host.Settings;

    /// <summary>画面での名前。「3本指で動かす」は、ドラッグで表す。</summary>
    public static string NameOf(GestureKind kind) => kind == GestureKind.ThreeFingerDrag ? ThreeFingerMoves.Title : GestureCatalog.Get(kind).Label;

    /// <summary>いま Windows が受け持っているか。</summary>
    public bool IsByWindows(GestureKind kind) =>
        GestureCatalog.Owner(kind, shell.Host.SharingWithWindows, shell.Host.WindowsTouchpad) == GestureOwner.Windows;

    /// <summary>図と、指を灰色にするか。「3本指で動かす」は、選んでいる動きに合わせる。</summary>
    public (GestureShape Shape, bool Gray) FigureOf(GestureKind kind) => kind != GestureKind.ThreeFingerDrag
        ? (GestureFigure.ShapeOf(kind), IsByWindows(kind))
        : ThreeFingerMoves.Get(Settings) switch
        {
            ThreeFingerMove.Drag => (GestureShape.Drag3, false),
            ThreeFingerMove.Swipe => (GestureShape.Swipe3, false),
            _ => (GestureShape.Tap3, true),
        };

    /// <summary>［Windows の設定を開く］のボタン。</summary>
    public ButtonPart OpenWindows(ButtonLook look = ButtonLook.Plain, bool bold = false) =>
        new(Style, "Windows の設定を開く", Dialogs.OpenWindowsTouchpadSettings, look, bold);

    /// <summary>本アプリが受け持っているときの行。</summary>
    public RowSet ByApp(GestureKind kind, RowLook look = RowLook.Card)
    {
        var rows = RowsOf(kind, look);
        if (look == RowLook.Card)
        {
            if (rows[0] is Row first)
            {
                first.Figure = GestureFigure.ShapeOf(kind);
            }

            foreach (var row in rows.Skip(1))
            {
                row.Indent = FigureIndent;
            }
        }

        return new RowSet(Style, rows) { When = () => !IsByWindows(kind) };
    }

    /// <summary>Windows が受け持っているときの、低い行。</summary>
    /// <param name="mark">右の端に「Windows が受け持つ」と書くか（本アプリの行と同じ箱に並べるとき）。</param>
    public Row ByWindows(GestureKind kind, bool mark = false) =>
        new(Style, GestureCatalog.Get(kind).Label, mark ? [new Piece("Windows が受け持つ")] : null, quiet: true)
        {
            ByWindows = true,
            Figure = GestureFigure.ShapeOf(kind),
            When = () => IsByWindows(kind),
        };

    /// <summary>これらの操作のうち、本アプリが受け持つものの「細かい判定の調整」。</summary>
    /// <param name="place">開いているかを覚えておくための、場所の名前。</param>
    public IReadOnlyList<Block> Tuning(string place, params IReadOnlyList<GestureKind> kinds) =>
        kit.Tuning(memory, place, () => GestureTuning.For([.. kinds.Where(k => !IsByWindows(k))], Settings));

    private IReadOnlyList<RowBlock> RowsOf(GestureKind kind, RowLook look)
    {
        bool detail = look == RowLook.Detail;
        string name = GestureCatalog.Get(kind).Label;
        return kind switch
        {
            GestureKind.PointerMove =>
            [
                .. Head(),
                kit.Slide("ポインタの速さ", s => s.Pointer, nameof(PointerSettings.Speed)),
                kit.Slide("加速", s => s.Pointer, nameof(PointerSettings.Acceleration), "指を速く動かしたときに、移動量を増やす度合いです。"),
            ],
            GestureKind.PhysicalClick =>
            [
                .. Head(),
                Press("1本指で押し込んだとき", s => s.TapClick.OneFingerClick, (s, v) => s.TapClick.OneFingerClick = v),
                Press("2本指で押し込んだとき", s => s.TapClick.TwoFingerClick, (s, v) => s.TapClick.TwoFingerClick = v),
                Press("3本指で押し込んだとき", s => s.TapClick.ThreeFingerClick, (s, v) => s.TapClick.ThreeFingerClick = v),
                kit.Switch("右下の隅を押し込んだら右クリック", s => s.TapClick.BottomRightCornerRightClick, (s, on) => s.TapClick.BottomRightCornerRightClick = on),
            ],
            GestureKind.OneFingerTap => [Tap(s => s.TapClick.OneFingerTap)],
            GestureKind.TwoFingerTap => [Tap(s => s.TapClick.TwoFingerTap)],
            GestureKind.ThreeFingerTap => [Tap(s => s.TapClick.ThreeFingerTap)],
            GestureKind.FourFingerTap => [Tap(s => s.TapClick.FourFingerTap)],
            GestureKind.TwoFingerDoubleTap => [Tap(s => s.TapClick.TwoFingerDoubleTap)],
            GestureKind.TapToDrag => [kit.Pick(Label("動作"), ["左ボタンでドラッグ", "動作なし"], s => s.TapClick.TapToDrag ? 0 : 1, (s, i) => s.TapClick.TapToDrag = i == 0)],
            GestureKind.RightEdgeScroll => EdgeRows(Label("使う"), s => s.EdgeScroll.Right, "右の端を、1本指で上下になぞります。"),
            GestureKind.BottomEdgeScroll => EdgeRows(Label("使う"), s => s.EdgeScroll.Bottom, "下の端を、1本指で左右になぞります。"),
            GestureKind.TwoFingerScroll => ScrollRows(Label("使う")),
            GestureKind.TwoFingerPinch =>
            [
                Zoom(s => s.Pinch.TwoFinger),
                kit.Button("アプリごとの方式", "アプリ別を開く", () => shell.Open(WindowPage.Apps), "決めたアプリを使っている間だけ、別の方式にできます。"),
            ],
            GestureKind.ThreeFingerPinch => [Zoom(s => s.Pinch.ThreeFinger)],
            GestureKind.TwoFingerFastSwipe =>
            [
                kit.Switch(Label("使う"), s => s.Swipe.TwoFingerFastSwipe, (s, on) => s.Swipe.TwoFingerFastSwipe = on, under: [.. Flick(SwipeDirection.Left), .. Flick(SwipeDirection.Right, before: 12.5)]),
            ],
            GestureKind.ThreeFingerDrag => MoveRows(look),
            GestureKind.FourFingerSwipe => [.. Head(), .. SwipeRows(4)],
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "本アプリの行がない操作です。"),
        };

        string Label(string brief) => detail ? brief : name;

        // 設定が何行もある操作の、名前だけの行。「一覧」では、すぐ上に名前があるので付けない。
        RowBlock[] Head() => detail ? [] : [kit.Plain(name)];

        Row Tap(Func<AppSettings, ActionBinding> of) => kit.Action(Label("動作"), of, note: () => HintOf(kind));

        Row Zoom(Func<AppSettings, PinchGestureSettings> of) => kit.Choice(
            Label("ズームの方式"),
            GestureCatalog.ZoomModes,
            s => of(s).Mode,
            (s, v) => of(s).Mode = v,
            () => HintOf(kind) ?? (of(Settings).Mode == ZoomMode.Disabled ? null : new Note($"ズームの感度 {of(Settings).Sensitivity:0.0}")));
    }

    private Row Press(string label, Func<AppSettings, MouseButtonKind> get, Action<AppSettings, MouseButtonKind> set) =>
        kit.Choice(label, [MouseButtonKind.Left, MouseButtonKind.Right, MouseButtonKind.Middle, MouseButtonKind.None], get, set);

    private Piece[] Flick(SwipeDirection direction, double? before = null) => kit.ActionPieces(
        $"{JapaneseEnumConverter.GetLabel(direction)}へ払う",
        s => s.Swipe.Get(2, direction),
        ChoiceLook.QuietSmall,
        b => ActionText.OnFlick(direction, b),
        before);

    private IReadOnlyList<RowBlock> EdgeRows(string label, Func<AppSettings, EdgeStripSettings> of, string how)
    {
        IReadOnlyList<RowBlock> details =
        [
            kit.Choice(
                "動き方",
                Enum.GetValues<EdgeScrollMotion>(),
                s => of(s).Motion,
                (s, v) => of(s).Motion = v,
                () => of(Settings).Motion == EdgeScrollMotion.Auto
                    ? new Note("マウスのホイールを押し込んだときと同じです。触れた場所から離すほど速く進み、戻すと止まります。")
                    : null),
            kit.Slide("スクロールの速さ", of, nameof(EdgeStripSettings.Speed)),
        ];
        foreach (var row in details)
        {
            row.When = () => of(Settings).Enabled;
        }

        return [kit.Switch(label, s => of(s).Enabled, (s, on) => of(s).Enabled = on, () => new Note(how + "なぞっている間、ポインタは動きません。")), .. details];
    }

    private IReadOnlyList<RowBlock> ScrollRows(string label)
    {
        IReadOnlyList<RowBlock> details =
        [
            kit.Slide("スクロールの速さ", s => s.Scroll, nameof(ScrollSettings.Speed), "指を動かした量に対するスクロール量です。"),
            kit.Slide(
                "速さの上限",
                s => s.Scroll,
                nameof(ScrollSettings.SpeedLimitMmPerSec),
                "指を速く動かしたときに、スクロールが急に速くなりすぎないよう抑えます（指を離したあとの勢いも同じ上限で抑えます）。",
                SliderScale.SpeedLimit),
            kit.Switch("ナチュラルスクロール（指と同じ向きに内容が動く）", s => s.Scroll.NaturalScrolling, (s, on) => s.Scroll.NaturalScrolling = on),
            kit.Switch("指を離したあとも勢いで少し流れる（慣性）", s => s.Scroll.Inertia, (s, on) => s.Scroll.Inertia = on),
            kit.Switch("横にもスクロールする", s => s.Scroll.Horizontal, (s, on) => s.Scroll.Horizontal = on),
        ];
        foreach (var row in details)
        {
            row.When = () => Settings.Scroll.Enabled;
        }

        return [kit.Switch(label, s => s.Scroll.Enabled, (s, on) => s.Scroll.Enabled = on), .. details];
    }

    /// <summary>「3本指で動かす」。ドラッグ・スワイプ・使わないを選ぶ行と、選んだ動きの設定。</summary>
    private IReadOnlyList<RowBlock> MoveRows(RowLook look)
    {
        var pick = new SegmentsPart(
            Style,
            ThreeFingerMoves.Title,
            ["ドラッグ", "スワイプ", "使わない"],
            () => (int)ThreeFingerMoves.Get(Settings),
            i => shell.Change(s => ThreeFingerMoves.Set(s, (ThreeFingerMove)i)));
        var head = new PickRow(Style, pick, () => ThreeFingerMoves.Help(Settings), () => HintOf(GestureKind.ThreeFingerDrag), OpenWindows(ButtonLook.Link))
        {
            Label = look == RowLook.Card ? ThreeFingerMoves.Title : string.Empty,
            Large = look == RowLook.Large,
            Figure = look == RowLook.Detail ? null : () => FigureOf(GestureKind.ThreeFingerDrag),
        };
        IReadOnlyList<RowBlock> drag =
        [
            kit.Slide("移動の速さ", s => s.ThreeFingerDrag, nameof(ThreeFingerDragSettings.Speed)),
            kit.Slide("加速", s => s.ThreeFingerDrag, nameof(ThreeFingerDragSettings.Acceleration)),
            kit.Switch("指を1本離したらドロップする", s => s.ThreeFingerDrag.DropWhenFingerLifted, (s, on) => s.ThreeFingerDrag.DropWhenFingerLifted = on),
        ];
        var swipe = SwipeRows(3);
        foreach (var row in drag)
        {
            row.When = () => ThreeFingerMoves.Get(Settings) == ThreeFingerMove.Drag;
        }

        foreach (var row in swipe)
        {
            row.When = () => ThreeFingerMoves.Get(Settings) == ThreeFingerMove.Swipe;
        }

        return [head, .. drag, .. swipe];
    }

    /// <summary>払った向きごとの動作。</summary>
    private IReadOnlyList<RowBlock> SwipeRows(int fingers) =>
        [.. Enum.GetValues<SwipeDirection>().Select(d => kit.Action($"{JapaneseEnumConverter.GetLabel(d)}へ払う", s => s.Swipe.Get(fingers, d), ChoiceLook.Quiet))];

    private Note? HintOf(GestureKind kind) =>
        GestureCatalog.Hint(kind, Settings, shell.Host.SharingWithWindows, shell.Host.WindowsTouchpad) is { } hint ? new Note(hint.Text, hint.Warning) : null;
}
