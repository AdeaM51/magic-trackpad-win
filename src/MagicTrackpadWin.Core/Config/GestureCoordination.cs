namespace MagicTrackpadWin.Core.Config;

/// <summary>
/// ジェスチャ処理に渡す実効設定を作る。
/// PTP ドライバー経由では Windows 自身もトラックパッドを処理するため、本アプリが同じ操作を出すと二重に動く。
/// そこで Windows のタッチパッド設定でオンの操作（<see cref="GestureCatalog.Owner"/> が Windows のもの）は、実効設定の上でオフにする。
/// <para>保存済みの設定は変えず、複製だけを変える。本アプリが処理する操作は、利用者の設定（「動作なし」を含む）をそのまま使う。</para>
/// </summary>
public static class GestureCoordination
{
    /// <summary>ジェスチャ処理に渡す実効設定を作る（常に複製を返す）。</summary>
    /// <param name="precisionTouchpad">今の受け取り方が PTP ドライバー経由か。</param>
    /// <param name="windows">Windows のタッチパッド設定（読むだけ）。</param>
    public static AppSettings Apply(AppSettings settings, bool precisionTouchpad, WindowsTouchpadState windows)
    {
        var s = settings.Clone();
        bool H(GestureKind k) => GestureCatalog.Owner(k, precisionTouchpad, windows) == GestureOwner.App;

        if (precisionTouchpad)
        {
            s.Pointer.Enabled = false;
            s.TapClick.OneFingerClick = MouseButtonKind.None;
            s.TapClick.TwoFingerClick = MouseButtonKind.None;
            s.TapClick.ThreeFingerClick = MouseButtonKind.None;
            s.TapClick.BottomRightCornerRightClick = false;
        }

        // タップは指の本数ごとの割り当てで決める（全体のオン/オフは使わない）。
        s.TapClick.TapToClick = true;
        s.EdgeScroll.Right.Enabled &= H(GestureKind.RightEdgeScroll);
        s.EdgeScroll.Bottom.Enabled &= H(GestureKind.BottomEdgeScroll);
        var none = new ActionBinding(ActionType.None);
        if (!H(GestureKind.OneFingerTap))
        {
            s.TapClick.OneFingerTap = none;
        }

        if (!H(GestureKind.TwoFingerTap))
        {
            s.TapClick.TwoFingerTap = none;
        }

        if (!H(GestureKind.ThreeFingerTap))
        {
            s.TapClick.ThreeFingerTap = none;
        }

        if (!H(GestureKind.FourFingerTap))
        {
            s.TapClick.FourFingerTap = none;
        }

        if (!H(GestureKind.TwoFingerDoubleTap))
        {
            s.TapClick.TwoFingerDoubleTap = none;
        }

        bool tapDrag = H(GestureKind.TapToDrag);
        s.TapClick.TapToDrag &= tapDrag;
        if (tapDrag && !s.TapClick.TapToDrag)
        {
            // Windows も本アプリも使わないなら、タップの直後の動きがドラッグと重なることはない。端スクロールを、タップの直後でも始められるようにする。
            s.TapClick.TapDragWindowMs = 0;
        }

        s.Scroll.Enabled &= H(GestureKind.TwoFingerScroll);

        // ピンチの「動作なし」は方式（Disabled）で表す。全体の Enabled は担当だけで決める。
        bool pinch2 = H(GestureKind.TwoFingerPinch), pinch3 = H(GestureKind.ThreeFingerPinch);
        s.Pinch.TwoFinger.Enabled = pinch2;
        s.Pinch.ThreeFinger.Enabled = pinch3;
        foreach (var p in s.AppProfiles)
        {
            p.OverrideTwoFingerPinch &= pinch2;
            p.OverrideThreeFingerPinch &= pinch3;
        }

        s.Swipe.TwoFingerFastSwipe &= H(GestureKind.TwoFingerFastSwipe);
        s.ThreeFingerDrag.Enabled &= H(GestureKind.ThreeFingerDrag) && s.ThreeFingerDrag.Button != MouseButtonKind.None;

        bool swipe3 = H(GestureKind.ThreeFingerSwipe), swipe4 = H(GestureKind.FourFingerSwipe);
        s.Swipe.Enabled = swipe3 || swipe4 || s.Swipe.TwoFingerFastSwipe;
        if (!swipe3)
        {
            s.Swipe.ThreeFingerUp = none;
            s.Swipe.ThreeFingerDown = none;
            s.Swipe.ThreeFingerLeft = none;
            s.Swipe.ThreeFingerRight = none;
        }

        if (!swipe4)
        {
            s.Swipe.FourFingerUp = none;
            s.Swipe.FourFingerDown = none;
            s.Swipe.FourFingerLeft = none;
            s.Swipe.FourFingerRight = none;
        }

        return s;
    }

    /// <summary>ログ表示用: 担当ごとのジェスチャ名の一覧（本アプリ担当で「動作なし」のものは別に出す）。</summary>
    public static string Describe(AppSettings settings, bool precisionTouchpad, WindowsTouchpadState windows)
    {
        var appItems = GestureCatalog.Items.Where(i => GestureCatalog.Owner(i.Kind, precisionTouchpad, windows) == GestureOwner.App).ToList();
        var app = appItems.Where(i => GestureCatalog.HasAction(i.Kind, settings)).Select(i => i.Label);
        var idle = appItems.Where(i => !GestureCatalog.HasAction(i.Kind, settings)).Select(i => i.Label);
        var win = GestureCatalog.Items.Where(i => GestureCatalog.Owner(i.Kind, precisionTouchpad, windows) == GestureOwner.Windows).Select(i => i.Label);
        return $"本アプリ: {Join(app)} / 本アプリ（動作なし）: {Join(idle)} / Windows: {Join(win)}";

        static string Join(IEnumerable<string> names)
        {
            var list = names.ToList();
            return list.Count == 0 ? "なし" : string.Join("・", list);
        }
    }
}
