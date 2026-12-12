namespace MagicTrackpadWin.Core.Input;

/// <summary>2次元の点・ベクトル（単位は文脈による。タッチ座標なら mm）。</summary>
public readonly record struct Point2(double X, double Y)
{
    public static Point2 Zero => default;
    public double Length => Math.Sqrt((X * X) + (Y * Y));
    public static Point2 operator +(Point2 a, Point2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Point2 operator -(Point2 a, Point2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Point2 operator *(Point2 a, double k) => new(a.X * k, a.Y * k);
    public static Point2 operator /(Point2 a, double k) => new(a.X / k, a.Y / k);
    public static double Distance(Point2 a, Point2 b) => (a - b).Length;
}

/// <summary>
/// 1本の指の接触情報。X/Y はトラックパッド左上を原点とした mm 単位（右・手前が正）。
/// </summary>
public readonly record struct TouchContact(
    int Id,
    double X,
    double Y,
    double TouchMajor,
    double TouchMinor,
    int Pressure,
    int Orientation,
    bool IsDown)
{
    public Point2 Position => new(X, Y);
}

/// <summary>デバイスから届いた1回分のタッチ状態（全指＋物理ボタン）。</summary>
public sealed record TouchFrame(double TimestampMs, IReadOnlyList<TouchContact> Contacts, bool ButtonPressed)
{
    public static TouchFrame Empty(double timestampMs) => new(timestampMs, Array.Empty<TouchContact>(), false);
}

/// <summary>生座標（デバイス単位）と物理寸法（mm）の対応。</summary>
public sealed record DeviceGeometry(double RawMinX, double RawMaxX, double RawMinY, double RawMaxY, double WidthMm, double HeightMm)
{
    /// <summary>
    /// Magic Trackpad 2 / USB-C 版（座標の範囲は、Linux カーネルのドライバー hid-magicmouse.c にある値を参考にした）。
    /// 表面サイズは約 160 x 115 mm。
    /// </summary>
    public static DeviceGeometry MagicTrackpad2 { get; } = new(-3678, 3934, -2479, 2586, 160.0, 114.9);

    public double ToMmX(int raw) => (raw - RawMinX) / (RawMaxX - RawMinX) * WidthMm;

    public double ToMmY(int raw) => (raw - RawMinY) / (RawMaxY - RawMinY) * HeightMm;

    public int ToRawX(double mm) => (int)Math.Round((mm / WidthMm * (RawMaxX - RawMinX)) + RawMinX);

    public int ToRawY(double mm) => (int)Math.Round((mm / HeightMm * (RawMaxY - RawMinY)) + RawMinY);
}
