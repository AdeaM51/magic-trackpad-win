namespace MagicTrackpadWin.Core.Actions;

/// <summary>
/// ピンチの連続量（ln 倍率）を、段階的な操作（ホイール1ノッチ・キー1回）の回数に変換する。
/// 端数は持ち越し、1秒あたりの上限を超える分は次回に回す（送りすぎ防止）。
/// </summary>
public sealed class ZoomStepAccumulator
{
    private const double Epsilon = 1e-9;
    private static readonly double Ln2 = Math.Log(2);
    private readonly double _stepsPerDoubling;
    private readonly double _minIntervalMs;
    private readonly double _maxBacklog;
    private double _accumulated;
    private double _lastStepMs = double.NegativeInfinity;

    public ZoomStepAccumulator(double stepsPerDoubling, int maxStepsPerSecond, double maxBacklogSteps = 3)
    {
        _stepsPerDoubling = stepsPerDoubling;
        _minIntervalMs = 1000.0 / Math.Max(1, maxStepsPerSecond);
        _maxBacklog = maxBacklogSteps;
    }

    public double Accumulated => _accumulated;

    // 浮動小数点の誤差（0.9999999…）で1段落ちないよう、わずかな許容幅を持たせる。
    public bool HasPending => Math.Abs(_accumulated) >= 1.0 - Epsilon;

    public void Add(double logDelta)
    {
        _accumulated += logDelta / Ln2 * _stepsPerDoubling;
        _accumulated = Math.Clamp(_accumulated, -_maxBacklog, _maxBacklog);
    }

    /// <summary>今送ってよいステップを返す（+1 拡大 / -1 縮小 / 0 なし）。</summary>
    public int Drain(double nowMs)
    {
        if (!HasPending || nowMs - _lastStepMs < _minIntervalMs)
        {
            return 0;
        }

        int sign = Math.Sign(_accumulated);
        _accumulated -= sign;
        _lastStepMs = nowMs;
        return sign;
    }
}

/// <summary>小数の移動量を整数に分けて送るための持ち越し計算。</summary>
public sealed class FractionalAccumulator
{
    private double _remainder;

    public int Add(double value)
    {
        _remainder += value;
        int whole = (int)Math.Truncate(_remainder + (Math.Sign(_remainder) * 1e-9));
        _remainder -= whole;
        return whole;
    }

    /// <summary>step の倍数だけを取り出す（ノッチ単位のホイールなど）。</summary>
    public int AddQuantized(double value, int step)
    {
        _remainder += value;
        int units = (int)Math.Truncate((_remainder / step) + (Math.Sign(_remainder) * 1e-9));
        _remainder -= units * step;
        return units * step;
    }

    public void Reset() => _remainder = 0;
}

/// <summary>
/// 画面全体ズーム（Magnification API の全画面変換）の倍率と表示位置の計算。
/// Offset は「拡大前の座標で、画面左上に表示される点」。
/// </summary>
public sealed class MagnifierViewModel
{
    private readonly double _screenLeft;
    private readonly double _screenTop;
    private readonly double _screenWidth;
    private readonly double _screenHeight;

    public MagnifierViewModel(double screenLeft, double screenTop, double screenWidth, double screenHeight)
    {
        _screenLeft = screenLeft;
        _screenTop = screenTop;
        _screenWidth = screenWidth;
        _screenHeight = screenHeight;
        OffsetX = screenLeft;
        OffsetY = screenTop;
    }

    public double Level { get; private set; } = 1.0;

    public double OffsetX { get; private set; }

    public double OffsetY { get; private set; }

    public bool IsZoomed => Level > 1.0001;

