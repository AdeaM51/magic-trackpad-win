namespace MagicTrackpadWin.Core.Config;

/// <summary>「細かい判定の調整」の1項目。</summary>
/// <param name="Owner">設定のうち、この項目が入っている部分を取り出す関数。</param>
public sealed record TuningItem(Func<AppSettings, object> Owner, SettingField Field)
{
    /// <summary>列挙の項目で選べる値。ドラッグで押すボタンの「なし」は、「3本指で動かす」の「使わない」と同じになるので出さない。</summary>
    public IReadOnlyList<Enum> Values => Field.Name == nameof(ThreeFingerDragSettings.Button)
        ? [.. Field.Values.Where(v => !v.Equals(MouseButtonKind.None))]
        : Field.Values;
}

/// <summary>「細かい判定の調整」のまとまり。</summary>
/// <param name="Note">まとまりの名前の下に添える説明。なければ null。</param>
public sealed record TuningGroup(string Title, string? Note, IReadOnlyList<TuningItem> Items);

/// <summary>
/// 操作ごとに、「細かい判定の調整」で変えられる項目を決める。
/// ここに出さない項目（ふだん変えないもの、今の方式では効かないもの）も、「すべての項目」では変えられる。
/// </summary>
public static class GestureTuning
{
    private static readonly GestureKind[] Taps =
        [GestureKind.OneFingerTap, GestureKind.TwoFingerTap, GestureKind.ThreeFingerTap, GestureKind.FourFingerTap, GestureKind.TwoFingerDoubleTap, GestureKind.TapToDrag];

    /// <summary>操作の集まりに対する項目。同じ項目は1回だけ出す。</summary>
    /// <param name="kinds">本アプリが受け持つ操作。</param>
    public static IReadOnlyList<TuningGroup> For(IReadOnlyCollection<GestureKind> kinds, AppSettings s)
    {
        var groups = new List<TuningGroup>();
        var seen = new HashSet<(object, string)>();

        void Add(string title, string? note, params (Func<AppSettings, object> Owner, string Name)[] items)
        {
            var list = items.Where(i => seen.Add((i.Owner(s), i.Name)))
                .Select(i => new TuningItem(i.Owner, SettingField.Of(i.Owner(s).GetType(), i.Name)))
                .ToArray();
            if (list.Length > 0)
            {
                groups.Add(new TuningGroup(title, note, list));
            }
        }

        if (kinds.Contains(GestureKind.ThreeFingerDrag) || kinds.Contains(GestureKind.ThreeFingerSwipe))
        {
            switch (ThreeFingerMoves.Get(s))
            {
                case ThreeFingerMove.Drag:
                    Add(ThreeFingerMoves.Title, null, (Drag, nameof(ThreeFingerDragSettings.Button)), (Drag, nameof(ThreeFingerDragSettings.StartThresholdMm)), (Pinch, nameof(PinchSettings.DominanceRatio)));
                    break;
                case ThreeFingerMove.Swipe:
                    Add(ThreeFingerMoves.Title, null, (Swipe, nameof(SwipeSettings.ThresholdMm)), (Pinch, nameof(PinchSettings.DominanceRatio)));
                    break;
            }
        }

        if (kinds.Contains(GestureKind.ThreeFingerPinch))
        {
            Add(GestureCatalog.Get(GestureKind.ThreeFingerPinch).Label, null, PinchItems(x => x.Pinch.ThreeFinger, s));
        }

        if (kinds.Contains(GestureKind.TwoFingerFastSwipe))
        {
            Add(
                GestureCatalog.Get(GestureKind.TwoFingerFastSwipe).Label,
                "Chrome と Edge は、2本指の横の動きで自分でも「戻る」「進む」をするため、二重に戻ることがあります。",
                (Swipe, nameof(SwipeSettings.TwoFingerFastSwipeMinSpeed)),
                (Swipe, nameof(SwipeSettings.TwoFingerFastSwipeMinDistanceMm)),
                (Swipe, nameof(SwipeSettings.TwoFingerFastSwipeMaxDurationMs)));
        }

        if (kinds.Contains(GestureKind.TwoFingerScroll))
        {
            Add(
                GestureCatalog.Get(GestureKind.TwoFingerScroll).Label,
                null,
                (Scroll, nameof(ScrollSettings.StartThresholdMm)),
                (Scroll, nameof(ScrollSettings.AxisLock)),
                (Scroll, nameof(ScrollSettings.InertiaFriction)),
                (Scroll, nameof(ScrollSettings.InertiaMinVelocity)),
                (Scroll, nameof(ScrollSettings.WheelResolution)),
                (Pinch, nameof(PinchSettings.DominanceRatio)));
        }

        if (kinds.Contains(GestureKind.TwoFingerPinch))
        {
            Add(GestureCatalog.Get(GestureKind.TwoFingerPinch).Label, null, PinchItems(x => x.Pinch.TwoFinger, s));
        }

        if (kinds.Contains(GestureKind.FourFingerSwipe))
        {
            Add(GestureCatalog.Get(GestureKind.FourFingerSwipe).Label, null, (Swipe, nameof(SwipeSettings.ThresholdMm)), (Pinch, nameof(PinchSettings.DominanceRatio)));
        }

        bool right = kinds.Contains(GestureKind.RightEdgeScroll) && s.EdgeScroll.Right.Enabled;
        bool bottom = kinds.Contains(GestureKind.BottomEdgeScroll) && s.EdgeScroll.Bottom.Enabled;
        if (right)
        {
            Add(GestureCatalog.Get(GestureKind.RightEdgeScroll).Label, null, (x => x.EdgeScroll.Right, nameof(EdgeStripSettings.WidthMm)));
        }

        if (bottom)
        {
            Add(GestureCatalog.Get(GestureKind.BottomEdgeScroll).Label, null, (x => x.EdgeScroll.Bottom, nameof(EdgeStripSettings.WidthMm)));
        }

        if (right || bottom)
        {
            var items = new List<(Func<AppSettings, object>, string)>();
            if ((right && s.EdgeScroll.Right.Motion == EdgeScrollMotion.Follow) || (bottom && s.EdgeScroll.Bottom.Motion == EdgeScrollMotion.Follow))
            {
                // オートスクロールは、向きが決まっていて慣性もないので、なぞった分だけ動く端があるときだけ出す。
                items.Add((Edge, nameof(EdgeScrollSettings.NaturalScrolling)));
                items.Add((Edge, nameof(EdgeScrollSettings.Inertia)));
            }

            items.Add((Edge, nameof(EdgeScrollSettings.StartThresholdMm)));
            Add("端スクロール（共通）", null, [.. items]);
        }

        if (kinds.Any(Taps.Contains))
        {
            var items = new List<(Func<AppSettings, object>, string)> { (Tap, nameof(TapClickSettings.TapMaxDurationMs)), (Tap, nameof(TapClickSettings.TapMaxMovementMm)) };
            if (kinds.Contains(GestureKind.TwoFingerDoubleTap))
            {
                items.Add((Tap, nameof(TapClickSettings.DoubleTapWindowMs)));
            }

            if (kinds.Contains(GestureKind.TapToDrag))
            {
                items.Add((Tap, nameof(TapClickSettings.TapDragWindowMs)));
            }

            Add("タップ", null, [.. items]);
        }

        return groups;
    }

