using System.Runtime.InteropServices;
using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Native;
using static MagicTrackpadWin.Platform.Native.User32;

namespace MagicTrackpadWin.Platform.Input;

/// <summary>
/// SendInput を使って Windows へマウス・キーボード入力を送る。
/// ポインタ移動は絶対座標で送り、Windows の「ポインターの精度を高める」による二重加速を避ける。
/// </summary>
public sealed class SendInputInjector : IInputInjector
{
    private const string Category = "Inject";
    private static readonly int InputSize = Marshal.SizeOf<INPUT>();
    private readonly ILog _log;
    private readonly HashSet<MouseButtonKind> _held = new();
    private DateTime _lastFailureLog = DateTime.MinValue;

    public SendInputInjector(ILog log) => _log = log;

    /// <summary>送信に失敗した回数（管理者権限のウィンドウが前面にあるときなど）。</summary>
    public long FailureCount { get; private set; }

    public void MovePointer(int dx, int dy)
    {
        if (!GetCursorPos(out var cur))
        {
            return;
        }

        int vx = GetSystemMetrics(SM_XVIRTUALSCREEN), vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int vw = Math.Max(1, GetSystemMetrics(SM_CXVIRTUALSCREEN)), vh = Math.Max(1, GetSystemMetrics(SM_CYVIRTUALSCREEN));
        int tx = Math.Clamp(cur.X + dx, vx, vx + vw - 1);
        int ty = Math.Clamp(cur.Y + dy, vy, vy + vh - 1);

        var input = MouseInput(
            MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK,
            dx: ToAbsolute(tx - vx, vw),
            dy: ToAbsolute(ty - vy, vh));
        Send([input]);

        // 正規化座標の丸め誤差で1px ずれた場合は補正する（小さな動きが消えないように）。
        if (GetCursorPos(out var after) && (after.X != tx || after.Y != ty))
        {
            SetCursorPos(tx, ty);
        }
    }

    /// <summary>ピクセル位置を SendInput の絶対座標（0〜65535）に変換する。</summary>
    public static int ToAbsolute(int pixel, int size) => (int)Math.Min(65535, ((long)pixel * 65536 + size - 1) / size);

    public void Wheel(int vertical, int horizontal)
    {
        var list = new List<INPUT>(2);
        if (vertical != 0)
        {
            list.Add(MouseInput(MOUSEEVENTF_WHEEL, data: vertical));
        }

        if (horizontal != 0)
        {
            list.Add(MouseInput(MOUSEEVENTF_HWHEEL, data: horizontal));
        }

        if (list.Count > 0)
        {
            Send(list.ToArray());
        }
    }

    public void Button(MouseButtonKind button, bool down)
    {
        if (button == MouseButtonKind.None)
        {
            return;
        }

        if (down)
        {
            _held.Add(button);
        }
        else
        {
            _held.Remove(button);
        }

        Send([MouseInput(ButtonFlag(button, down))]);
    }

    public void Click(MouseButtonKind button, int count = 1)
    {
        if (button == MouseButtonKind.None)
        {
            return;
        }

        var inputs = new List<INPUT>();
        for (int i = 0; i < count; i++)
        {
            inputs.Add(MouseInput(ButtonFlag(button, true)));
            inputs.Add(MouseInput(ButtonFlag(button, false)));
        }

        Send(inputs.ToArray());
    }

    public void SendChord(KeyChord chord)
    {
        var inputs = new List<INPUT>();
        var mods = new List<int>();
        if (chord.Ctrl) mods.Add(KeyChord.VkControl);
        if (chord.Shift) mods.Add(KeyChord.VkShift);
        if (chord.Alt) mods.Add(KeyChord.VkMenu);
        if (chord.Win) mods.Add(KeyChord.VkLWin);
        foreach (var m in mods)
        {
            inputs.Add(KeyInput(m, false));
        }

        inputs.Add(KeyInput(chord.VirtualKey, false));
        inputs.Add(KeyInput(chord.VirtualKey, true));
        for (int i = mods.Count - 1; i >= 0; i--)
        {
            inputs.Add(KeyInput(mods[i], true));
        }

        Send(inputs.ToArray());
    }

    public void CtrlWheel(int delta)
    {
        if (delta == 0)
        {
            return;
        }

        // 利用者が実際に Ctrl を押している場合は、こちらで押し下げ・解放しない。
        bool ctrlHeld = (GetAsyncKeyState(KeyChord.VkControl) & 0x8000) != 0;
        var inputs = new List<INPUT>(3);
        if (!ctrlHeld)
        {
            inputs.Add(KeyInput(KeyChord.VkControl, false));
        }

        inputs.Add(MouseInput(MOUSEEVENTF_WHEEL, data: delta));
        if (!ctrlHeld)
        {
            inputs.Add(KeyInput(KeyChord.VkControl, true));
        }

        Send(inputs.ToArray());
    }

    public void ReleaseAll()
    {
        foreach (var b in _held.ToList())
        {
            Button(b, false);
        }

        _held.Clear();
    }

    private static uint ButtonFlag(MouseButtonKind button, bool down) => button switch
    {
        MouseButtonKind.Left => down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP,
        MouseButtonKind.Right => down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP,
        MouseButtonKind.Middle => down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP,
        _ => 0,
    };

    private static INPUT MouseInput(uint flags, int dx = 0, int dy = 0, int data = 0) => new()
    {
        type = INPUT_MOUSE,
        U = new InputUnion
        {
            mi = new MOUSEINPUT { dx = dx, dy = dy, mouseData = data, dwFlags = flags, dwExtraInfo = InjectedSignature },
        },
    };

    private static INPUT KeyInput(int vk, bool up)
    {
        uint flags = up ? KEYEVENTF_KEYUP : 0;
        if (KeyChord.IsExtendedKey(vk))
        {
            flags |= KEYEVENTF_EXTENDEDKEY;
        }

        return new INPUT
        {
            type = INPUT_KEYBOARD,
            U = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = (ushort)vk,
                    wScan = (ushort)MapVirtualKey((uint)vk, 0),
                    dwFlags = flags,
                    dwExtraInfo = InjectedSignature,
                },
            },
        };
    }

    private void Send(INPUT[] inputs)
    {
        uint sent = SendInput((uint)inputs.Length, inputs, InputSize);
        if (sent != inputs.Length)
        {
            FailureCount++;
            int err = Marshal.GetLastWin32Error();
            if (DateTime.Now - _lastFailureLog > TimeSpan.FromSeconds(10))
            {
                _lastFailureLog = DateTime.Now;
                _log.Warn(Category, $"入力を送れませんでした（エラー {err}）。管理者権限で動いているウィンドウには、本アプリも管理者として起動しないと入力できません。");
            }
        }
    }
}
