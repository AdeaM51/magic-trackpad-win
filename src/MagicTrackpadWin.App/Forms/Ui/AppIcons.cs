using System.Drawing.Imaging;
using MagicTrackpadWin.Core.Connection;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>絵をアイコン（.ico の形）にする。</summary>
public static class AppIcons
{
    /// <summary>exe に入れるアイコンの大きさ。</summary>
    public static readonly IReadOnlyList<int> FileSizes = [16, 20, 24, 28, 32, 40, 42, 48, 56, 64, 128, 256];

    /// <summary>タスクバーでの大きさ（拡大率100%のとき）。</summary>
    private const int TaskbarSize = 24;

    /// <summary>
    /// 窓のアイコン。題名の帯（小さいほう）とタスクバー（大きいほう）の実寸を入れて、Windows に伸び縮みさせない。
    /// </summary>
    /// <param name="dpi">窓の拡大率（96 = 100%）。</param>
    public static Icon Window(int dpi)
    {
        int small = SystemInformation.SmallIconSize.Width;
        int big = Math.Max(small, (int)Math.Round(TaskbarSize * dpi / 96.0));
        using var stream = new MemoryStream();
        WriteApp(stream, big == small ? [small] : [small, big]);
        stream.Position = 0;
        return new Icon(stream, big, big);
    }

    public static Icon Tray(int size, AppStatusKind kind, Color line)
    {
        using var art = IconArt.Tray(size, kind, line);
        using var stream = new MemoryStream();
        Write(stream, [art]);
        stream.Position = 0;
        return new Icon(stream, size, size);
    }

    /// <summary>アプリの絵を、指定した大きさぶん入れた .ico を書く。</summary>
    public static void WriteApp(Stream stream, IReadOnlyList<int> sizes)
    {
        var images = sizes.Select(s => IconArt.App(s)).ToList();
        try
        {
            Write(stream, images);
        }
        finally
        {
            images.ForEach(i => i.Dispose());
        }
    }

    /// <summary>.ico の形で書く。大きい絵（128 以上）は PNG、ほかは古い部品でも読める形（32bit の BMP）にする。</summary>
    private static void Write(Stream stream, IReadOnlyList<Bitmap> images)
    {
        var bodies = images.Select(i => i.Width >= 128 ? Png(i) : Dib(i)).ToList();
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write((ushort)0);
        w.Write((ushort)1);
        w.Write((ushort)images.Count);
        int offset = 6 + (16 * images.Count);
        for (int i = 0; i < images.Count; i++)
        {
            w.Write((byte)(images[i].Width % 256));
            w.Write((byte)(images[i].Height % 256));
            w.Write((ushort)0);
            w.Write((ushort)1);
            w.Write((ushort)32);
            w.Write(bodies[i].Length);
            w.Write(offset);
            offset += bodies[i].Length;
        }

        bodies.ForEach(w.Write);
    }

    private static byte[] Png(Bitmap image)
    {
        using var m = new MemoryStream();
        image.Save(m, ImageFormat.Png);
        return m.ToArray();
    }

    private static byte[] Dib(Bitmap image)
    {
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        int width = image.Width, height = image.Height;
        w.Write(40);
        w.Write(width);
        w.Write(height * 2);
        w.Write((ushort)1);
        w.Write((ushort)32);
        w.Write(new byte[24]);
        for (int y = height - 1; y >= 0; y--)
        {
            for (int x = 0; x < width; x++)
            {
                w.Write(image.GetPixel(x, y).ToArgb());
            }
        }

        // 透明な所の印（1 = 透明）。1行は4バイトの倍数にそろえる。
        for (int y = height - 1; y >= 0; y--)
        {
            var row = new byte[(width + 31) / 32 * 4];
            for (int x = 0; x < width; x++)
            {
                if (image.GetPixel(x, y).A == 0)
                {
                    row[x / 8] |= (byte)(0x80 >> (x % 8));
                }
            }

            w.Write(row);
        }

        w.Flush();
        return m.ToArray();
    }
}

/// <summary>通知領域のアイコン。大きさかタスクバーの明暗が変わったときだけ作り直す。</summary>
public sealed class TrayIconSet : IDisposable
{
    private static readonly Color DarkLine = Color.FromArgb(0x1B, 0x1F, 0x24);

    private readonly Dictionary<AppStatusKind, Icon> _icons = [];
    private int _size;
    private Color _line;

    /// <summary>線の色。明るいタスクバーでは濃い線、暗いタスクバーでは白い線。</summary>
    public static Color LineFor(bool lightTaskbar) => lightTaskbar ? DarkLine : Color.White;

    /// <summary>今の状態のアイコン。作り直したときは前の絵を捨てるので、受け取ったらすぐ差し替えること。</summary>
    public Icon Get(AppStatusKind kind, bool lightTaskbar)
    {
        int size = SystemInformation.SmallIconSize.Width;
        var line = LineFor(lightTaskbar);
        if (size != _size || line != _line)
        {
            Dispose();
            (_size, _line) = (size, line);
        }

        if (!_icons.TryGetValue(kind, out var icon))
        {
            icon = AppIcons.Tray(size, kind, line);
            _icons[kind] = icon;
        }

        return icon;
    }

    public void Dispose()
    {
        foreach (var icon in _icons.Values)
        {
            icon.Dispose();
        }

        _icons.Clear();
    }
}