    /// <summary>アプリ別の登録で変えているピンチの項目。感度は、登録の箱のほうに出すので入れない。</summary>
    /// <param name="of">設定のうち、この登録を取り出す関数。</param>
    public static IReadOnlyList<TuningGroup> ForApp(Func<AppSettings, AppProfile> of, AppSettings s)
    {
        (GestureKind Kind, bool Changed, Func<AppSettings, PinchGestureSettings> Owner)[] pinches =
        [
            (GestureKind.TwoFingerPinch, of(s).OverrideTwoFingerPinch, x => of(x).TwoFingerPinch),
            (GestureKind.ThreeFingerPinch, of(s).OverrideThreeFingerPinch, x => of(x).ThreeFingerPinch),
        ];
        return pinches.Where(p => p.Changed && p.Owner(s).Enabled)
            .Select(p => new TuningGroup(GestureCatalog.Get(p.Kind).Label, null, Items(p.Owner)))
            .Where(g => g.Items.Count > 0)
            .ToArray();

        IReadOnlyList<TuningItem> Items(Func<AppSettings, PinchGestureSettings> owner) =>
            PinchFields(owner(s).Mode)
                .Where(name => name != nameof(PinchGestureSettings.Sensitivity))
                .Select(name => new TuningItem(owner, SettingField.Of(typeof(PinchGestureSettings), name)))
                .ToArray();
    }

    /// <summary>ピンチの設定のうち、その方式で効く項目（感度は先頭）。「動作なし」なら空。</summary>
    public static IReadOnlyList<string> PinchFields(ZoomMode mode)
    {
        if (mode == ZoomMode.Disabled)
        {
            return [];
        }

        var names = new List<string> { nameof(PinchGestureSettings.Sensitivity), nameof(PinchGestureSettings.ThresholdMm), nameof(PinchGestureSettings.InvertDirection) };
        switch (mode)
        {
            case ZoomMode.ScreenMagnification:
                names.Add(nameof(PinchGestureSettings.MaxMagnification));
                break;
            case ZoomMode.TouchPinch:
                names.Add(nameof(PinchGestureSettings.TouchSpreadPx));
                break;
            default:
                if (mode == ZoomMode.CustomKeys)
                {
                    names.Add(nameof(PinchGestureSettings.ZoomInKeys));
                    names.Add(nameof(PinchGestureSettings.ZoomOutKeys));
                }

                names.Add(nameof(PinchGestureSettings.StepsPerDoubling));
                names.Add(nameof(PinchGestureSettings.MaxStepsPerSecond));
                if (mode == ZoomMode.CtrlWheel)
                {
                    names.Add(nameof(PinchGestureSettings.WheelResolution));
                }

                break;
        }

        return names;
    }

    private static (Func<AppSettings, object>, string)[] PinchItems(Func<AppSettings, PinchGestureSettings> pinch, AppSettings s) =>
        PinchFields(pinch(s).Mode).Select(name => ((Func<AppSettings, object>)pinch, name)).ToArray();

    private static object Tap(AppSettings s) => s.TapClick;

    private static object Scroll(AppSettings s) => s.Scroll;

    private static object Edge(AppSettings s) => s.EdgeScroll;

    private static object Pinch(AppSettings s) => s.Pinch;

    private static object Swipe(AppSettings s) => s.Swipe;

    private static object Drag(AppSettings s) => s.ThreeFingerDrag;
}
