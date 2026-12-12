using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Gestures;
using MagicTrackpadWin.Core.Input;

namespace MagicTrackpadWin.Core.Tests;

/// <summary>タッチ操作を時系列で組み立ててエンジンに流すためのヘルパー（約 90Hz = 11ms 間隔）。</summary>
internal sealed class TouchScript
{
    public const double FrameMs = 11;

    public TouchScript(AppSettings? settings = null)
    {
        Settings = settings ?? new AppSettings();
        Engine = new GestureEngine(Sink, Settings);
    }

    public AppSettings Settings { get; }
    public RecordingGestureSink Sink { get; } = new();
    public GestureEngine Engine { get; }
    public double Now { get; private set; } = 1000;

    public void Frame(bool button, params (int Id, double X, double Y)[] fingers)
    {
        Now += FrameMs;
        var contacts = fingers.Select(f => new TouchContact(f.Id, f.X, f.Y, 40, 30, 10, 0, true)).ToArray();
        Engine.Process(new TouchFrame(Now, contacts, button));
    }

    public void Frame(params (int Id, double X, double Y)[] fingers) => Frame(false, fingers);

    public void Lift()
    {
        Now += FrameMs;
        Engine.Process(TouchFrame.Empty(Now));
    }

    public void Wait(double ms, double step = 8)
    {
        double end = Now + ms;
        while (Now < end)
        {
            Now += step;
            Engine.Tick(Now);
        }
    }

    /// <summary>指を start から end へ steps フレームかけて直線移動させる。</summary>
    public void Move((int Id, double X0, double Y0, double X1, double Y1)[] fingers, int steps, bool button = false)
    {
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps;
            Frame(button, fingers.Select(f => (f.Id, f.X0 + ((f.X1 - f.X0) * t), f.Y0 + ((f.Y1 - f.Y0) * t))).ToArray());
        }
    }
}

internal sealed class FakeInjector : IInputInjector
{
    public List<string> Calls { get; } = new();
    public int TotalDx { get; private set; }
    public int TotalDy { get; private set; }
    public int TotalWheel { get; private set; }
    public int TotalHWheel { get; private set; }
    public int TotalCtrlWheel { get; private set; }

    public void MovePointer(int dx, int dy)
    {
        TotalDx += dx;
        TotalDy += dy;
        Calls.Add($"move {dx},{dy}");
    }

    public void Wheel(int vertical, int horizontal)
    {
        TotalWheel += vertical;
        TotalHWheel += horizontal;
        Calls.Add($"wheel {vertical},{horizontal}");
    }

    public void Button(MouseButtonKind button, bool down) => Calls.Add($"button {button} {(down ? "down" : "up")}");

    public void Click(MouseButtonKind button, int count = 1) => Calls.Add($"click {button} x{count}");

    public void SendChord(KeyChord chord) => Calls.Add($"keys {chord}");

    public void CtrlWheel(int delta)
    {
        TotalCtrlWheel += delta;
        Calls.Add($"ctrlwheel {delta}");
    }

    public void ReleaseAll() => Calls.Add("releaseall");
}

internal sealed class FakeForeground : IForegroundProcessProvider
{
    public string? Name { get; set; }

    public string? GetForegroundProcessName() => Name;
}

internal sealed class FakeZoomBackend : IZoomBackend
{
    public FakeZoomBackend(ZoomMode mode) => Mode = mode;

    public ZoomMode Mode { get; }
    public List<string> Calls { get; } = new();
    public double TotalLog { get; private set; }
    public ZoomContext? Context { get; private set; }
    public bool NeedsTick => false;

    public void Begin(ZoomContext context, double nowMs)
    {
        Context = context;
        Calls.Add("begin");
    }

    public void Update(double logDelta, double nowMs)
    {
        TotalLog += logDelta;
        Calls.Add("update");
    }

    public void End(double nowMs) => Calls.Add("end");

    public void Tick(double nowMs)
    {
    }

    public void ResetView() => Calls.Add("reset");
}
