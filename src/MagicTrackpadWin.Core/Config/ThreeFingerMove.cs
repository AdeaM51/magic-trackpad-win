namespace MagicTrackpadWin.Core.Config;

/// <summary>3本指で動かしたときの動き。ドラッグとスワイプは同時に使えないので、どれか1つを選ぶ。</summary>
public enum ThreeFingerMove
{
    Drag,
    Swipe,
    Off,
}

/// <summary>
/// 3本指の選択と、保存している設定（3本指ドラッグのオン・オフ、3本指スワイプのオン・オフ）の対応。
/// 選び直しても、ボタン・速さ・払った向きごとの割り当ては消さない。
/// </summary>
public static class ThreeFingerMoves
{
    /// <summary>画面での、この選択の名前。</summary>
    public const string Title = "3本指で動かす";

    public static ThreeFingerMove Get(AppSettings s) =>
        s.ThreeFingerDrag.Enabled && s.ThreeFingerDrag.Button != MouseButtonKind.None ? ThreeFingerMove.Drag :
        s.Swipe.ThreeFingerEnabled ? ThreeFingerMove.Swipe : ThreeFingerMove.Off;

    public static void Set(AppSettings s, ThreeFingerMove move)
    {
        s.ThreeFingerDrag.Enabled = move == ThreeFingerMove.Drag;
        if (move == ThreeFingerMove.Drag)
        {
            if (s.ThreeFingerDrag.Button == MouseButtonKind.None)
            {
                s.ThreeFingerDrag.Button = MouseButtonKind.Left;
            }

            return;
        }

        s.Swipe.ThreeFingerEnabled = move == ThreeFingerMove.Swipe;
    }

    /// <summary>画面の選択欄の下に出す説明。</summary>
    public static string Help(AppSettings s)
    {
        string what = Get(s) switch
        {
            ThreeFingerMove.Drag => $"{JapaneseEnumConverter.GetLabel(s.ThreeFingerDrag.Button)}を押したまま動かすのと同じ動きです。",
            ThreeFingerMove.Swipe => "払った向きごとに、決めた動きをします。",
            _ => "3本指で動かしても何も起きません。",
        };
        return what + "ドラッグとスワイプは、どちらか一方だけ使えます。";
    }

    /// <summary>一覧に出す要約。</summary>
    public static string Summary(AppSettings s) => Get(s) switch
    {
        ThreeFingerMove.Drag => GestureCatalog.Summary(GestureKind.ThreeFingerDrag, s),
        ThreeFingerMove.Swipe => $"スワイプ（{GestureCatalog.Summary(GestureKind.ThreeFingerSwipe, s)}）",
        _ => "使わない",
    };

    /// <summary>メニューの「3本指ドラッグ」の2行目。「使わない」を選んでいる間は、スワイプも使えないので文を変える。</summary>
    public static string MenuHelp(AppSettings s) => Get(s) == ThreeFingerMove.Off
        ? "いまは3本指を使わない設定です"
        : "オフの間は3本指スワイプが使えます";
}
