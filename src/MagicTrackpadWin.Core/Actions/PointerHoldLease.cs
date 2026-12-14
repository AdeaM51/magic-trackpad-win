namespace MagicTrackpadWin.Core.Actions;

/// <summary>
/// ポインタを止めておく期限。期限つきにして、ジェスチャの処理が止まっても、ポインタが動かないままにならないようにする。
/// 止める・放すはジェスチャのスレッドから、確認はマウスの移動を見張るスレッドから呼ばれる。
/// </summary>
public sealed class PointerHoldLease
{
    /// <summary>1回で止めておく時間。指が触れている間は、約8ミリ秒ごとに延ばされる。</summary>
    public const double LeaseMs = 250;

    /// <summary>指を離したあとに、余分に止める時間。離した直後に遅れて届く最後の移動を捨てるため。</summary>
    public const double LingerMs = 40;

    private readonly Lock _gate = new();
    private double _until = double.NegativeInfinity;
    private bool _held; // 止めると言われてから、放すと言われるまで
    private bool _yielded;

    public bool IsActive(double nowMs)
    {
        lock (_gate)
        {
            return nowMs < _until;
        }
    }

    public void Hold(double nowMs)
    {
        lock (_gate)
        {
            _held = true;
            if (!_yielded)
            {
                _until = nowMs + LeaseMs;
            }
        }
    }

    public void Release(double nowMs, bool linger)
    {
        lock (_gate)
        {
            // 期限がもう切れていたら、止め直さない。
            _until = linger && nowMs < _until ? nowMs + LingerMs : double.NegativeInfinity;
            _held = false;
            _yielded = false;
        }
    }

    /// <summary>ほかのマウスが動いた。次に放すと言われるまで（いまの接触の間）は、もう止めない。</summary>
    /// <returns>止めていたのをやめたか。</returns>
    public bool Yield(double nowMs)
    {
        lock (_gate)
        {
            if (nowMs >= _until)
            {
                return false;
            }

            _until = double.NegativeInfinity;
            _yielded = _held;
            return true;
        }
    }
}
