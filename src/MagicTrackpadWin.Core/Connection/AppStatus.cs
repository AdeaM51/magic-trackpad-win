namespace MagicTrackpadWin.Core.Connection;

/// <summary>トラックパッドのつながり方（表示用）。</summary>
public enum TrackpadLink
{
    Unknown,
    Usb,
    Bluetooth,
}

/// <summary>利用者に見せる状態（アイコンの形と1対1）。</summary>
public enum AppStatusKind
{
    /// <summary>接続中。</summary>
    Connected,

    /// <summary>利用者が一時停止している。</summary>
    Paused,

    /// <summary>トラックパッドがつながっていない。</summary>
    Disconnected,

    /// <summary>つながっているのに、指の動きが届いていない。</summary>
    Attention,
}

/// <summary>
/// 画面に出す状態と文言。トレイの絵・メニューの見出し・窓の左上・診断の「状態」は、すべてこの結果を使う。
/// </summary>
/// <param name="Title">状態の名前（「接続中」など）。</param>
/// <param name="Detail">メニューの見出しの2行目。</param>
/// <param name="Line">1行で書くとき（診断の「状態」）。</param>
public sealed record AppStatus(AppStatusKind Kind, string Title, string Detail, string Line)
{
    public static AppStatus Starting { get; } = AppStatusTracker.Disconnected(ConnectionState.Searching, autoReconnect: true);
}

/// <summary>状態を決めるための材料（1回分の読み取り）。</summary>
/// <param name="TouchFrames">起動してから受け取ったタッチデータの数。</param>
/// <param name="UsedAsMouse">トラックパッドがふつうのマウスとして動いた直後か（使われているのにデータが来ないことの判定用）。</param>
public sealed record AppStatusInput(
    ConnectionState State,
    bool Paused,
    string? ModelName,
    TrackpadLink Link,
    long TouchFrames,
    bool UsedAsMouse,
    bool AutoReconnect,
    double NowMs);

/// <summary>
/// 状態を決める。「注意」は、つながってから20秒たっても指の動きが届かず、トラックパッドがマウスとして使われているときに出す。
/// 一度出たら、指の動きが届くか、つながり方が変わるまで続ける（出たり消えたりさせない）。
/// </summary>
public sealed class AppStatusTracker
{
    /// <summary>つながってから、この時間だけ様子を見る。</summary>
    public const double NoDataAfterMs = 20_000;

    private ConnectionState _state = ConnectionState.Stopped;
    private double _activeSinceMs;
    private long _framesAtActive;
    private bool _attention;

    public AppStatus Update(AppStatusInput i)
    {
        if (i.State != _state)
        {
            _state = i.State;
            _attention = false;
            _activeSinceMs = i.NowMs;
            _framesAtActive = i.TouchFrames;
        }

        bool active = i.State == ConnectionState.Active;
        if (i.TouchFrames != _framesAtActive)
        {
            _attention = false;
        }
        else if (active && i.UsedAsMouse && i.NowMs - _activeSinceMs > NoDataAfterMs)
        {
            _attention = true;
        }

        string link = LinkName(i.Link);
        string suffix = link.Length == 0 ? string.Empty : $"（{link}）";
        if (i.Paused)
        {
            return new AppStatus(AppStatusKind.Paused, "一時停止中", "ジェスチャは止まっています", "一時停止中" + (active ? suffix : "（未接続）"));
        }

        if (!active)
        {
            return Disconnected(i.State, i.AutoReconnect);
        }

        return _attention
            ? new AppStatus(AppStatusKind.Attention, "指の動きが届いていません", "「困ったとき」からつなぎ直せます", "指の動きが届いていません" + suffix)
            : new AppStatus(AppStatusKind.Connected, "接続中", DeviceName(i.ModelName, i.Link), "接続中" + suffix);
    }

    /// <summary>「Magic Trackpad（USB）」の形の名前。</summary>
    public static string DeviceName(string? model, TrackpadLink link)
    {
        string link2 = LinkName(link);
        string name = string.IsNullOrWhiteSpace(model) ? "トラックパッド" : model;
        return link2.Length == 0 ? name : $"{name}（{link2}）";
    }

    /// <summary>接続が切れたときの知らせの本文。</summary>
    public static string LostNotice(TrackpadLink link) => link == TrackpadLink.Usb
        ? "USB の接続を待っています（つながると、自動で元に戻ります）。"
        : "Bluetooth の再接続を待っています（触れるかクリックすると復帰します）。";

    internal static AppStatus Disconnected(ConnectionState state, bool autoReconnect)
    {
        string detail = state switch
        {
            ConnectionState.Suspended => "スリープ中です",
            ConnectionState.Stopped or ConnectionState.WaitingRetry when !autoReconnect => "自動でつなぎ直さない設定です",
            _ => "トラックパッドを探しています",
        };
        return new AppStatus(AppStatusKind.Disconnected, "未接続", detail, $"未接続（{detail}）");
    }

    private static string LinkName(TrackpadLink link) => link switch
    {
        TrackpadLink.Usb => "USB",
        TrackpadLink.Bluetooth => "Bluetooth",
        _ => string.Empty,
    };
}
