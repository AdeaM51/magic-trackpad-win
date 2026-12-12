using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.Core.Actions;

/// <summary>
/// 段階的なズーム（Ctrl+ホイール1ノッチ、キー1回、拡大鏡の1段など）の共通実装。
/// 実際に何を送るかは step 関数（+1 拡大 / -1 縮小）で決める。
/// </summary>
public sealed class StepZoomBackend : IZoomBackend
{
    private readonly Action<int, ZoomContext> _step;
    private ZoomStepAccumulator? _accumulator;
    private ZoomContext? _context;

    public StepZoomBackend(ZoomMode mode, Action<int, ZoomContext> step)
    {
        Mode = mode;
        _step = step;
    }

    public ZoomMode Mode { get; }

    public bool NeedsTick => _accumulator?.HasPending == true;

    public void Begin(ZoomContext context, double nowMs)
    {
        _context = context;
        _accumulator = new ZoomStepAccumulator(context.Settings.StepsPerDoubling, context.Settings.MaxStepsPerSecond);
    }

    public void Update(double logDelta, double nowMs)
    {
        if (_accumulator is null)
        {
            return;
        }

        _accumulator.Add(logDelta);
        Drain(nowMs);
    }

    public void Tick(double nowMs) => Drain(nowMs);

    public void End(double nowMs)
    {
        // 端数は捨てる（指を離した後にズームが続くと誤操作に感じるため）。
        _accumulator = null;
        _context = null;
    }

    public void ResetView()
    {
    }

    private void Drain(double nowMs)
    {
        if (_accumulator is null || _context is null)
        {
            return;
        }

        int step = _accumulator.Drain(nowMs);
        if (step != 0)
        {
            _step(step, _context);
        }
    }
}

/// <summary>Ctrl + 高解像度ホイール（1ノッチ未満の細かい量を連続で送る）。</summary>
public sealed class SmoothWheelZoomBackend : IZoomBackend
{
    private readonly IInputInjector _injector;
    private readonly FractionalAccumulator _fraction = new();
    private double _unitsPerLog;

    public SmoothWheelZoomBackend(IInputInjector injector) => _injector = injector;

    public ZoomMode Mode => ZoomMode.CtrlWheel;

    public bool NeedsTick => false;

    public void Begin(ZoomContext context, double nowMs)
    {
        _fraction.Reset();
        _unitsPerLog = context.Settings.StepsPerDoubling * 120.0 / Math.Log(2);
    }

    public void Update(double logDelta, double nowMs)
    {
        int units = _fraction.Add(logDelta * _unitsPerLog);
        if (units != 0)
        {
            _injector.CtrlWheel(units);
        }
    }

    public void End(double nowMs) => _fraction.Reset();

    public void Tick(double nowMs)
    {
    }

    public void ResetView()
    {
    }
}

/// <summary>Ctrl+ホイールはノッチ/高解像度の設定で実装を切り替える。</summary>
public sealed class CtrlWheelZoomBackend : IZoomBackend
{
    private readonly StepZoomBackend _notch;
    private readonly SmoothWheelZoomBackend _smooth;
    private IZoomBackend? _current;

    public CtrlWheelZoomBackend(IInputInjector injector)
    {
        _notch = new StepZoomBackend(ZoomMode.CtrlWheel, (step, _) => injector.CtrlWheel(step * 120));
        _smooth = new SmoothWheelZoomBackend(injector);
    }

    public ZoomMode Mode => ZoomMode.CtrlWheel;

    public bool NeedsTick => _current?.NeedsTick == true;

    public void Begin(ZoomContext context, double nowMs)
    {
        _current = context.Settings.WheelResolution == WheelResolution.HighResolution ? _smooth : _notch;
        _current.Begin(context, nowMs);
    }

    public void Update(double logDelta, double nowMs) => _current?.Update(logDelta, nowMs);

    public void End(double nowMs)
    {
        _current?.End(nowMs);
        _current = null;
    }

    public void Tick(double nowMs) => _current?.Tick(nowMs);

    public void ResetView()
    {
    }
}

/// <summary>プラットフォームに依存しないズーム方式をまとめて作る。</summary>
public static class StandardZoomBackends
{
    public static IEnumerable<IZoomBackend> Create(IInputInjector injector)
    {
        yield return new CtrlWheelZoomBackend(injector);
        yield return new StepZoomBackend(ZoomMode.CtrlPlusMinus, (step, _) =>
            injector.SendChord(step > 0 ? KeyChord.AppZoomIn : KeyChord.AppZoomOut));
        yield return new StepZoomBackend(ZoomMode.MagnifierKeys, (step, _) =>
            injector.SendChord(step > 0 ? KeyChord.MagnifierIn : KeyChord.MagnifierOut));
        yield return new StepZoomBackend(ZoomMode.CustomKeys, (step, ctx) =>
        {
            var text = step > 0 ? ctx.Settings.ZoomInKeys : ctx.Settings.ZoomOutKeys;
            if (KeyChord.TryParse(text, out var chord, out _))
            {
                injector.SendChord(chord);
            }
        });
    }
}
