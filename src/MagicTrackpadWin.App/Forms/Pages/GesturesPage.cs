using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.App.Forms.Pages;

/// <summary>
/// 「ジェスチャ」の画面。見せ方は3つ（本数で分ける・一覧・1枚に全部）で、中の行は同じもの。
/// 「一覧」だけは、動かない見出し・左の一覧・右の中身の3枚の面に分ける。
/// </summary>
internal sealed class GesturesPage : Page
{
    private static readonly GesturesLayout[] Layouts = [GesturesLayout.ByFingerCount, GesturesLayout.ListAndDetail, GesturesLayout.AllInOne];

    /// <summary>指の本数ごとの操作（表示順）。「3本指で動かす」はドラッグとスワイプを1つにしたもので、ドラッグで表す。</summary>
    private static readonly GestureKind[][] Kinds =
    [
        [GestureKind.PointerMove, GestureKind.PhysicalClick, GestureKind.OneFingerTap, GestureKind.TapToDrag, GestureKind.RightEdgeScroll, GestureKind.BottomEdgeScroll],
        [GestureKind.TwoFingerTap, GestureKind.TwoFingerScroll, GestureKind.TwoFingerPinch, GestureKind.TwoFingerFastSwipe, GestureKind.TwoFingerDoubleTap],
        [GestureKind.ThreeFingerDrag, GestureKind.ThreeFingerTap, GestureKind.ThreeFingerPinch],
        [GestureKind.FourFingerTap, GestureKind.FourFingerSwipe],
    ];

    private static readonly GestureKind[] Listed = [.. Kinds.SelectMany(k => k)];
    private static readonly Padding WholeRoom = new(30, 22, 30, 30);

    /// <summary>「一覧」の右側の余白。左の 4 は、キーボードで選んだ印のため。</summary>
    private static readonly Padding DetailRoom = new(4, 0, 30, 30);

    private readonly PageMemory _memory;
    private readonly GestureRows _rows;
    private readonly Sheet _head;
    private readonly Sheet _list;
    private readonly SegmentsPart _headLayouts;
    private readonly SegmentsPart _mainLayouts;
    private bool _listing;

    public GesturesPage(IShell shell, PageMemory memory)
        : base(shell)
    {
        _memory = memory;
        _rows = new GestureRows(shell, Kit, memory);
        _head = new Sheet(shell.Style) { Room = new Padding(30, 22, 30, 0), Visible = false, TabIndex = 0 };
        _list = new Sheet(shell.Style) { Room = new Padding(30, 0, 18, 30), Visible = false, TabIndex = 1 };
        Main.TabIndex = 2;
        _headLayouts = LayoutPicker();
        _mainLayouts = LayoutPicker();
        _head.Add(Kit.Title("ジェスチャ", _headLayouts));
        _list.Add(new PartBlock(shell.Style, KindList(), wide: true));
        var title = Kit.Title("ジェスチャ", _mainLayouts);
        var fingers = new PartBlock(shell.Style, new FingerTabs(shell.Style, () => memory.Fingers - 1, i => Show(() => memory.Fingers = i + 1)), wide: true) { After = 18 };
        title.When = () => !_listing;
        fingers.When = () => Now == GesturesLayout.ByFingerCount;
        Main.Add(title, fingers, new SlotBlock(shell.Style, Key, Contents));
        Controls.AddRange([_head, _list]);
    }

    private GesturesLayout Now => Host.Settings.General.GesturesLayout;

    public override void Sync()
    {
        _listing = Now == GesturesLayout.ListAndDetail;
        Main.Room = _listing ? DetailRoom : WholeRoom;
        if (_listing)
        {
            _head.Sync();
            _list.Sync();
        }

        _head.Visible = _list.Visible = _listing;
        PerformLayout();
        base.Sync();
    }

    protected override void Place(Rectangle area)
    {
        if (!_listing)
        {
            base.Place(area);
            return;
        }

        var s = Shell.Style;
        int list = Math.Clamp(area.Width - s.Px(30 + 18 + 34 + 300), s.Px(190), s.Px(250)) + s.Px(30) + s.Px(18);
        _head.Width = area.Width;
        _head.Height = _head.ContentHeight;
        _list.SetBounds(0, _head.Height, list, area.Height - _head.Height);
        Main.SetBounds(list, _head.Height, area.Width - list, area.Height - _head.Height);
    }

    private SegmentsPart LayoutPicker() =>
        new(Shell.Style, "見せ方", ["本数で分ける", "一覧", "1枚に全部"], () => Array.IndexOf(Layouts, Now), i => SetLayout(Layouts[i]), small: true);

    private void SetLayout(GesturesLayout layout)
    {
        Shell.ChangeLook(s => s.General.GesturesLayout = layout);
        Main.ScrollToTop();
        (_listing ? _headLayouts : _mainLayouts).FocusChecked(); // 押した区分ボタンは別の面のものに替わっていることがある
    }

