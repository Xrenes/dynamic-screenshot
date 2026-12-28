using System.Runtime.InteropServices;
using System.Windows;
using DynamicScreenshot.App.Interop;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>Real mouse and keyboard input for the UI tests. It moves the actual cursor.</summary>
internal static class InputDriver
{
    public const byte Control = 0x11;
    public const byte Shift = 0x10;
    public const byte Alt = 0x12;
    public const byte Enter = 0x0D;
    public const byte Escape = 0x1B;
    public const byte Space = 0x20;
    public const byte Delete = 0x2E;
    public const byte F9 = 0x78;
    public const byte OemPlus = 0xBB;
    public const byte Left = 0x25;
    public const byte Up = 0x26;
    public const byte Right = 0x27;
    public const byte Down = 0x28;
    public const byte Home = 0x24;
    public const int Notch = 120;
    private const uint LeftDown = 0x0002;
    private const uint LeftUp = 0x0004;
    private const uint RightDown = 0x0008;
    private const uint RightUp = 0x0010;
    private const uint Wheel = 0x0800;
    private const uint HorizontalWheel = 0x1000;
    private const uint KeyUp = 0x0002;
    private const uint ExtendedKey = 0x0001;

    public static void MoveTo(Point point) => NativeMethods.SetCursorPos((int)Math.Round(point.X), (int)Math.Round(point.Y));

    public static async Task ClickAsync(Point point)
    {
        MoveTo(point);
        await Task.Delay(90);
        mouse_event(LeftDown, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(40);
        mouse_event(LeftUp, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(220);
    }

    /// <summary>A right click; only ever aimed at one of the app's own windows (a right click elsewhere opens menus).</summary>
    public static async Task RightClickAsync(Point point)
    {
        MoveTo(point);
        await Task.Delay(90);
        mouse_event(RightDown, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(40);
        mouse_event(RightUp, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(220);
    }

    /// <summary>Presses the left button at <paramref name="point"/>, keeps it down for a while, then lets go.</summary>
    public static async Task PressAndHoldAsync(Point point, TimeSpan duration)
    {
        MoveTo(point);
        await Task.Delay(90);
        mouse_event(LeftDown, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(duration);
        mouse_event(LeftUp, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(220);
    }

    /// <summary>Two quick clicks at the same spot (well within the double-click time).</summary>
    public static async Task DoubleClickAsync(Point point)
    {
        MoveTo(point);
        await Task.Delay(90);
        for (int i = 0; i < 2; i++)
        {
            mouse_event(LeftDown, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(30);
            mouse_event(LeftUp, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(60);
        }

        await Task.Delay(220);
    }

    public static async Task DragAsync(Point from, Point to, int steps = 14)
    {
        MoveTo(from);
        await Task.Delay(110);
        mouse_event(LeftDown, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(70);
        for (int i = 1; i <= steps; i++)
        {
            MoveTo(new Point(from.X + ((to.X - from.X) * i / steps), from.Y + ((to.Y - from.Y) * i / steps)));
            await Task.Delay(18);
        }

        await Task.Delay(70);
        mouse_event(LeftUp, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(280);
    }

    /// <summary>Presses the left button at <paramref name="point"/> and keeps it down; <see cref="ReleaseAsync"/> lets go.</summary>
    public static async Task PressAsync(Point point)
    {
        MoveTo(point);
        await Task.Delay(110);
        mouse_event(LeftDown, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(70);
    }

    /// <summary>Moves the mouse in small steps, as a hand would (a drag, while the button is held).</summary>
    public static async Task GlideAsync(Point from, Point to, int steps = 12)
    {
        for (int i = 1; i <= steps; i++)
        {
            MoveTo(new Point(from.X + ((to.X - from.X) * i / steps), from.Y + ((to.Y - from.Y) * i / steps)));
            await Task.Delay(18);
        }

        await Task.Delay(120);
    }

    public static async Task ReleaseAsync()
    {
        mouse_event(LeftUp, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(280);
    }

    /// <summary>Presses the keys together (in order) and releases them in reverse.</summary>
    public static async Task KeysAsync(params byte[] keys)
    {
        foreach (byte key in keys)
        {
            keybd_event(key, 0, 0, UIntPtr.Zero);
        }

        await Task.Delay(40);
        for (int i = keys.Length - 1; i >= 0; i--)
        {
            keybd_event(keys[i], 0, KeyUp, UIntPtr.Zero);
        }

        await Task.Delay(220);
    }

    /// <summary>
    /// One wheel turn at <paramref name="at"/>: negative = toward the user (down); for the tilt wheel positive = right.
    /// With <paramref name="shift"/>, Shift is held during the turn (the usual way to scroll sideways).
    /// </summary>
    public static async Task WheelAsync(Point at, int delta, bool horizontal = false, bool shift = false)
    {
        MoveTo(at);
        await Task.Delay(90);
        if (shift)
        {
            keybd_event(Shift, 0, 0, UIntPtr.Zero);
            await Task.Delay(40);
        }

        mouse_event(horizontal ? HorizontalWheel : Wheel, 0, 0, delta, UIntPtr.Zero);
        if (shift)
        {
            await Task.Delay(60);
            keybd_event(Shift, 0, KeyUp, UIntPtr.Zero);
        }

        await Task.Delay(220);
    }

    /// <summary>Holds a key down for a while, so Windows sends repeated key presses, then releases it.</summary>
    public static async Task HoldKeyAsync(byte key, TimeSpan duration)
    {
        uint extended = key is Left or Up or Right or Down ? ExtendedKey : 0;
        var until = DateTime.UtcNow + duration;
        keybd_event(key, 0, extended, UIntPtr.Zero);
        await Task.Delay(500); // the usual delay before Windows starts repeating
        while (DateTime.UtcNow < until)
        {
            keybd_event(key, 0, extended, UIntPtr.Zero); // a repeat, as the keyboard would send it
            await Task.Delay(33);
        }

        keybd_event(key, 0, extended | KeyUp, UIntPtr.Zero);
        await Task.Delay(220);
    }

    /// <summary>Types lowercase letters.</summary>
    public static async Task TypeAsync(string letters)
    {
        foreach (char letter in letters.ToUpperInvariant())
        {
            await KeysAsync((byte)letter);
        }
    }

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extraInfo);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extraInfo);
}
