using System.ComponentModel;
using System.Runtime.InteropServices;
using DynamicScreenshot.Core.Imaging;
using static DynamicScreenshot.App.Interop.NativeMethods;

namespace DynamicScreenshot.App.Interop;

/// <summary>One-off screen capture of a rectangle in physical screen pixels.</summary>
internal static class ScreenCapture
{
    public static PixelBuffer Capture(PixelRect area)
    {
        using var grabber = new RegionGrabber(area.Width, area.Height);
        return grabber.Grab(area.X, area.Y);
    }
}

/// <summary>
/// A reusable GDI capture surface for grabbing a fixed-size screen region many times (scrolling capture).
/// Not thread-safe: create and use it on a single thread.
/// </summary>
internal sealed class RegionGrabber : IDisposable
{
    private const int OpaqueAlpha = unchecked((int)0xFF000000);

    private readonly IntPtr _screenDc;
    private readonly IntPtr _memoryDc;
    private readonly IntPtr _bitmap;
    private readonly IntPtr _previousObject;
    private readonly IntPtr _bits;
    private bool _disposed;

    public RegionGrabber(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;

        _screenDc = GetDC(IntPtr.Zero);
        if (_screenDc == IntPtr.Zero)
        {
            throw new Win32Exception("Could not access the screen.");
        }

        _memoryDc = CreateCompatibleDC(_screenDc);
        var info = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = width,
                biHeight = -height, // negative = top-down rows
                biPlanes = 1,
                biBitCount = 32,
            },
        };

        _bitmap = CreateDIBSection(_screenDc, ref info, 0, out _bits, IntPtr.Zero, 0);
        if (_bitmap == IntPtr.Zero || _bits == IntPtr.Zero)
        {
            int error = Marshal.GetLastWin32Error();
            DeleteDC(_memoryDc);
            ReleaseDC(IntPtr.Zero, _screenDc);
            throw new Win32Exception(error, $"Could not create a {width}x{height} capture surface.");
        }

        _previousObject = SelectObject(_memoryDc, _bitmap);
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Copies the screen rectangle starting at (<paramref name="screenX"/>, <paramref name="screenY"/>).</summary>
    public PixelBuffer Grab(int screenX, int screenY)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!BitBlt(_memoryDc, 0, 0, Width, Height, _screenDc, screenX, screenY, SRCCOPY | CAPTUREBLT))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "The screen could not be captured.");
        }

        GdiFlush();
        var pixels = new int[Width * Height];
        Marshal.Copy(_bits, pixels, 0, pixels.Length);
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] |= OpaqueAlpha; // GDI leaves the alpha byte undefined.
        }

        return PixelBuffer.Wrap(Width, Height, pixels);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SelectObject(_memoryDc, _previousObject);
        DeleteObject(_bitmap);
        DeleteDC(_memoryDc);
        ReleaseDC(IntPtr.Zero, _screenDc);
    }
}
