using System.Runtime.InteropServices;
using System.Windows.Forms;
using MagicTrackpadWin.Core.Input;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Hid;
using MagicTrackpadWin.Platform.Native;
using static MagicTrackpadWin.Platform.Native.User32;

namespace MagicTrackpadWin.Platform.Devices;

/// <summary>Raw Input で見える Precision Touchpad の入口（1台分）。</summary>
public sealed record PtpDeviceInfo(IntPtr Handle, string Name, int VendorId, int ProductId, PtpGeometry Geometry, string Description)
{
    /// <summary>同じ物理デバイスの HID コレクションと突き合わせるためのキー。</summary>
    public string InstanceKey => HidEnumerator.InstanceKeyOf(Name);

    public bool IsBluetooth => Name.Contains("{00001124-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// PTP ドライバーが作る Precision Touchpad の入口（UsagePage 0x0D / Usage 0x05）を Raw Input で受信する。
/// PTP の入口は Windows が独占しており CreateFile では読めない（エラー 32）が、Raw Input なら
/// RIDEV_INPUTSINK により本アプリの窓が前面でも背面でも受け取れる（2026-11-27 実機で確認）。
/// <para>受信は専用スレッドのメッセージ専用ウィンドウで行い、UI スレッドの混み具合に影響されないようにする。</para>
/// </summary>
public sealed class PtpRawInputReceiver : IDisposable
{
    private const string Category = "RawInput";
    private const int WmStop = WM_APP + 1;
    private static readonly IntPtr HwndMessage = new(-3);
    private readonly ILog _log;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private readonly Dictionary<IntPtr, Entry?> _devices = new();
    private MessageWindow? _window;
    private IntPtr _buffer;
    private int _bufferSize;
    private bool _disposed;

    public PtpRawInputReceiver(ILog log)
    {
        _log = log;
        _thread = new Thread(Run) { IsBackground = true, Name = "PtpRawInput", Priority = ThreadPriority.AboveNormal };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(5));
    }

    /// <summary>Raw Input の登録に成功したか。</summary>
    public bool IsRegistered { get; private set; }

    /// <summary>登録に失敗したときの理由。</summary>
    public string? RegistrationError { get; private set; }

    /// <summary>PTP レポートを受信した（受信スレッドから呼ばれる）。対応トラックパッドのものだけ通知する。</summary>
    public event Action<PtpDeviceInfo, PtpRawReport, byte[]>? ReportReceived;

    /// <summary>Precision Touchpad の追加（true）/取り外し（false）。引数は Raw Input のデバイスハンドル。</summary>
    public event Action<bool, IntPtr>? DeviceChanged;

    /// <summary>今つながっている対応トラックパッドの PTP 入口を列挙する（どのスレッドからでも呼べる）。</summary>
    public static IReadOnlyList<PtpDeviceInfo> EnumerateTrackpads(ILog? log = null)
    {
        uint count = 0;
        uint itemSize = (uint)Marshal.SizeOf<RAWINPUTDEVICELIST>();
        if (GetRawInputDeviceList(null, ref count, itemSize) != 0 || count == 0)
        {
            return Array.Empty<PtpDeviceInfo>();
        }

        var list = new RAWINPUTDEVICELIST[count];
        uint got = GetRawInputDeviceList(list, ref count, itemSize);
        if (got == uint.MaxValue)
        {
            return Array.Empty<PtpDeviceInfo>();
        }

        var result = new List<PtpDeviceInfo>();
        foreach (var d in list.Take((int)got))
        {
            if (d.dwType != RIM_TYPEHID)
            {
                continue;
            }

            using var parser = TryOpen(d.hDevice, log, out var info);
            if (parser is not null && info is not null)
            {
                result.Add(info);
            }
        }

        return result;
    }

    /// <summary>
    /// Raw Input のデバイスが対応トラックパッドの PTP 入口なら、解析器と情報を返す（それ以外は null）。
    /// 解析器は呼び出し側が破棄する。
    /// </summary>
    private static PtpHidParser? TryOpen(IntPtr device, ILog? log, out PtpDeviceInfo? info)
    {
        info = null;
        var di = new RID_DEVICE_INFO_HID { cbSize = (uint)Marshal.SizeOf<RID_DEVICE_INFO_HID>() };
        uint size = di.cbSize;
        if (GetRawInputDeviceInfo(device, RIDI_DEVICEINFO, ref di, ref size) == uint.MaxValue || di.dwType != RIM_TYPEHID)
        {
            return null;
        }

        if (di.usUsagePage != PtpHidParser.UsagePageDigitizer || di.usUsage != PtpHidParser.UsageTouchPad)
        {
            return null;
        }

        string name = GetDeviceName(device);
        int vid = (int)(di.dwVendorId & 0xFFFF), pid = (int)(di.dwProductId & 0xFFFF);
        if (!SupportedDevices.IsAppleTrackpad(vid, pid))
        {
            // 名前から取れる場合もある（ドライバーが VID を差し替えている場合の保険）。
            (vid, pid) = HidEnumerator.ParseIds(name);
            if (!SupportedDevices.IsAppleTrackpad(vid, pid))
            {
                log?.Debug(Category, $"対象外の Precision Touchpad を無視します: VID={di.dwVendorId:X4} PID={di.dwProductId:X4} {name}");
                return null;
            }
        }

        uint ppSize = 0;
        GetRawInputDeviceInfo(device, RIDI_PREPARSEDDATA, IntPtr.Zero, ref ppSize);
        if (ppSize == 0 || ppSize > 1 << 20)
        {
            log?.Warn(Category, $"トラックパッドの HID 記述子（プリパースデータ）を取得できませんでした: {name}");
            return null;
        }

        var bytes = new byte[ppSize];
        var tmp = Marshal.AllocHGlobal((int)ppSize);
        try
        {
            if (GetRawInputDeviceInfo(device, RIDI_PREPARSEDDATA, tmp, ref ppSize) == uint.MaxValue)
            {
                log?.Warn(Category, $"トラックパッドの HID 記述子を読めませんでした（エラー {Marshal.GetLastWin32Error()}）。");
                return null;
            }

            Marshal.Copy(tmp, bytes, 0, bytes.Length);
        }
        finally
        {
            Marshal.FreeHGlobal(tmp);
        }

        var parser = PtpHidParser.Create(bytes, out var error);
        if (parser is null)
        {
            log?.Warn(Category, $"トラックパッドのタッチ形式を解釈できませんでした: {error}");
            return null;
        }

        info = new PtpDeviceInfo(device, name, vid, pid, parser.Geometry, parser.Description);
        return parser;
    }

    private static string GetDeviceName(IntPtr device)
    {
        uint chars = 0;
        GetRawInputDeviceInfo(device, RIDI_DEVICENAME, IntPtr.Zero, ref chars);
        if (chars == 0 || chars > 4096)
        {
            return string.Empty;
        }

        var buf = Marshal.AllocHGlobal((int)chars * 2);
        try
        {
            return GetRawInputDeviceInfo(device, RIDI_DEVICENAME, buf, ref chars) == uint.MaxValue
                ? string.Empty
                : Marshal.PtrToStringUni(buf) ?? string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    private void Run()
    {
        try
        {
            _window = new MessageWindow(this);
            var rid = new[]
            {
                new RAWINPUTDEVICE
                {
                    usUsagePage = PtpHidParser.UsagePageDigitizer,
                    usUsage = PtpHidParser.UsageTouchPad,
                    dwFlags = RIDEV_INPUTSINK | RIDEV_DEVNOTIFY,
                    hwndTarget = _window.Handle,
                },
            };
            if (RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
            {
                IsRegistered = true;
                _log.Info(Category, "Precision Touchpad（0x0D/0x05）の Raw Input 受信を登録しました（背面でも受信）。");
            }
            else
            {
                RegistrationError = $"Raw Input の登録に失敗しました（エラー {Marshal.GetLastWin32Error()}）。";
                _log.Error(Category, RegistrationError);
            }
        }
        catch (Exception ex)
        {
            RegistrationError = $"受信用ウィンドウを作れませんでした: {ex.Message}";
            _log.Error(Category, RegistrationError, ex);
        }
        finally
        {
            _ready.Set();
        }

        if (_window is null)
        {
            return;
        }

        while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }

        foreach (var e in _devices.Values)
        {
            e?.Parser.Dispose();
        }

        _devices.Clear();
        if (_buffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_buffer);
            _buffer = IntPtr.Zero;
        }
    }

    private void HandleInput(IntPtr hRawInput)
    {
        uint headerSize = (uint)Marshal.SizeOf<RAWINPUTHEADER>();
        uint size = 0;
        GetRawInputData(hRawInput, RID_INPUT, IntPtr.Zero, ref size, headerSize);
        if (size == 0 || size > 1 << 16)
        {
            return;
        }

        if (_bufferSize < size)
        {
            if (_buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_buffer);
            }

            _buffer = Marshal.AllocHGlobal((int)size);
            _bufferSize = (int)size;
        }

        if (GetRawInputData(hRawInput, RID_INPUT, _buffer, ref size, headerSize) != size)
        {
            return;
        }

        var header = Marshal.PtrToStructure<RAWINPUTHEADER>(_buffer);
        if (header.dwType != RIM_TYPEHID || header.hDevice == IntPtr.Zero)
        {
            return;
        }

        var entry = GetEntry(header.hDevice);
        if (entry is null)
        {
            return;
        }

        // RAWHID: dwSizeHid(4) + dwCount(4) + bRawData[dwSizeHid * dwCount]
        var hid = _buffer + (int)headerSize;
        int each = Marshal.ReadInt32(hid, 0);
        int count = Marshal.ReadInt32(hid, 4);
        if (each <= 0 || count <= 0 || headerSize + 8 + ((long)each * count) > size)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            var raw = new byte[each];
            Marshal.Copy(hid + 8 + (i * each), raw, 0, each);
            var report = entry.Parser.Parse(raw, each);
            if (report is null)
            {
                continue;
            }

            try
            {
                ReportReceived?.Invoke(entry.Info, report, raw);
            }
            catch (Exception ex)
            {
                _log.Error(Category, "タッチレポートの処理中にエラーが発生しました。", ex);
            }
        }
    }

