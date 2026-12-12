using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.Core.Actions;

/// <summary>カーソルの下にあるウィンドウのプロセス名（拡張子なし）を返す。</summary>
public interface ICursorProcessProvider
{
    string? GetProcessNameAtCursor();
}

/// <summary>
/// 2本指スクロールを、ホイールの代わりに合成タッチの「1本指でなぞる」操作で送る方式。
/// スタート画面など、タッチパッドに触れている間はホイールを受け付けない Windows の画面向け。
/// </summary>
public interface ITouchScrollBackend
{
    /// <summary>カーソル位置に仮想の指を置く。使えない環境なら false（呼び出し側はホイールで送る）。</summary>
    bool Begin(double pixelsPerNotch, double nowMs);

    /// <summary>ホイール単位（120 = 1ノッチ、Y は正で上方向）の量だけ仮想の指を動かす。</summary>
    void Update(double wheelX, double wheelY, double nowMs);

    /// <summary>仮想の指を離し、カーソルを元の位置に戻す。</summary>
    void End(double nowMs);

    bool NeedsTick { get; }

    void Tick(double nowMs);
}

/// <summary>合成タッチでスクロールするかどうかの判断。</summary>
public static class TouchScrollPolicy
{
    public static bool ShouldUseTouch(ScrollSettings settings, string? processAtCursor) =>
        Matches(settings.TouchScrollProcesses, processAtCursor);

    /// <summary>ホイールを 120 単位で送るか（全体の設定がノッチ単位か、対象のアプリのとき）。</summary>
    public static bool ShouldUseNotch(ScrollSettings settings, string? processAtCursor) =>
        settings.WheelResolution == WheelResolution.Notch || Matches(settings.NotchWheelProcesses, processAtCursor);

    /// <summary>ホイール量に掛ける倍率（ノッチ単位で送る対象のアプリだけ遅くする）。</summary>
    public static double WheelScale(ScrollSettings settings, string? processAtCursor) =>
        Matches(settings.NotchWheelProcesses, processAtCursor) ? settings.NotchWheelSpeed : 1.0;

    public static bool Matches(string? processList, string? process)
    {
        if (string.IsNullOrWhiteSpace(process))
        {
            return false;
        }

        var name = ProfileResolver.NormalizeProcessName(process);
        return ProfileResolver.SplitProcessNames(processList)
            .Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// 合成タッチでなぞるときの仮想の指の位置を計算する。
/// ホイールで上へスクロール（WheelY が正）= 内容を下へ動かす = 指を下へなぞる。
/// 指が動ける範囲（置いた位置から MaxTravelPx、画面の端）を超えるときは持ち替える。
/// </summary>
public sealed class TouchScrollModel
{
    private readonly double _anchorX;
    private readonly double _anchorY;
    private readonly double _pixelsPerNotch;
    private readonly double _maxTravel;
    private readonly (double Left, double Top, double Right, double Bottom) _bounds;

    public TouchScrollModel(
        double anchorX,
        double anchorY,
        double pixelsPerNotch,
        (double Left, double Top, double Right, double Bottom) bounds,
        double maxTravelPx = 250,
        double edgeMarginPx = 8)
    {
        _bounds = (bounds.Left + edgeMarginPx, bounds.Top + edgeMarginPx, bounds.Right - 1 - edgeMarginPx, bounds.Bottom - 1 - edgeMarginPx);
        _anchorX = Math.Clamp(anchorX, _bounds.Left, Math.Max(_bounds.Left, _bounds.Right));
        _anchorY = Math.Clamp(anchorY, _bounds.Top, Math.Max(_bounds.Top, _bounds.Bottom));
        _pixelsPerNotch = pixelsPerNotch;
        _maxTravel = maxTravelPx;
        X = _anchorX;
        Y = _anchorY;
    }

    public double X { get; private set; }

    public double Y { get; private set; }

    /// <summary>ホイール量を指の移動に変える。持ち替えが必要なら true（呼び出し側は今の位置で UP → 新しい位置で DOWN を送る）。</summary>
    public bool Apply(double wheelX, double wheelY)
    {
        double nx = X - wheelX / 120.0 * _pixelsPerNotch;
        double ny = Y + wheelY / 120.0 * _pixelsPerNotch;
        if (Math.Abs(nx - _anchorX) > _maxTravel || Math.Abs(ny - _anchorY) > _maxTravel
            || nx < _bounds.Left || nx > _bounds.Right || ny < _bounds.Top || ny > _bounds.Bottom)
        {
            // 持ち替え: 動いている向きの反対側から置き直し、なぞれる距離を確保する。
            X = Restart(_anchorX, nx - X, _bounds.Left, _bounds.Right);
            Y = Restart(_anchorY, ny - Y, _bounds.Top, _bounds.Bottom);
            return true;
        }

        X = nx;
        Y = ny;
        return false;
    }

    public (int X, int Y) Point() => ((int)Math.Round(X), (int)Math.Round(Y));

    private double Restart(double anchor, double moving, double min, double max)
    {
        double offset = Math.Abs(moving) < 1e-9 ? 0 : -Math.Sign(moving) * _maxTravel * 0.8;
        return Math.Clamp(anchor + offset, min, Math.Max(min, max));
    }
}
