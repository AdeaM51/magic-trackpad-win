using System.Collections.Concurrent;
using System.Diagnostics;
using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Gestures;
using MagicTrackpadWin.Core.Input;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Native;

namespace MagicTrackpadWin.Platform.Engine;

/// <summary>アプリ共通の単調増加クロック（ミリ秒）。タッチの時刻・タイマーはすべてこれを使う。</summary>
public static class MonotonicClock
{
    private static readonly Stopwatch Watch = Stopwatch.StartNew();

    public static double NowMs => Watch.Elapsed.TotalMilliseconds;
}

/// <summary>
/// ジェスチャ処理専用スレッド。タッチフレームの処理、慣性スクロールやズームのタイマー処理を
/// すべて1つのスレッドで行うことで、ロックなしで状態機械を安全に動かす。
/// </summary>
public sealed class EngineHost : IDisposable
{
    private const string Category = "Engine";
    private const int TickIntervalMs = 8;
    private readonly GestureEngine _engine;
    private readonly ActionRouter _router;
    private readonly ILog _log;
    private readonly BlockingCollection<Action> _queue = new(new ConcurrentQueue<Action>(), 512);
    private readonly Thread _thread;
    private volatile bool _paused;
    private volatile TouchFrame? _lastFrame;
    private volatile string _stateName = "待機";
    private long _droppedFrames;

    public EngineHost(GestureEngine engine, ActionRouter router, ILog log)
    {
        _engine = engine;
        _router = router;
        _log = log;
        _thread = new Thread(Run) { IsBackground = true, Name = "GestureEngine", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>診断表示用：最後に受け取ったフレーム。</summary>
    public TouchFrame? LastFrame => _lastFrame;

    public string StateName => _paused ? "一時停止中" : _stateName;

    public long DroppedFrames => Interlocked.Read(ref _droppedFrames);

    public bool Paused
    {
        get => _paused;
        set
        {
            if (_paused == value)
            {
                return;
            }

            _paused = value;
            if (value)
            {
                Invoke(ResetGestures);
            }
        }
    }

    /// <summary>読み取りスレッドから呼ばれる。混雑時は古いフレームを捨てて遅延を防ぐ。</summary>
    public void Enqueue(TouchFrame frame)
    {
        _lastFrame = frame;
        if (_paused)
        {
            return;
        }

        if (!_queue.TryAdd(() => _engine.Process(frame)))
        {
            Interlocked.Increment(ref _droppedFrames);
        }
    }

    /// <summary>エンジンスレッドで処理を実行する（設定変更・リセットなど）。</summary>
    public void Invoke(Action action)
    {
        if (!_queue.IsAddingCompleted)
        {
            try
            {
                _queue.Add(action);
            }
            catch (InvalidOperationException)
            {
            }
        }
    }

    /// <summary>エンジンスレッドで処理を実行し、完了を待つ。</summary>
    public bool InvokeAndWait(Action action, TimeSpan timeout)
    {
        using var done = new ManualResetEventSlim();
        Invoke(() =>
        {
            try
            {
                action();
            }
            finally
            {
                done.Set();
            }
        });
        return done.Wait(timeout);
    }

    /// <summary>進行中のジェスチャを終了し、押しっぱなしのボタンを離す。</summary>
    public void ResetGestures()
    {
        _engine.Reset();
        _router.ReleaseAll();
    }

    private void Run()
    {
        WinMM.timeBeginPeriod(1);
        try
        {
            while (!_queue.IsCompleted)
            {
                bool needsTick = _engine.NeedsTick || _router.NeedsTick;
                Action? work = null;
                try
                {
                    _queue.TryTake(out work, needsTick ? TickIntervalMs : 500);
                }
                catch (InvalidOperationException)
                {
                    break;
                }

                try
                {
                    work?.Invoke();
                    if (needsTick || _engine.NeedsTick || _router.NeedsTick)
                    {
                        double now = MonotonicClock.NowMs;
                        _engine.Tick(now);
                        _router.Tick(now);
                    }

                    _stateName = _engine.StateName;
                }
                catch (Exception ex)
                {
                    _log.Error(Category, "ジェスチャ処理中にエラーが発生しました。状態をリセットして続行します。", ex);
                    try
                    {
                        ResetGestures();
                    }
                    catch (Exception inner)
                    {
                        _log.Error(Category, "リセットにも失敗しました。", inner);
                    }
                }
            }
        }
        finally
        {
            WinMM.timeEndPeriod(1);
        }
    }

    public void Dispose()
    {
        InvokeAndWait(ResetGestures, TimeSpan.FromSeconds(1));
        _queue.CompleteAdding();
        _thread.Join(TimeSpan.FromSeconds(2));
        _queue.Dispose();
    }
}
