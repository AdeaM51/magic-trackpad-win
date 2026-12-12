namespace MagicTrackpadWin.Core.Ui;

/// <summary>四角形（アイコンの左上が原点。単位は画素）。</summary>
public readonly record struct Box(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

/// <summary>点（アイコンの左上が原点。単位は画素）。</summary>
public readonly record struct Dot(double X, double Y);

/// <summary>
/// 通知領域のアイコン「板と3本の指」の寸法。
/// 見本は 28 画素（拡大率175%）で描いてあり、枠と線がちょうど画素の境目に乗る。ほかの大きさに縮めただけでは
/// 線が2画素にまたがってにじむので、枠・線・一時停止の棒を整数の画素にそろえ直す。点・斜線・注意の印は割合のまま縮める。
/// </summary>
public sealed record TrayIconGeometry
{
    private const double Base = 28;

    private TrayIconGeometry()
    {
    }

    public int Size { get; private init; }

    /// <summary>枠の線の太さ。</summary>
    public int Stroke { get; private init; }

    /// <summary>枠の線の中心が通る四角形。</summary>
    public Box Frame { get; private init; }

    public double FrameRadius { get; private init; }

    /// <summary>指の点（左・中・右）。</summary>
    public IReadOnlyList<Dot> Fingers { get; private init; } = [];

    public double FingerRadius { get; private init; }

    /// <summary>一時停止の縦線（左・右）。</summary>
    public IReadOnlyList<Box> PauseBars { get; private init; } = [];

    public double PauseBarRadius { get; private init; }

    /// <summary>未接続の斜線の両端。</summary>
    public (Dot From, Dot To) Slash { get; private init; }

    public double SlashWidth { get; private init; }

    /// <summary>斜線のまわりで枠を切り抜く線の両端と太さ。</summary>
    public (Dot From, Dot To) SlashCut { get; private init; }

    public double SlashCutWidth { get; private init; }

    /// <summary>注意の丸の中心。</summary>
    public Dot Badge { get; private init; }

    public double BadgeRadius { get; private init; }

    /// <summary>注意の丸のまわりで枠を切り抜く半径。</summary>
    public double BadgeCutRadius { get; private init; }

    /// <summary>「!」の棒の両端。</summary>
    public (Dot From, Dot To) Mark { get; private init; }

    public double MarkWidth { get; private init; }

    /// <summary>「!」の下の点。</summary>
    public Dot MarkDot { get; private init; }

    public double MarkDotRadius { get; private init; }

    public static TrayIconGeometry For(int size)
    {
        if (size < 8)
        {
            throw new ArgumentOutOfRangeException(nameof(size), "アイコンの大きさは 8 画素以上にしてください。");
        }

        double s = size / Base, mid = size / 2.0;
        int stroke = Math.Max(1, (int)Math.Round(2 * s, MidpointRounding.AwayFromZero));
        int outerW = Centered(26 * s, size, size - 2), outerH = Centered(20 * s, size, size - 2);
        double x = (size - outerW) / 2.0, y = (size - outerH) / 2.0;

        double fx = Half(5.5 * s), fy = Half(2 * s);
        int barW = Math.Max(2, (int)Math.Round(3 * s, MidpointRounding.AwayFromZero));
        int gap = Math.Max(size % 2 == 0 ? 2 : 1, Centered(2 * s, size, size));
        int barH = Centered(8 * s, size, size);
        double barY = (size - barH) / 2.0;
        double badge = 6.5 * s;
        return new TrayIconGeometry
        {
            Size = size,
            Stroke = stroke,
            Frame = new Box(x + (stroke / 2.0), y + (stroke / 2.0), outerW - stroke, outerH - stroke),
            FrameRadius = Math.Max(2, 4 * s),
            Fingers = [new Dot(mid - fx, mid + fy), new Dot(mid, mid - fy), new Dot(mid + fx, mid + fy)],
            FingerRadius = 2.3 * s,
            PauseBars = [new Box(mid - (gap / 2.0) - barW, barY, barW, barH), new Box(mid + (gap / 2.0), barY, barW, barH)],
            PauseBarRadius = 0.6 * s,
            Slash = (new Dot(5 * s, 24 * s), new Dot(23 * s, 4 * s)),
            SlashWidth = Math.Max(1.5, 2 * s),
            SlashCut = (new Dot(4 * s, 25 * s), new Dot(24 * s, 3 * s)),
            SlashCutWidth = Math.Max(4, 6 * s),
            Badge = new Dot(20.5 * s, 19.5 * s),
            BadgeRadius = badge,
            BadgeCutRadius = badge + Math.Max(1, 1.7 * s),
            Mark = (new Dot(20.5 * s, 15.8 * s), new Dot(20.5 * s, 20 * s)),
            MarkWidth = Math.Max(1.4, 2 * s),
            MarkDot = new Dot(20.5 * s, 22.9 * s),
            MarkDotRadius = Math.Max(0.8, 1.2 * s),
        };
    }

    /// <summary>左右（上下）の余白が同じ整数の画素になる、いちばん近い大きさ。</summary>
    private static int Centered(double value, int size, int max)
    {
        int near = (int)Math.Round(value, MidpointRounding.AwayFromZero);
        if ((size - near) % 2 != 0)
        {
            near += value >= near ? 1 : -1;
        }

        return Math.Min(near, max - ((size - max) % 2 == 0 ? 0 : 1));
    }

    private static double Half(double value) => Math.Max(1, Math.Round(value * 2, MidpointRounding.AwayFromZero) / 2);
}
