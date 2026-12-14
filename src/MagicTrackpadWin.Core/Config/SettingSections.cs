namespace MagicTrackpadWin.Core.Config;

/// <summary>窓の左の欄に並ぶ項目（表示順）。</summary>
public enum WindowPage
{
    Gestures,
    Apps,
    General,
    Diagnostics,
    AllSettings,
}

/// <summary>「すべての項目」の、見出しつきのまとまり。</summary>
/// <param name="Note">見出しの下に添える説明。なければ null。</param>
/// <param name="Owner">設定のうち、この項目が入っている部分を取り出す関数。</param>
public sealed record SettingGroup(string Title, string? Note, Func<AppSettings, object> Owner, IReadOnlyList<SettingField> Fields);

/// <summary>「すべての項目」の分類。</summary>
/// <param name="Owner">設定のうち、この分類が受け持つ部分を取り出す関数。</param>
/// <param name="Help">分類の説明。なければ null。</param>
public sealed record SettingSection(string Title, Func<AppSettings, object> Owner, string? Help)
{
    /// <summary>
    /// 項目をまとまりに分ける（表示順）。中に項目を持つ設定（2本指ピンチなど）は、それだけで1つのまとまりにする。
    /// 分類の説明は、いちばん上のまとまりに添える。
    /// </summary>
    public IReadOnlyList<SettingGroup> Groups() =>
        SettingField.Of(Owner(new AppSettings()).GetType())
            .GroupBy(f => f.HasFields ? f.Label : f.Group)
            .Select((g, i) => Make(g.Key, i == 0 ? Help : null, [.. g]))
            .ToArray();

    private SettingGroup Make(string title, string? note, IReadOnlyList<SettingField> fields) =>
        fields[0] is { HasFields: true } outer
            ? new SettingGroup(title, note, s => outer.Property.GetValue(Owner(s))!, [.. SettingField.Of(outer.Type).Where(IsUsed)])
            : new SettingGroup(title, note, Owner, fields);

    /// <summary>ピンチの「使う」は、「アプリ別」の登録だけで使う。全体の設定では、ズームの方式の「動作なし」で止める。</summary>
    private static bool IsUsed(SettingField f) =>
        f.Property.DeclaringType != typeof(PinchGestureSettings) || f.Name != nameof(PinchGestureSettings.Enabled);
}

/// <summary>窓の項目と「すべての項目」の分類の一覧。起動オプション「--open settings:名前」の名前もここで決める。</summary>
public static class SettingSections
{
    public static IReadOnlyList<SettingSection> All { get; } =
    [
        new("全般", s => s.General, null),
        new("ポインタ", s => s.Pointer, "PTP ドライバーでつないでいる間は、ポインタは Windows が動かします（ここの値は使われません）。"),
        new("スクロール", s => s.Scroll, null),
        new(
            "端スクロール",
            s => s.EdgeScroll,
            "トラックパッドの右端・下端を1本指でなぞるスクロールです。なぞっている間、ポインタは動きません。「誤タッチ防止」で無視する端と重なるときは、端スクロールを優先します。"),
        new("タップ / クリック", s => s.TapClick, null),
        new(
            "ピンチ / ズーム",
            s => s.Pinch,
            "「Ctrl + ホイール」はブラウザ・Office・画像や地図のアプリ向け、「Windows 拡大鏡」と「画面全体ズーム」は画面ごとの拡大、「タッチのピンチを合成」はタッチ対応アプリ向けです。アプリごとの割り当ては「アプリ別」で変えられます。"),
        new("スワイプ", s => s.Swipe, "キーの書き方の例: Win+Tab、Alt+←、Ctrl+Win+→、Ctrl+Shift+T。3本指ドラッグを使っている間は、3本指スワイプは使えません。"),
        new("3本指ドラッグ", s => s.ThreeFingerDrag, null),
        new(
            "クリックの感触",
            s => s.ClickFeel,
            "まだ使えません。トラックパッドへの送り方が公開資料で分かっていないため、「詳細」に送信する内容（16進）を入れるまで、ここの設定は効きません。"),
        new(
            "誤タッチ防止",
            s => s.PalmRejection,
            "手のひらとみなす大きさは、実際に触れて、下の「いま触れている指の大きさ」を見ながら決めてください。端スクロールを使う端では、無視する範囲の中でも、1本指で端をなぞる動きだけはスクロールになります。"),
        new("接続", s => s.Connection, null),
    ];

    public static string Title(WindowPage page) => page switch
    {
        WindowPage.Gestures => "ジェスチャ",
        WindowPage.Apps => "アプリ別",
        WindowPage.General => "全般",
        WindowPage.Diagnostics => "診断とログ",
        WindowPage.AllSettings => "すべての項目",
        _ => throw new ArgumentOutOfRangeException(nameof(page)),
    };

    /// <summary>
    /// 名前から、開く項目と「すべての項目」の分類を決める。同じ名前があるときは項目のほうを優先する（「全般」）。
    /// 知らない名前なら null。
    /// </summary>
    public static (WindowPage Page, SettingSection? Section)? Find(string name)
    {
        foreach (var page in Enum.GetValues<WindowPage>())
        {
            if (Title(page) == name)
            {
                return (page, null);
            }
        }

        return All.FirstOrDefault(x => x.Title == name) is { } section ? (WindowPage.AllSettings, section) : null;
    }
}
