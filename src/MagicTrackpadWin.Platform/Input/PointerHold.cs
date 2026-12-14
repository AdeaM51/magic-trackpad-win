using System.Runtime.InteropServices;
using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Engine;
using MagicTrackpadWin.Platform.Native;
using static MagicTrackpadWin.Platform.Native.User32;

namespace MagicTrackpadWin.Platform.Input;

/// <summary>
/// Windows が動かすポインタを、低レベルマウスフックで止める（端をなぞってスクロールしている間）。
/// 捨てるのはマウスの移動だけで、クリックとホイール、プログラムが作った移動（3本指ドラッグなど）は通す。
/// <para>
/// 付けている間は、PC 全体のマウスの移動が1件ずつここを通る。ふだんの操作に影響しないよう、専用スレッドで、必要な間だけ付ける。
/// 期限つき（<see cref="PointerHoldLease"/>）なので、ジェスチャの処理が止まっても、ポインタは自動でまた動く。
/// </para>
/// </summary>
public sealed class PointerHold : IPointerHold, IDisposable
{
    private const string Category = "PointerHold";
    private const int WmInstall = WM_APP + 1;

    /// <summary>期限が切れたかを見る間隔（ミリ秒）。切れてから外すまでの間は、フックは付いていても何も捨てない。</summary>
    private const uint CheckIntervalMs = 30;

    private readonly ILog _log;
    private readonly PointerHoldLease _lease = new();
    private readonly LowLevelMouseProc _proc; // フックを付けている間に片付けられないよう、持ち続ける
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hook;
    private volatile bool _requested;
    private bool _warned;
    private bool _disposed;

    public PointerHold(ILog log)
    {
        _log = log;
        _proc = OnMouse;
    }

    /// <summary>いまフックを付けているか（診断・テスト用）。</summary>
    public bool IsHooked => Volatile.Read(ref _hook) != IntPtr.Zero;

    /// <summary>止める。止め続けるには、期限が切れる前に呼び直す。ジェスチャ処理のスレッドから呼ぶ。</summary>
    public void Hold()
    {
        if (_disposed)
        {
            return;
        }

        _lease.Hold(MonotonicClock.NowMs);
        if (_requested)
        {
            return;
        }

        _requested = true;
        if (_thread is null)
        {
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "PointerHold", Priority = ThreadPriority.Highest };
            _thread.Start();
            ready.Wait();
        }

        if (!PostThreadMessage(_threadId, WmInstall, IntPtr.Zero, IntPtr.Zero))
        {
            _requested = false; // 届かなければ、次の呼び直しで、もう一度頼む
        }
    }

    public void Release(bool linger) => _lease.Release(MonotonicClock.NowMs, linger);

    /// <summary>ほかのマウスが動いたことを知らせる。いまの接触の間は、止めるのをやめる。どのスレッドからでも呼べる。</summary>
    public void Yield()
    {
        if (_lease.Yield(MonotonicClock.NowMs))
        {
            _log.Debug(Category, "ほかのマウスが動いたので、ポインタを止めるのをやめました。");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _lease.Release(MonotonicClock.NowMs, linger: false);
        if (_thread is not null)
        {
            PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            _thread.Join(TimeSpan.FromSeconds(2));
        }
    }

    private void Run(ManualResetEventSlim ready)
    {
        PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // メッセージの受け口を作る（作る前に送られたものは捨てられるため）
        _threadId = Kernel32.GetCurrentThreadId();
        ready.Set();

        IntPtr timer = IntPtr.Zero;
        while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            if (msg.message == WmInstall)
            {
                Install();
                if (timer == IntPtr.Zero)
                {
                    timer = SetTimer(IntPtr.Zero, IntPtr.Zero, CheckIntervalMs, IntPtr.Zero);
                }
            }
            else if (msg.message == WM_TIMER && !_lease.IsActive(MonotonicClock.NowMs))
            {
                // 外している間に止め直されても取りこぼさないよう、先に依頼を下ろしてから、もう一度期限を見る。
                _requested = false;
                if (_lease.IsActive(MonotonicClock.NowMs))
                {
                    _requested = true;
                    continue;
                }

                Uninstall();
                KillTimer(IntPtr.Zero, timer);
                timer = IntPtr.Zero;
            }
        }

        Uninstall();
    }

    private void Install()
    {
        if (_hook != IntPtr.Zero)
        {
            return;
        }

        var hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, Kernel32.GetModuleHandle(null), 0);
        int error = Marshal.GetLastWin32Error();
        Volatile.Write(ref _hook, hook);
        if (hook == IntPtr.Zero && !_warned)
        {
            _warned = true;
            _log.Warn(Category, $"ポインタを止められません（エラー {error}）。端スクロールは使えますが、ポインタも一緒に動きます。");
        }
    }

    private void Uninstall()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            Volatile.Write(ref _hook, IntPtr.Zero);
        }
    }

    private IntPtr OnMouse(int code, IntPtr message, IntPtr info)
    {
        if (code >= 0 && message == WM_MOUSEMOVE &&
            (Marshal.PtrToStructure<MSLLHOOKSTRUCT>(info).flags & LLMHF_INJECTED) == 0 &&
            _lease.IsActive(MonotonicClock.NowMs))
        {
            return 1; // 捨てる
        }

        return CallNextHookEx(IntPtr.Zero, code, message, info);
    }
}