    private GestureList KindList() => new(
        Shell.Style,
        [.. Kinds.SelectMany((kinds, i) => kinds.Select(k => new GestureListItem($"{i + 1}本指", GestureRows.NameOf(k))))],
        i => (GestureCatalog.ListSummary(Listed[i], Host.Settings, Host.SharingWithWindows, Host.WindowsTouchpad), _rows.IsByWindows(Listed[i])),
        () => Array.IndexOf(Listed, _memory.Kind),
        i => Show(() => _memory.Kind = Listed[i]));

    /// <summary>見る所（本数・操作）を変える。</summary>
    private void Show(Action pick)
    {
        pick();
        Shell.Turn();
        Sync();
        Main.ScrollToTop();
    }

    private string Key() => Now switch
    {
        GesturesLayout.ByFingerCount => $"fingers{_memory.Fingers}",
        GesturesLayout.AllInOne => "all",
        _ => $"list{_memory.Kind}",
    };

    private IReadOnlyList<Block> Contents() => Now switch
    {
        GesturesLayout.ByFingerCount => ByFingers(_memory.Fingers),
        GesturesLayout.AllInOne => Everything(),
        _ => Detail(_memory.Kind),
    };

    // ---- 本数で分ける ----

    private IReadOnlyList<Block> ByFingers(int fingers)
    {
        var kinds = Kinds[fingers - 1];
        IReadOnlyList<Block> byApp = fingers == 3
            ?
            [
                Kit.Group(ThreeFingerMoves.Title, _rows.ByApp(GestureKind.ThreeFingerDrag, RowLook.Large)),
                Kit.Group("そのほかの3本指", _rows.ByApp(GestureKind.ThreeFingerTap), _rows.ByApp(GestureKind.ThreeFingerPinch)),
            ]
            : [Kit.Group("このアプリが受け持つ操作", [.. kinds.Select(k => _rows.ByApp(k))])];
        var byWindows = new Group(Shell.Style, "Windows が受け持つ操作", [.. WindowsKinds(fingers).Select(k => _rows.ByWindows(k))])
        {
            Note = () => Host.WindowsTouchpad.Available
                ? "ここで変えたいときは、Windows の設定でその操作をオフにすると、上に移ります。"
                : "Windows の設定を読めないため、Windows が受け持っているとみなしています。",
            Side = _rows.OpenWindows(bold: true),
        };
        return [.. byApp, byWindows, .. _rows.Tuning($"fingers{fingers}", kinds)];
    }

    // ---- 1枚に全部 ----

    private IReadOnlyList<Block> Everything()
    {
        var lead = Kit.Lead(() => Host.WindowsTouchpad.Available
            ? "灰色の小さい行は Windows が受け持つ操作です。Windows の設定でその操作をオフにすると、ここで変えられます。"
            : "灰色の小さい行は Windows が受け持つ操作です。Windows の設定を読めないため、Windows が受け持っているとみなしています。");
        lead.When = () => Listed.Any(_rows.IsByWindows);
        return [lead, .. Enumerable.Range(1, Kinds.Length).SelectMany(All)];

        IEnumerable<Block> All(int fingers) =>
        [
            new Group(Shell.Style, $"{fingers}本指", [.. Kinds[fingers - 1].Select(k => _rows.ByApp(k)), .. WindowsKinds(fingers).Select(k => _rows.ByWindows(k, mark: true))]) { After = 6 },
            .. _rows.Tuning($"all{fingers}", Kinds[fingers - 1]),
        ];
    }

    // ---- 一覧 ----

    private IReadOnlyList<Block> Detail(GestureKind kind)
    {
        var help = new FigureHead(Shell.Style, () => _rows.FigureOf(kind), GestureRows.NameOf(kind), () => _rows.IsByWindows(kind) ? GestureCatalog.WindowsNote(kind, Host.WindowsTouchpad) : "このアプリが受け持っています。") { After = 16 };
        // 押し込みクリックは Windows にも変える所がないので、ボタンを出さない。
        var open = new PartBlock(Shell.Style, _rows.OpenWindows()) { When = () => _rows.IsByWindows(kind) && kind != GestureKind.PhysicalClick };
        return [help, open, Kit.Group(null, _rows.ByApp(kind, RowLook.Detail)), .. _rows.Tuning($"list{kind}", kind)];
    }

    /// <summary>Windows が受け持つことのある操作。3本指スワイプは、Windows が受け持っている間だけ1つの行になる。</summary>
    private static IEnumerable<GestureKind> WindowsKinds(int fingers) =>
        fingers == 3 ? [GestureKind.ThreeFingerTap, GestureKind.ThreeFingerSwipe] : Kinds[fingers - 1];
}
