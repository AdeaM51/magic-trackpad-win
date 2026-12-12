using System.Buffers.Binary;

namespace MagicTrackpadWin.Core.Input;

/// <summary>
/// Magic Trackpad 2 / USB-C 版のマルチタッチ HID レポートを解析する。
/// データの形式は、Linux カーネルのドライバー（hid-magicmouse.c）で知った。読み取るコードは、このアプリのために書いたもの。
/// <para>Bluetooth: レポートID 0x31、ヘッダ 4 バイト + 指ごとに 9 バイト。</para>
/// <para>USB: レポートID 0x02、ヘッダ 12 バイト + 指ごとに 9 バイト（参考実装。本アプリは Bluetooth 前提）。</para>
/// </summary>
public static class AppleTrackpadReportParser
{
    public const byte BluetoothReportId = 0x31;
    public const byte UsbReportId = 0x02;
    public const int BluetoothHeaderSize = 4;
    public const int UsbHeaderSize = 12;
    public const int FingerSize = 9;
    public const int MaxFingers = 15;

    /// <summary>Bluetooth 接続でマルチタッチレポートを有効にするフィーチャーレポート（Linux と同じ値）。</summary>
    public static readonly byte[] EnableMultitouchBluetooth = [0xF1, 0x02, 0x01];

    /// <summary>レポートを解析する。対象外のレポートIDや長さ不足なら false。</summary>
    /// <param name="headerSizeOverride">実機でヘッダ長が異なる場合の調整用（設定の詳細項目）。null なら既定値。</param>
    public static bool TryParse(
        ReadOnlySpan<byte> report,
        double timestampMs,
        DeviceGeometry geometry,
        out TouchFrame? frame,
        int? headerSizeOverride = null)
    {
        frame = null;
        if (report.Length < 2)
        {
            return false;
        }

        int header = report[0] switch
        {
            BluetoothReportId => headerSizeOverride ?? BluetoothHeaderSize,
            UsbReportId => UsbHeaderSize,
            _ => -1,
        };
        if (header < 2 || report.Length < header)
        {
            return false;
        }

        int slots = Math.Min((report.Length - header) / FingerSize, MaxFingers);
        var contacts = new List<TouchContact>(slots);
        for (int i = 0; i < slots; i++)
        {
            var slot = report.Slice(header + (i * FingerSize), FingerSize);
            if (IsAllZero(slot))
            {
                // Windows の HID は短いレポートを 0 埋めして返すため、全 0 の枠は指なしとみなす。
                continue;
            }

            contacts.Add(DecodeFinger(slot, geometry));
        }

        bool button = (report[1] & 0x01) != 0;
        frame = new TouchFrame(timestampMs, contacts, button);
        return true;
    }

    /// <summary>
    /// 指1本分（9バイト）を解析する。
    /// <para>先頭の 4 バイトは、下の桁から順に並んだ 32 ビットの値。ビット 0〜12 が X、ビット 13〜25 が Y
    /// （どちらも符号付き）、ビット 30〜31 が状態で、0 なら指は離れている。</para>
    /// <para>残りの 5 バイトは、長径・短径・大きさ・圧力と、向き（上位 3 ビット）・指の番号（下位 4 ビット）。</para>
    /// </summary>
    public static TouchContact DecodeFinger(ReadOnlySpan<byte> slot, DeviceGeometry geometry)
    {
        uint packed = BinaryPrimitives.ReadUInt32LittleEndian(slot);
        int rawX = Signed13(packed);
        int rawY = -Signed13(packed >> 13); // 機器の値は奥が正。このアプリでは手前を正にする。
        byte last = slot[8];
        return new TouchContact(
            Id: last & 0x0F,
            X: geometry.ToMmX(rawX),
            Y: geometry.ToMmY(rawY),
            TouchMajor: slot[4],
            TouchMinor: slot[5],
            Pressure: slot[7],
            Orientation: (last >> 5) - 4,
            IsDown: (packed >> 30) != 0);
    }

    /// <summary>下の 13 ビットを、符号付きの整数として読む。</summary>
    private static int Signed13(uint bits)
    {
        int value = (int)(bits & 0x1FFF);
        return value < 0x1000 ? value : value - 0x2000;
    }

    /// <summary>テストとシミュレーター用に、指1本分のバイト列を作る（DecodeFinger の逆変換）。</summary>
    public static void EncodeFinger(Span<byte> dest, int id, int rawX, int rawY, byte major, byte minor, byte size, byte pressure, bool down)
    {
        dest[..FingerSize].Clear();
        int x13 = rawX & 0x1FFF;
        int y13 = (-rawY) & 0x1FFF;
        dest[0] = (byte)(x13 & 0xFF);
        dest[1] = (byte)(((x13 >> 8) & 0x1F) | ((y13 & 0x07) << 5));
        dest[2] = (byte)((y13 >> 3) & 0xFF);
        dest[3] = (byte)(((y13 >> 11) & 0x03) | (down ? 0x40 : 0x00));
        dest[4] = major;
        dest[5] = minor;
        dest[6] = size;
        dest[7] = pressure;
        dest[8] = (byte)((id & 0x0F) | (4 << 5));
    }

    /// <summary>テスト用：指の一覧から Bluetooth レポートを組み立てる。</summary>
    public static byte[] BuildBluetoothReport(DeviceGeometry geometry, bool button, params (int Id, double Xmm, double Ymm)[] fingers)
    {
        var report = new byte[BluetoothHeaderSize + (fingers.Length * FingerSize)];
        report[0] = BluetoothReportId;
        report[1] = (byte)(button ? 0x01 : 0x00);
        for (int i = 0; i < fingers.Length; i++)
        {
            var f = fingers[i];
            EncodeFinger(
                report.AsSpan(BluetoothHeaderSize + (i * FingerSize)),
                f.Id,
                geometry.ToRawX(f.Xmm),
                geometry.ToRawY(f.Ymm),
                major: 40,
                minor: 30,
                size: 20,
                pressure: 10,
                down: true);
        }

        return report;
    }

    private static bool IsAllZero(ReadOnlySpan<byte> span)
    {
        foreach (var b in span)
        {
            if (b != 0)
            {
                return false;
            }
        }

        return true;
    }
}
