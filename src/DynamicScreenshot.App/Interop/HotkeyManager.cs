using System.Runtime.InteropServices;
using System.Windows.Interop;
using DynamicScreenshot.Core.Settings;
using static DynamicScreenshot.App.Interop.NativeMethods;

namespace DynamicScreenshot.App.Interop;

/// <summary>Registers the global capture hotkey (Alt+S by default) on a hidden message-only window.</summary>
internal sealed class HotkeyManager : IDisposable
{
    private const int HotkeyId = 0x5D53;
    private readonly HwndSource _source;
    private bool _registered;
    private bool _disposed;

    public HotkeyManager()
    {
        var parameters = new HwndSourceParameters("DynamicScreenshot.Hotkeys")
        {
            ParentWindow = HWND_MESSAGE,
            WindowStyle = 0,
            Width = 0,
            Height = 0,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public event EventHandler? Pressed;

    public HotkeyGesture? Current { get; private set; }

    /// <summary>Registers the gesture, replacing any previous one. Returns a user-facing error on failure.</summary>
    public bool TryRegister(HotkeyGesture gesture, out string? error)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Unregister();
        if (!gesture.IsValid)
        {
            error = $"{gesture} is not a supported shortcut.";
            return false;
        }

        uint modifiers = (uint)gesture.Modifiers | MOD_NOREPEAT;
        if (!RegisterHotKey(_source.Handle, HotkeyId, modifiers, (uint)gesture.VirtualKey))
        {
            int code = Marshal.GetLastWin32Error();
            error = code == ERROR_HOTKEY_ALREADY_REGISTERED
                ? $"{gesture} is already used by another app. Choose a different shortcut in Settings."
                : $"Windows could not register {gesture} (error {code}).";
            return false;
        }

        _registered = true;
        Current = gesture;
        error = null;
        return true;
    }

    public void Unregister()
    {
        if (!_registered)
        {
            return;
        }

        UnregisterHotKey(_source.Handle, HotkeyId);
        _registered = false;
        Current = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Unregister();
        _source.RemoveHook(WndProc);
        _source.Dispose();
        _disposed = true;
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }
}
