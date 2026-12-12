using System.Runtime.InteropServices;
using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Native;
using static MagicTrackpadWin.Platform.Native.User32;

namespace MagicTrackpadWin.Platform.Zoom;

/// <summary>
/// 画面全体ズーム（Windows Magnification API の全画面変換）。ピンチに合わせて連続的に拡大し、
/// 拡大中はカーソルを追いかけて表示位置を動かす。主モニター全体が対象。
/// </summary>
public sealed class ScreenMagnificationBackend : IZoomBackend, IDisposable
{
    private const string Category = "ScreenZoom";
    private readonly ILog _log;
    private MagnifierViewModel? _view;
    private bool _initialized;
    private bool _unavailable;
    private double _maxLevel = 8;
    private double _lastFollowMs;

    public ScreenMagnificationBackend(ILog log) => _log = log;

    public ZoomMode Mode => ZoomMode.ScreenMagnification;

    public bool NeedsTick => _view?.IsZoomed == true;

    public double Level => _view?.Level ?? 1.0;

    public void Begin(ZoomContext context, double nowMs)
    {
        _maxLevel = context.Settings.MaxMagnification;
        EnsureInitialized();
    }

    public void Update(double logDelta, double nowMs)
    {
        if (_view is null || _unavailable || !GetCursorPos(out var p))
        {
            return;
        }

        _view.ZoomAt(p.X, p.Y, logDelta, _maxLevel);
        Apply();
    }

    public void End(double nowMs)
    {
    }

    public void Tick(double nowMs)
    {
        if (_view is null || !_view.IsZoomed || nowMs - _lastFollowMs < 15)
        {
            return;
        }

        _lastFollowMs = nowMs;
        if (GetCursorPos(out var p) && _view.Follow(p.X, p.Y))
        {
            Apply();
        }
    }

    public void ResetView()
    {
        if (_view is { IsZoomed: true })
        {
            _view.Reset();
            Apply();
            _log.Info(Category, "画面全体ズームを解除しました。");
        }
    }

    private void EnsureInitialized()
    {
        if (_initialized || _unavailable)
        {
            return;
        }

        try
        {
            if (!Magnification.MagInitialize())
            {
                _unavailable = true;
                _log.Error(Category, $"画面拡大機能を初期化できませんでした（エラー {Marshal.GetLastWin32Error()}）。この方式は使えません。");
                return;
            }
        }
        catch (DllNotFoundException ex)
        {
            _unavailable = true;
            _log.Error(Category, "この Windows には画面拡大機能（Magnification.dll）がありません。", ex);
            return;
        }

        _initialized = true;
        int w = GetSystemMetrics(SM_CXSCREEN), h = GetSystemMetrics(SM_CYSCREEN);
        _view = new MagnifierViewModel(0, 0, w, h);
    }

    private void Apply()
    {
        if (_view is null)
        {
            return;
        }

        if (!Magnification.MagSetFullscreenTransform((float)_view.Level, (int)Math.Round(_view.OffsetX), (int)Math.Round(_view.OffsetY)))
        {
            _unavailable = true;
            _log.Error(Category, $"画面拡大の設定に失敗しました（エラー {Marshal.GetLastWin32Error()}）。");
        }
    }

    public void Dispose()
    {
        if (_initialized)
        {
            try
            {
                _view?.Reset();
                Apply();
                Magnification.MagUninitialize();
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                _log.Warn(Category, "画面拡大の終了処理に失敗しました。", ex);
            }

            _initialized = false;
        }
    }
}

/// <summary>
/// 合成タッチ（Windows 10 1809 以降の合成ポインタ API）で2本指ピンチを再現する。
/// タッチ操作に対応したアプリ（Edge/Chrome、写真、地図、PDF ビューアーなど）でなめらかに拡大縮小できる。
/// </summary>
public sealed class TouchPinchBackend : IZoomBackend, IDisposable
{
    private const string Category = "TouchPinch";
    private readonly ILog _log;
    private IntPtr _device;
    private bool _unavailable;
    private TouchPinchModel? _model;
    private POINT _savedCursor;
    private uint _frameId;
    private double _lastInjectMs;

    public TouchPinchBackend(ILog log) => _log = log;

    public ZoomMode Mode => ZoomMode.TouchPinch;

    public bool NeedsTick => _model is not null;

    public void Begin(ZoomContext context, double nowMs)
    {
        if (!EnsureDevice() || !GetCursorPos(out _savedCursor))
        {
            return;
        }

        _model = new TouchPinchModel(_savedCursor.X, _savedCursor.Y, context.Settings.TouchSpreadPx);
        if (!Inject(POINTER_FLAG_INRANGE | POINTER_FLAG_INCONTACT | POINTER_FLAG_DOWN, nowMs))
        {
            _model = null;
        }
    }

    public void Update(double logDelta, double nowMs)
    {
        if (_model is null)
        {
            return;
        }

        var previous = _model.Points();
        if (_model.Apply(logDelta))
        {
            // 持ち替え: 一度指を離してから新しい間隔で置き直す。
            InjectAt(previous, POINTER_FLAG_UP, nowMs);
            Inject(POINTER_FLAG_INRANGE | POINTER_FLAG_INCONTACT | POINTER_FLAG_DOWN, nowMs);
        }
        else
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

    public void ResetView()
    {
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
            _device = CreateSyntheticPointerDevice(PT_TOUCH, 2, POINTER_FEEDBACK_DEFAULT);
        }
        catch (EntryPointNotFoundException)
        {
            _device = IntPtr.Zero;
        }

        if (_device == IntPtr.Zero)
        {
            _unavailable = true;
            _log.Error(Category, $"合成タッチ装置を作れませんでした（エラー {Marshal.GetLastWin32Error()}）。Windows 10 1809 以降が必要です。");
            return false;
        }

        return true;
    }

    private bool Inject(uint flags, double nowMs) => _model is not null && InjectAt(_model.Points(), flags, nowMs);

    private bool InjectAt((int X1, int Y1, int X2, int Y2) p, uint flags, double nowMs)
    {
        _frameId++;
        var infos = new[]
        {
            Contact(0, p.X1, p.Y1, flags),
            Contact(1, p.X2, p.Y2, flags),
        };
        _lastInjectMs = nowMs;
        if (!InjectSyntheticPointerInput(_device, infos, (uint)infos.Length))
        {
            _log.Warn(Category, $"合成タッチの送信に失敗しました（エラー {Marshal.GetLastWin32Error()}）。");
            return false;
        }

        return true;
    }

    private POINTER_TYPE_INFO Contact(uint id, int x, int y, uint flags) => new()
    {
        type = PT_TOUCH,
        touchInfo = new POINTER_TOUCH_INFO
        {
            pointerInfo = new POINTER_INFO
            {
                pointerType = PT_TOUCH,
                pointerId = id,
                frameId = _frameId,
                pointerFlags = flags,
                ptPixelLocation = new POINT { X = x, Y = y },
            },
            touchMask = TOUCH_MASK_CONTACTAREA,
            rcContact = new RECT { Left = x - 4, Top = y - 4, Right = x + 4, Bottom = y + 4 },
        },
    };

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
