using System.Runtime.InteropServices;
using MagicTrackpadWin.Platform.Hid;
using MagicTrackpadWin.Platform.Input;
using MagicTrackpadWin.Platform.Native;

namespace MagicTrackpadWin.Platform.Tests;

public class NativeLayoutTests
{
    // Win32 構造体のサイズが x64 のネイティブ定義と一致することを確認する（ずれると入力注入が失敗する）。
    [Fact]
    public void StructSizes_MatchX64Native()
    {
        Assert.True(Environment.Is64BitProcess);
        Assert.Equal(40, Marshal.SizeOf<User32.INPUT>());
        Assert.Equal(96, Marshal.SizeOf<User32.POINTER_INFO>());
        Assert.Equal(144, Marshal.SizeOf<User32.POINTER_TOUCH_INFO>());
        Assert.Equal(152, Marshal.SizeOf<User32.POINTER_TYPE_INFO>());
        Assert.Equal(24, Marshal.SizeOf<User32.RAWINPUTHEADER>());
        Assert.Equal(16, Marshal.SizeOf<User32.RAWINPUTDEVICE>());
        Assert.Equal(32, Marshal.SizeOf<SetupApi.SP_DEVICE_INTERFACE_DATA>());
    }
}

public class HidPathTests
{
    [Theory]
    [InlineData(@"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0001004c_pid&0324&col02#8&1a2b3c4d&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x004C, 0x0324)]
    [InlineData(@"\\?\hid#vid_05ac&pid_0265&mi_01&col03#9&abc&0&0002#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x05AC, 0x0265)]
    [InlineData(@"\\?\hid#vid_046d&pid_c52b&mi_00#7&1&0&0000#{4d1e55b2}", 0x046D, 0xC52B)]
    public void ParseIds_HandlesBluetoothAndUsbPaths(string path, int vid, int pid)
    {
        Assert.Equal((vid, pid), HidEnumerator.ParseIds(path));
    }

    [Fact]
    public void InstanceKey_GroupsCollectionsOfSameDevice()
    {
        var a = @"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0001004c_pid&0324&col01#8&1a2b3c4d&0&0000#{4d1e55b2}";
        var b = @"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0001004c_pid&0324&col02#8&1a2b3c4d&0&0001#{4d1e55b2}";
        // 実機のパスと同じ形（col01 = マウス、col02 = 独自用途。番号は架空）。末尾のインスタンス番号も異なる。
        Assert.Equal(HidEnumerator.InstanceKeyOf(a), HidEnumerator.InstanceKeyOf(b));
        Assert.DoesNotContain("&col", HidEnumerator.InstanceKeyOf(a), StringComparison.Ordinal);
        var other = @"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0001004c_pid&0324&col02#8&20000000&0&0001#{4d1e55b2}";
        Assert.NotEqual(HidEnumerator.InstanceKeyOf(a), HidEnumerator.InstanceKeyOf(other));
    }

    [Theory]
    [InlineData(0x004C, 0x0324, true)]
    [InlineData(0x004C, 0x0265, true)]
    [InlineData(0x05AC, 0x0324, true)]
    [InlineData(0x004C, 0x0269, false)]
    [InlineData(0x046D, 0x0324, false)]
    public void SupportedDevices_RecognizesTrackpads(int vid, int pid, bool expected)
    {
        Assert.Equal(expected, SupportedDevices.IsAppleTrackpad(vid, pid));
    }

    [Fact]
    public void TouchCollection_RequiresVendorPageAndLength()
    {
        var vendor = new HidDeviceInfo("p", 0x4C, 0x324, 0xFF00, 1, 105, 0, 0, true, null);
        var mouse = vendor with { UsagePage = 0x0001, Usage = 0x0002, InputReportLength = 8 };
        Assert.True(SupportedDevices.IsTouchCollection(vendor));
        Assert.False(SupportedDevices.IsTouchCollection(mouse));
    }
}

public class InjectorMathTests
{
    [Theory]
    [InlineData(0, 1920)]
    [InlineData(1, 1920)]
    [InlineData(959, 1920)]
    [InlineData(1919, 1920)]
    [InlineData(2559, 2560)]
    [InlineData(5119, 5120)]
    public void ToAbsolute_RoundTripsToSamePixel(int pixel, int size)
    {
        int abs = SendInputInjector.ToAbsolute(pixel, size);
        Assert.InRange(abs, 0, 65535);
        // Windows は pixel = abs * size / 65536 で戻す。
        Assert.Equal(pixel, (int)((long)abs * size / 65536));
    }
}