    private Entry? GetEntry(IntPtr device)
    {
        if (_devices.TryGetValue(device, out var known))
        {
            return known;
        }

        var parser = TryOpen(device, _log, out var info);
        Entry? entry = parser is not null && info is not null ? new Entry(info, parser) : null;
        if (entry is not null)
        {
            _log.Info(Category, $"トラックパッドのタッチ形式: {info!.Description}");
        }
        else
        {
            parser?.Dispose();
        }

        _devices[device] = entry;
        return entry;
    }

    private void HandleDeviceChange(int kind, IntPtr device)
    {
        bool arrival = kind == GIDC_ARRIVAL;
        if (!arrival && _devices.Remove(device, out var old))
        {
            old?.Parser.Dispose();
        }

        DeviceChanged?.Invoke(arrival, device);
    }

    private void Stop()
    {
        var rid = new[]
        {
            new RAWINPUTDEVICE { usUsagePage = PtpHidParser.UsagePageDigitizer, usUsage = PtpHidParser.UsageTouchPad, dwFlags = RIDEV_REMOVE, hwndTarget = IntPtr.Zero },
        };
        RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        _window?.DestroyHandle();
        PostQuitMessage(0);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_window is not null && _window.Handle != IntPtr.Zero)
        {
            PostMessage(_window.Handle, WmStop, IntPtr.Zero, IntPtr.Zero);
            _thread.Join(TimeSpan.FromSeconds(2));
        }

        _ready.Dispose();
    }

    private sealed record Entry(PtpDeviceInfo Info, PtpHidParser Parser);

    private sealed class MessageWindow : NativeWindow
    {
        private readonly PtpRawInputReceiver _owner;

        public MessageWindow(PtpRawInputReceiver owner)
        {
            _owner = owner;
            CreateHandle(new CreateParams { Caption = "MagicTrackpadWin.PtpInput", Parent = HwndMessage });
        }

        protected override void WndProc(ref Message m)
        {
            try
            {
                switch (m.Msg)
                {
                    case WM_INPUT:
                        _owner.HandleInput(m.LParam);
                        break;
                    case WM_INPUT_DEVICE_CHANGE:
                        _owner.HandleDeviceChange((int)m.WParam, m.LParam);
                        break;
                    case WmStop:
                        _owner.Stop();
                        return;
                }
            }
            catch (Exception ex)
            {
                _owner._log.Error(Category, "Raw Input の処理中にエラーが発生しました。", ex);
            }

            base.WndProc(ref m);
        }
    }
}
