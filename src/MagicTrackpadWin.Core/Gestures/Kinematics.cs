using MagicTrackpadWin.Core.Input;

namespace MagicTrackpadWin.Core.Gestures;

/// <summary>直近の一定時間の位置から速度（mm/秒）を求める。</summary>
public sealed class VelocityTracker
{
    private readonly double _windowMs;
    private readonly Queue<(double T, Point2 P)> _samples = new();

    public VelocityTracker(double windowMs) => _windowMs = windowMs;

    public void Clear() => _samples.Clear();

    public void Add(double timeMs, Point2 position)
    {
        _samples.Enqueue((timeMs, position));
        while (_samples.Count > 2 && timeMs - _samples.Peek().T > _windowMs)
        {
            _samples.Dequeue();
        }
    }

    /// <summary>速度を返す。最後の動きから時間が空いている（止めてから離した）なら 0。</summary>
    public Point2 Velocity(double nowMs, double maxIdleMs = 60)
    {
        if (_samples.Count < 2)
        {
            return Point2.Zero;
        }

        var first = _samples.Peek();
        var last = _samples.Last();
        if (nowMs - last.T > maxIdleMs)
        {
            return Point2.Zero;
        }

        double dt = (last.T - first.T) / 1000.0;
        return dt < 0.005 ? Point2.Zero : (last.P - first.P) / dt;
    }
}

/// <summary>慣性スクロール。速度 v(t) = v0·exp(-friction·t) を時間積分して移動量を出す。</summary>
public sealed class InertiaScroller
{
    private Point2 _velocity;
    private double _lastMs;

    public bool IsActive { get; private set; }

    public Point2 Velocity => _velocity;

    public void Start(Point2 velocityMmPerSec, double nowMs)
    {
        _velocity = velocityMmPerSec;
        _lastMs = nowMs;
        IsActive = true;
    }

    public void Stop()
    {
        IsActive = false;
        _velocity = Point2.Zero;
    }

    /// <summary>前回から今回までの移動量（mm）を返す。速度が stopSpeed を下回ったら停止する。</summary>
    public Point2 Step(double nowMs, double friction, double stopSpeed)
    {
        if (!IsActive)
        {
            return Point2.Zero;
        }

        double dt = (nowMs - _lastMs) / 1000.0;
        if (dt <= 0)
        {
            return Point2.Zero;
        }

        _lastMs = nowMs;
        dt = Math.Min(dt, 0.1);
        double decay = Math.Exp(-friction * dt);
        var delta = _velocity * ((1 - decay) / friction);
        _velocity *= decay;
        if (_velocity.Length < stopSpeed)
        {
            Stop();
        }

        return delta;
    }
}
