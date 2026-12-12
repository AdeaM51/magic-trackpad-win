using System.Runtime.InteropServices;
using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Native;
using static MagicTrackpadWin.Platform.Native.User32;

namespace MagicTrackpadWin.Platform.Input;

/// <summary>
/// 合成タッチ（Windows 10 1809 以降の合成ポインタ API）で、1本指でなぞる操作を送ってスクロールする。
/// 仕組みは TouchPinchBackend と同じ。指の位置の計算は Core の TouchScrollModel が行う。
/// </summary>
public sealed class TouchScrollBackend : ITouchScrollBackend, IDisposable
{
    private const string Category = "TouchScroll";
    private readonly ILog _log;
    private IntPtr _device;
    private bool _unavailable;
    private TouchScrollModel? _model;
    private POINT _savedCursor;
    private uint _frameId;
    private double _lastInjectMs;

    public TouchScrollBackend(ILog log) => _log = log;

    public bool NeedsTick => _model is not null;

    public bool Begin(double pixelsPerNotch, double nowMs)
    {
        if (!EnsureDevice() || !GetCursorPos(out _savedCursor))
        {
            return false;
        }

        int left = GetSystemMetrics(SM_XVIRTUALSCREEN), top = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int width = GetSystemMetrics(SM_CXVIRTUALSCREEN), height = GetSystemMetrics(SM_CYVIRTUALSCREEN);
        _model = new TouchScrollModel(_savedCursor.X, _savedCursor.Y, pixelsPerNotch, (left, top, left + width, top + height));
        if (!Inject(POINTER_FLAG_INRANGE | POINTER_FLAG_INCONTACT | POINTER_FLAG_DOWN, nowMs))
        {
            _model = null;
            return false;
        }

        return true;
    }

    public void Update(double wheelX, double wheelY, double nowMs)
    {
        if (_model is null)
        {
            return;
        }

        var previous = _model.Point();
        if (_model.Apply(wheelX, wheelY))
        {
            // 持ち替え: 一度指を離してから、なぞれる距離のある位置に置き直す。
            InjectAt(previous, POINTER_FLAG_UP, nowMs);
            Inject(POINTER_FLAG_INRANGE | POINTER_FLAG_INCONTACT | POINTER_FLAG_DOWN, nowMs);
        }
        else if (_model.Point() != previous)
        {
            Inject(POINTER_FLAG_INRANGE | POINTER_FLAG_INCONTACT | POINTER_FLAG_UPDATE, nowMs);
        }
    }

    public void Tick(double nowMs)
    {
        // 合成タッチは一定時間更新しないと取り消されるため、止まっていても位置を送り続ける。
        if (_model is not null && nowMs - _lastInjectMs > 30)
        {
            Inject(POINTER_FLAG_INRANGE | POINTER_FLAG_INCONTACT | POINTER_FLAG_UPDATE, nowMs);
        }
    }

    public void End(double nowMs)
    {
        if (_model is null)
        {
            return;
        }

        Inject(POINTER_FLAG_UP, nowMs);
        _model = null;
        SetCursorPos(_savedCursor.X, _savedCursor.Y);
    }

    private bool EnsureDevice()
    {
        if (_device != IntPtr.Zero)
        {
            return true;
        }

        if (_unavailable)
        {
            return false;
        }

        try
        {
            // スクロール中に指の位置の目印（点）が出ないよう、タッチの視覚表示を出さない。
            _device = CreateSyntheticPointerDevice(PT_TOUCH, 1, POINTER_FEEDBACK_NONE);
        }
        catch (EntryPointNotFoundException)
        {
            _device = IntPtr.Zero;
        }

        if (_device == IntPtr.Zero)
        {
            _unavailable = true;
            _log.Error(Category, $"合成タッチ装置を作れませんでした（エラー {Marshal.GetLastWin32Error()}）。スクロールはホイールで送ります。Windows 10 1809 以降が必要です。");
            return false;
        }

        return true;
    }

    private bool Inject(uint flags, double nowMs) => _model is not null && InjectAt(_model.Point(), flags, nowMs);

    private bool InjectAt((int X, int Y) p, uint flags, double nowMs)
    {
        _frameId++;
        var infos = new[]
        {
            new POINTER_TYPE_INFO
            {
                type = PT_TOUCH,
                touchInfo = new POINTER_TOUCH_INFO
                {
                    pointerInfo = new POINTER_INFO
                    {
                        pointerType = PT_TOUCH,
                        pointerId = 0,
                        frameId = _frameId,
                        pointerFlags = flags,
                        ptPixelLocation = new POINT { X = p.X, Y = p.Y },
                    },
                    touchMask = TOUCH_MASK_CONTACTAREA,
                    rcContact = new RECT { Left = p.X - 4, Top = p.Y - 4, Right = p.X + 4, Bottom = p.Y + 4 },
                },
            },
        };
        _lastInjectMs = nowMs;
        if (!InjectSyntheticPointerInput(_device, infos, 1))
        {
            _log.Warn(Category, $"合成タッチの送信に失敗しました（エラー {Marshal.GetLastWin32Error()}）。");
            return false;
        }

        return true;
    }

    public void Dispose()
    {
        if (_model is not null)
        {
            End(0);
        }

        if (_device != IntPtr.Zero)
        {
            DestroySyntheticPointerDevice(_device);
            _device = IntPtr.Zero;
        }
    }
}
