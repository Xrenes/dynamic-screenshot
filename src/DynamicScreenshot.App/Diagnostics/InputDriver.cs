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
    private const uint LeftDown = 0x0002;
    private const uint LeftUp = 0x0004;
    private const uint KeyUp = 0x0002;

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
