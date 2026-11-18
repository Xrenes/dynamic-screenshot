using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Capture;

/// <summary>A finished capture: the pixels, whether the user only wanted them copied, and where they came from.</summary>
internal sealed record CaptureResult(PixelBuffer Image, bool CopyOnly, PixelRect ScreenArea);

/// <summary>
/// Freezes the screen, opens one overlay per monitor and collects the result. Only one capture runs at a time.
/// </summary>
internal sealed class CaptureCoordinator
{
    private readonly List<CaptureOverlayWindow> _overlays = [];

    public event EventHandler<CaptureResult>? Completed;

    public bool IsActive => _overlays.Count > 0;

    public void Start(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (IsActive)
        {
            FocusOverlayUnderCursor();
            return;
        }

        var monitors = Monitors.GetAll();
        if (monitors.Count == 0)
        {
            throw new InvalidOperationException("No display was found.");
        }

        var desktop = Monitors.VirtualBounds(monitors);
        var snapshot = ScreenCapture.Capture(desktop);
        var locator = WindowLocator.Snapshot();
        foreach (var monitor in monitors)
        {
            var area = monitor.Bounds.Offset(-desktop.X, -desktop.Y).Intersect(snapshot.Bounds);
            if (!area.IsEmpty)
            {
                _overlays.Add(new CaptureOverlayWindow(this, monitor, snapshot.Crop(area), locator, settings));
            }
        }

        foreach (var overlay in _overlays)
        {
            overlay.Show();
        }

        FocusOverlayUnderCursor();
        Log.Info($"Capture overlay opened on {_overlays.Count} display(s), desktop {desktop}.");
    }

    internal void OnSelectionStarted(CaptureOverlayWindow source)
    {
        foreach (var overlay in _overlays)
        {
            if (!ReferenceEquals(overlay, source))
            {
                overlay.ResetToHover();
            }
        }
    }

    internal void Complete(CaptureResult result)
    {
        CloseAll();
        Log.Info($"Capture completed: {result.Image.Width}x{result.Image.Height} px{(result.CopyOnly ? " (copy only)" : string.Empty)}.");
        Completed?.Invoke(this, result);
    }

    internal void Cancel()
    {
        CloseAll();
        Log.Info("Capture cancelled.");
    }

    private void CloseAll()
    {
        var overlays = _overlays.ToList();
        _overlays.Clear();
        foreach (var overlay in overlays)
        {
            overlay.CloseOverlay();
        }
    }

    private void FocusOverlayUnderCursor()
    {
        NativeMethods.GetCursorPos(out var cursor);
        var target = _overlays.FirstOrDefault(o => o.Monitor.Bounds.Contains(cursor.X, cursor.Y)) ?? _overlays.FirstOrDefault();
        target?.FocusOverlay();
    }
}
