using System.Runtime.InteropServices;
using System.Windows.Forms;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Hid;
using MagicTrackpadWin.Platform.Native;
using static MagicTrackpadWin.Platform.Native.User32;

namespace MagicTrackpadWin.Platform.SystemIntegration;

/// <summary>
/// メッセージ専用の非表示ウィンドウ。HID デバイスの追加/削除通知と、
/// トラックパッドが出す通常マウス入力（Raw Input）を受け取る。UI スレッドで作成すること。
/// </summary>
public sealed class SystemMessageWindow : NativeWindow, IDisposable
{
    private const string Category = "SysMsg";
    private static readonly IntPtr HwndMessage = new(-3);
    private readonly ILog _log;
    private readonly Dictionary<IntPtr, bool> _trackpadHandles = new();
    private IntPtr _notification;

    public SystemMessageWindow(ILog log)
    {
        _log = log;
        CreateHandle(new CreateParams { Caption = "MagicTrackpadWin.Messages", Parent = HwndMessage });
        RegisterNotifications();
    }

    /// <summary>HID デバイスの追加（true）/削除（false）。引数はデバイスパス。</summary>
    public event Action<bool, string>? DeviceInterfaceChanged;

    /// <summary>トラックパッド自身がマウス移動・ボタン入力を出した。</summary>
    public event Action? TrackpadMouseActivity;

    /// <summary>トラックパッドではないマウスが動いた（プログラムが作った移動は含まない）。</summary>
    public event Action? OtherMouseMoved;

    private void RegisterNotifications()
    {
        HidNative.HidD_GetHidGuid(out var hidGuid);
        var filter = new DEV_BROADCAST_DEVICEINTERFACE
        {
            dbcc_size = Marshal.SizeOf<DEV_BROADCAST_DEVICEINTERFACE>(),
            dbcc_devicetype = DBT_DEVTYP_DEVICEINTERFACE,
            dbcc_classguid = hidGuid,
        };
        _notification = RegisterDeviceNotification(Handle, ref filter, DEVICE_NOTIFY_WINDOW_HANDLE);
        if (_notification == IntPtr.Zero)
        {
            _log.Warn(Category, $"デバイス通知の登録に失敗しました（エラー {Marshal.GetLastWin32Error()}）。定期検索で代替します。");
        }

        var rid = new[]
        {
            new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = Handle },
        };
        if (!RegisterRawInputDevices(rid, (uint)rid.Length, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            _log.Warn(Category, $"Raw Input の登録に失敗しました（エラー {Marshal.GetLastWin32Error()}）。ポインタ担当の自動判定が使えません。");
        }
    }

    protected override void WndProc(ref Message m)
    {
        try
        {
            if (m.Msg == WM_DEVICECHANGE)
            {
                HandleDeviceChange(m);
            }
            else if (m.Msg == WM_INPUT)
            {
                HandleRawInput(m.LParam);
            }
        }
        catch (Exception ex)
        {
            _log.Error(Category, "システム通知の処理中にエラーが発生しました。", ex);
        }

        base.WndProc(ref m);
    }

    private void HandleDeviceChange(Message m)
    {
        int evt = (int)m.WParam;
        if ((evt != DBT_DEVICEARRIVAL && evt != DBT_DEVICEREMOVECOMPLETE) || m.LParam == IntPtr.Zero)
        {
            return;
        }

        int type = Marshal.ReadInt32(m.LParam, 4);
        if (type != DBT_DEVTYP_DEVICEINTERFACE)
        {
            return;
        }

        // dbcc_name はヘッダ（size, devicetype, reserved, guid = 28 バイト）の直後から始まる。
        var name = Marshal.PtrToStringUni(m.LParam + 28);
        if (!string.IsNullOrEmpty(name))
        {
            _trackpadHandles.Clear();
            DeviceInterfaceChanged?.Invoke(evt == DBT_DEVICEARRIVAL, name);
        }
    }

    private void HandleRawInput(IntPtr hRawInput)
    {
        uint headerSize = (uint)Marshal.SizeOf<RAWINPUTHEADER>();
        uint size = 0;
        GetRawInputData(hRawInput, RID_INPUT, IntPtr.Zero, ref size, headerSize);
        if (size == 0 || size > 1024)
        {
            return;
        }

        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(hRawInput, RID_INPUT, buffer, ref size, headerSize) != size)
            {
                return;
            }

            var header = Marshal.PtrToStructure<RAWINPUTHEADER>(buffer);
            if (header.dwType != RIM_TYPEMOUSE || header.hDevice == IntPtr.Zero)
            {
                return;
            }

            // RAWMOUSE: usFlags(2) + 予約(2) + usButtonFlags(2) + usButtonData(2) + ulRawButtons(4) + lLastX(4) + lLastY(4)
            var body = buffer + (int)headerSize;
            ushort buttonFlags = (ushort)Marshal.ReadInt16(body, 4);
            int lastX = Marshal.ReadInt32(body, 12);
            int lastY = Marshal.ReadInt32(body, 16);
            bool moved = lastX != 0 || lastY != 0;
            if (!moved && buttonFlags == 0)
            {
                return;
            }

            if (IsTrackpad(header.hDevice))
            {
                TrackpadMouseActivity?.Invoke();
            }
            else if (moved)
            {
                OtherMouseMoved?.Invoke();
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private bool IsTrackpad(IntPtr device)
    {
        if (_trackpadHandles.TryGetValue(device, out var known))
        {
            return known;
        }

        uint chars = 0;
        GetRawInputDeviceInfo(device, RIDI_DEVICENAME, IntPtr.Zero, ref chars);
        bool result = false;
        if (chars > 0 && chars < 2048)
        {
            var buf = Marshal.AllocHGlobal((int)chars * 2);
            try
            {
                if (GetRawInputDeviceInfo(device, RIDI_DEVICENAME, buf, ref chars) > 0)
                {
                    var name = Marshal.PtrToStringUni(buf) ?? string.Empty;
                    var (vid, pid) = HidEnumerator.ParseIds(name);
                    result = SupportedDevices.IsAppleTrackpad(vid, pid);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        _trackpadHandles[device] = result;
        return result;
    }

    public void Dispose()
    {
        if (_notification != IntPtr.Zero)
        {
            UnregisterDeviceNotification(_notification);
            _notification = IntPtr.Zero;
        }

        DestroyHandle();
    }
}