    /// <summary>カーソル位置を中心に倍率を変える（カーソルの下の内容が動かないようにする）。</summary>
    public void ZoomAt(double cursorX, double cursorY, double logDelta, double maxLevel)
    {
        double newLevel = Math.Clamp(Level * Math.Exp(logDelta), 1.0, maxLevel);
        // 現在の表示上のカーソル位置 d = (c - off) * L。これを保つように新しい off を決める。
        double displayX = (cursorX - OffsetX) * Level;
        double displayY = (cursorY - OffsetY) * Level;
        OffsetX = cursorX - (displayX / newLevel);
        OffsetY = cursorY - (displayY / newLevel);
        Level = newLevel;
        ClampOffset();
    }

    /// <summary>拡大中にカーソルが表示範囲の端に近づいたら表示位置をずらす。変わったら true。</summary>
    public bool Follow(double cursorX, double cursorY, double marginFraction = 0.08)
    {
        if (!IsZoomed)
        {
            return false;
        }

        double viewW = _screenWidth / Level, viewH = _screenHeight / Level;
        double mx = viewW * marginFraction, my = viewH * marginFraction;
        double ox = OffsetX, oy = OffsetY;
        if (cursorX < OffsetX + mx) OffsetX = cursorX - mx;
        else if (cursorX > OffsetX + viewW - mx) OffsetX = cursorX - viewW + mx;
        if (cursorY < OffsetY + my) OffsetY = cursorY - my;
        else if (cursorY > OffsetY + viewH - my) OffsetY = cursorY - viewH + my;
        ClampOffset();
        return Math.Abs(ox - OffsetX) > 0.01 || Math.Abs(oy - OffsetY) > 0.01;
    }

    public void Reset()
    {
        Level = 1.0;
        OffsetX = _screenLeft;
        OffsetY = _screenTop;
    }

    private void ClampOffset()
    {
        if (!IsZoomed)
        {
            Level = 1.0;
            OffsetX = _screenLeft;
            OffsetY = _screenTop;
            return;
        }

        double viewW = _screenWidth / Level, viewH = _screenHeight / Level;
        OffsetX = Math.Clamp(OffsetX, _screenLeft, _screenLeft + _screenWidth - viewW);
        OffsetY = Math.Clamp(OffsetY, _screenTop, _screenTop + _screenHeight - viewH);
    }
}

/// <summary>
/// 合成タッチによるピンチの2点の位置計算。指の間隔が上下限に達したら、
/// いったん離して初期間隔で置き直す（「持ち替え」）ことで、際限なくズームを続けられるようにする。
/// </summary>
public sealed class TouchPinchModel
{
    private readonly double _initialHalfSpread;
    private readonly double _minHalfSpread;
    private readonly double _maxHalfSpread;

    public TouchPinchModel(double centerX, double centerY, double initialSpreadPx, double minSpreadPx = 30, double maxSpreadPx = 900)
    {
        CenterX = centerX;
        CenterY = centerY;
        _initialHalfSpread = initialSpreadPx / 2;
        _minHalfSpread = minSpreadPx / 2;
        _maxHalfSpread = maxSpreadPx / 2;
        HalfSpread = _initialHalfSpread;
    }

    public double CenterX { get; }

    public double CenterY { get; }

    public double HalfSpread { get; private set; }

    /// <summary>倍率を適用する。持ち替えが必要なら true（呼び出し側は UP → 初期位置で DOWN を送る）。</summary>
    public bool Apply(double logDelta)
    {
        double next = HalfSpread * Math.Exp(logDelta);
        if (next > _maxHalfSpread || next < _minHalfSpread)
        {
            // 持ち替え: 拡大中なら狭い位置から、縮小中なら広い位置からやり直す。
            HalfSpread = logDelta > 0 ? _initialHalfSpread * 0.6 : _initialHalfSpread * 1.6;
            return true;
        }

        HalfSpread = next;
        return false;
    }

    public (int X1, int Y1, int X2, int Y2) Points() =>
        ((int)Math.Round(CenterX - HalfSpread), (int)Math.Round(CenterY), (int)Math.Round(CenterX + HalfSpread), (int)Math.Round(CenterY));
}
