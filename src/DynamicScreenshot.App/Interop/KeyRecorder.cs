using System.Runtime.InteropServices;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Interop;

/// <summary>
/// Listens for the next shortcut while Settings records one. It sees keys before Windows does, so Print Screen, Win
/// combinations, Tab or Alt + Space can be picked without setting anything off. It exists only while recording, keeps
/// nothing but the keys held right now, and lets go of the keyboard once they are released.
/// </summary>
internal sealed class KeyRecorder : IDisposable
{
    private const int KeyboardHook = 13; // WH_KEYBOARD_LL
    private const int KeyUpFlag = 0x80;
    private readonly HookProc _proc; // kept alive for as long as Windows may call it
    private readonly HashSet<int> _held = [];
    private IntPtr _hook;
    private bool _finished;

    public KeyRecorder()
    {
        _proc = OnKey;
        _hook = SetWindowsHookEx(KeyboardHook, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            Log.Warn($"The shortcut recorder could not listen to the keyboard (error {Marshal.GetLastWin32Error()}).");
        }
    }

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    public bool IsListening => _hook != IntPtr.Zero;

    /// <summary>A key that isn't Ctrl, Alt, Shift or Win was pressed; return true when that ends the recording.</summary>
    public Func<HotkeyGesture, bool>? Pressed { get; set; }

    /// <summary>The held Ctrl, Alt, Shift and Win keys changed.</summary>
    public Action<HotkeyModifiers>? ModifiersChanged { get; set; }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    /// <summary>Stops recording; keys still held are kept from other windows until they are released.</summary>
    public void Finish()
    {
        _finished = true;
        if (_held.Count == 0)
        {
            Dispose();
        }
    }

    private IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        if (code < 0 || _hook == IntPtr.Zero)
        {
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        int key = Marshal.ReadInt32(data);
        bool up = (Marshal.ReadInt32(data, 8) & KeyUpFlag) != 0;
        if (up)
        {
            if (!_held.Remove(key))
            {
                return CallNextHookEx(IntPtr.Zero, code, message, data); // pressed before recording began
            }

            if (_finished)
            {
                if (_held.Count == 0)
                {
                    Dispose();
                }
            }
            else if (ModifierOf(key) != HotkeyModifiers.None)
            {
                ModifiersChanged?.Invoke(Modifiers());
            }

            return 1;
        }

        bool isNew = _held.Add(key);
        if (isNew && !_finished)
        {
            if (ModifierOf(key) != HotkeyModifiers.None)
            {
                ModifiersChanged?.Invoke(Modifiers());
            }
            else if (Pressed?.Invoke(new HotkeyGesture(Modifiers(), key)) == true)
            {
                _finished = true;
            }
        }

        return 1;
    }

    private HotkeyModifiers Modifiers() => _held.Aggregate(HotkeyModifiers.None, (all, key) => all | ModifierOf(key));

    private static HotkeyModifiers ModifierOf(int key) => key switch
    {
        0x10 or 0xA0 or 0xA1 => HotkeyModifiers.Shift,
        0x11 or 0xA2 or 0xA3 => HotkeyModifiers.Control,
        0x12 or 0xA4 or 0xA5 => HotkeyModifiers.Alt,
        0x5B or 0x5C => HotkeyModifiers.Windows,
        _ => HotkeyModifiers.None,
    };

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int kind, HookProc proc, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);
}
