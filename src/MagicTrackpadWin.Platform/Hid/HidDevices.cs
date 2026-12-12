using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using MagicTrackpadWin.Platform.Native;
using Microsoft.Win32.SafeHandles;

namespace MagicTrackpadWin.Platform.Hid;

/// <summary>HID の1つの入力口（トップレベルコレクション）の情報。</summary>
public sealed record HidDeviceInfo(
    string Path,
    int VendorId,
    int ProductId,
    ushort UsagePage,
    ushort Usage,
    int InputReportLength,
    int OutputReportLength,
    int FeatureReportLength,
    bool CanOpenForRead,
    string? ProductName)
{
    /// <summary>同じ物理デバイスに属するコレクションをまとめるためのキー（&amp;colNN より前）。</summary>
    public string InstanceKey => HidEnumerator.InstanceKeyOf(Path);

    public bool IsVendorDefined => UsagePage >= 0xFF00;

    public bool IsBluetooth => Path.Contains("{00001124-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase);

    public string Describe() =>
        string.Create(CultureInfo.InvariantCulture, $"VID={VendorId:X4} PID={ProductId:X4} UsagePage=0x{UsagePage:X4} Usage=0x{Usage:X4} In={InputReportLength} Out={OutputReportLength} Feat={FeatureReportLength} 読取={(CanOpenForRead ? "可" : "不可")} {(IsBluetooth ? "Bluetooth" : "USB/その他")}");
}

/// <summary>対応する Apple 製トラックパッドの判定。</summary>
public static class SupportedDevices
{
    public const int AppleBluetoothVendorId = 0x004C;
    public const int AppleUsbVendorId = 0x05AC;
    public const int MagicTrackpad2ProductId = 0x0265;
    public const int MagicTrackpadUsbCProductId = 0x0324;

    public static bool IsAppleTrackpad(int vendorId, int productId) =>
        (vendorId is AppleBluetoothVendorId or AppleUsbVendorId) &&
        (productId is MagicTrackpad2ProductId or MagicTrackpadUsbCProductId);

    public static string ModelName(int productId) => productId switch
    {
        MagicTrackpadUsbCProductId => "Magic Trackpad（USB-C）",
        MagicTrackpad2ProductId => "Magic Trackpad 2",
        _ => $"不明なモデル (PID {productId:X4})",
    };

    /// <summary>画面に出す短い名前。つながり方（USB・Bluetooth）を後ろに付けて使うので、「USB-C」は入れない。</summary>
    public static string ShortModelName(int productId) =>
        productId == MagicTrackpad2ProductId ? "Magic Trackpad 2" : "Magic Trackpad";

    /// <summary>マルチタッチレポートを受け取る候補か（独自用途のコレクションで、指1本以上入る長さ）。</summary>
    public static bool IsTouchCollection(HidDeviceInfo d) =>
        d.IsVendorDefined && d.InputReportLength >= 13;
}

public static partial class HidEnumerator
{
    [GeneratedRegex(@"vid[_&]([0-9a-f]{4,8})", RegexOptions.IgnoreCase)]
    private static partial Regex VidRegex();

    [GeneratedRegex(@"pid[_&]([0-9a-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex PidRegex();

    /// <summary>デバイスパスから VID/PID を取り出す（Bluetooth は "vid&amp;0001004c" 形式）。</summary>
    public static (int Vid, int Pid) ParseIds(string path)
    {
        var vm = VidRegex().Match(path);
        var pm = PidRegex().Match(path);
        int vid = 0, pid = 0;
        if (vm.Success)
        {
            var hex = vm.Groups[1].Value;
            vid = int.Parse(hex[^4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        if (pm.Success)
        {
            pid = int.Parse(pm.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        return (vid, pid);
    }

    /// <summary>
    /// 同じ物理デバイスのコレクションに共通するキーを作る。
    /// パスは「\\?\hid#ハードウェアID&amp;colNN#インスタンスID&amp;NNNN#{GUID}」の形で、
    /// コレクションごとに &amp;colNN とインスタンスID末尾の &amp;NNNN だけが異なる（実機で確認済み）。
    /// </summary>
    public static string InstanceKeyOf(string path)
    {
        var parts = path.ToLowerInvariant().Split('#');
        if (parts.Length < 3)
        {
            return path.ToLowerInvariant();
        }

        var hardware = parts[1];
        int col = hardware.IndexOf("&col", StringComparison.Ordinal);
        if (col >= 0)
        {
            hardware = hardware[..col];
        }

        var instance = parts[2];
        int last = instance.LastIndexOf('&');
        if (last > 0)
        {
            instance = instance[..last];
        }

        return $"{hardware}#{instance}";
    }

    /// <summary>HID デバイスのパスを列挙する。</summary>
    public static IReadOnlyList<string> EnumeratePaths()
    {
        HidNative.HidD_GetHidGuid(out var guid);
        var set = SetupApi.SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, SetupApi.DIGCF_PRESENT | SetupApi.DIGCF_DEVICEINTERFACE);
        if (set == IntPtr.Zero || set == new IntPtr(-1))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "HID デバイスの一覧を取得できませんでした。");
        }

        var paths = new List<string>();
        try
        {
            for (int i = 0; ; i++)
            {
                var data = new SetupApi.SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SetupApi.SP_DEVICE_INTERFACE_DATA>() };
                if (!SetupApi.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data))
                {
                    break;
                }

                SetupApi.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out int required, IntPtr.Zero);
                if (required <= 0)
                {
                    continue;
                }

                var buffer = Marshal.AllocHGlobal(required);
                try
                {
                    // SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize は x64 で 8。
                    Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupApi.SetupDiGetDeviceInterfaceDetail(set, ref data, buffer, required, out _, IntPtr.Zero))
                    {
                        var path = Marshal.PtrToStringUni(buffer + 4);
                        if (!string.IsNullOrEmpty(path))
                        {
                            paths.Add(path);
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
        }
        finally
        {
            SetupApi.SetupDiDestroyDeviceInfoList(set);
        }

        return paths;
    }

    /// <summary>対応トラックパッドのコレクションを列挙する（パスに VID/PID がないものは開いて確認）。</summary>
    public static IReadOnlyList<HidDeviceInfo> EnumerateTrackpadCollections()
    {
        var result = new List<HidDeviceInfo>();
        foreach (var path in EnumeratePaths())
        {
            var (vid, pid) = ParseIds(path);
            if (!SupportedDevices.IsAppleTrackpad(vid, pid))
            {
                continue;
            }

            var info = Inspect(path, vid, pid);
            if (info is not null)
            {
                result.Add(info);
            }
        }

        return result;
    }

    /// <summary>コレクションを開いて能力（レポート長など）を調べる。読み取りはしない。</summary>
    public static HidDeviceInfo? Inspect(string path, int vid, int pid)
    {
        using var handle = Kernel32.CreateFile(path, 0, Kernel32.FILE_SHARE_READ | Kernel32.FILE_SHARE_WRITE, IntPtr.Zero, Kernel32.OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return null;
        }

        if (!HidNative.HidD_GetPreparsedData(handle, out var preparsed))
        {
            return null;
        }

        HidNative.HIDP_CAPS caps;
        try
        {
            HidNative.HidP_GetCaps(preparsed, out caps);
        }
        finally
        {
            HidNative.HidD_FreePreparsedData(preparsed);
        }

        string? product = null;
        var buf = new char[128];
        if (HidNative.HidD_GetProductString(handle, buf, buf.Length * 2))
        {
            product = new string(buf).TrimEnd('\0');
        }

        bool canRead;
        using (var r = Kernel32.CreateFile(path, Kernel32.GENERIC_READ, Kernel32.FILE_SHARE_READ | Kernel32.FILE_SHARE_WRITE, IntPtr.Zero, Kernel32.OPEN_EXISTING, 0, IntPtr.Zero))
        {
            canRead = !r.IsInvalid;
        }

        return new HidDeviceInfo(path, vid, pid, caps.UsagePage, caps.Usage, caps.InputReportByteLength, caps.OutputReportByteLength, caps.FeatureReportByteLength, canRead, product);
    }

    public static SafeFileHandle OpenForRead(string path, bool overlapped) =>
        Kernel32.CreateFile(
            path,
            Kernel32.GENERIC_READ,
            Kernel32.FILE_SHARE_READ | Kernel32.FILE_SHARE_WRITE,
            IntPtr.Zero,
            Kernel32.OPEN_EXISTING,
            overlapped ? Kernel32.FILE_FLAG_OVERLAPPED : 0,
            IntPtr.Zero);
}
