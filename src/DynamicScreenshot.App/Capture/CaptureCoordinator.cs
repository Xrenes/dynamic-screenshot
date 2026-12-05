using System.Windows;
using System.Windows.Interop;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Capture;

/// <summary>What the user asked for when the capture ended (the overlay's action bar and shortcuts).</summary>
internal enum CaptureAction
{
    /// <summary>Open the screenshot, with what was drawn on it, in the editor (Enter).</summary>
    Edit,

    /// <summary>Copy to the clipboard (Ctrl + C).</summary>
    Copy,

    /// <summary>Save to the file the user chose (Ctrl + S).</summary>
    Save,

    /// <summary>Print (Ctrl + P).</summary>
    Print,

    /// <summary>Read the text in the area and copy it (Ctrl + Shift + C).</summary>
    CopyText,

    /// <summary>Copy the picture and open the chosen app or website to paste it into (the target is in SavePath).</summary>
    Share,
}

/// <summary>How to save or copy: format, JPEG quality, PDF layout, size (1 = full size) and selectable PDF text.</summary>
internal sealed record CaptureExport(ExportFormat Format, int JpegQuality, PdfExportOptions Pdf, double Scale, bool SelectableText);

/// <summary>A finished capture: the screenshot with what was drawn on it, what to do with it, and where it came from.</summary>
/// <param name="Start">How the editor carries on: the tool options and the tool that was in use on the overlay.</param>
/// <param name="SavePath">For <see cref="CaptureAction.Save"/>: the file the user chose.</param>
/// <param name="Export">The options picked in the save or copy panel (null: the saved defaults).</param>
internal sealed record CaptureResult(EditorDocument Document, CaptureAction Action, PixelRect ScreenArea, EditorStart? Start = null, string? SavePath = null, CaptureExport? Export = null)
{
    /// <summary>The captured pixels, without the drawings.</summary>
    public PixelBuffer Image => Document.Image;
}

/// <summary>
/// Freezes the screen, opens one overlay per monitor and collects the result. Only one capture runs at a time.
/// </summary>
internal sealed class CaptureCoordinator
{
    private readonly List<CaptureOverlayWindow> _overlays = [];

    /// <summary>This app's own windows hidden for the capture (see <see cref="IStepsAsideDuringCapture"/>).</summary>
    private readonly List<Window> _steppedAside = [];

    public event EventHandler<CaptureResult>? Completed;

    /// <summary>A capture ended without the picture the user asked for; the message says why, in plain words.</summary>
    public event EventHandler<string>? Failed;

    /// <summary>The Settings button on the overlay's tool bar: the capture closes and Settings opens.</summary>
    public event EventHandler? SettingsRequested;

    public bool IsActive => _overlays.Count > 0;

    /// <summary>Closes the capture (it would cover Settings) and asks the app to open Settings.</summary>
    internal void RequestSettings()
    {
        Cancel();
        SettingsRequested?.Invoke(this, EventArgs.Empty);
    }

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
        try
        {
            StepAside();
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
        }
        catch
        {
            CloseAll(); // no half-open capture, and the hidden windows come back
            throw;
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
        Log.Info($"Capture completed: {result.Image.Width}x{result.Image.Height} px, {result.Document.Annotations.Count} drawing(s), {result.Action}.");
        Completed?.Invoke(this, result);
    }

    internal void Cancel()
    {
        CloseAll();
        Log.Info("Capture cancelled.");
    }

    internal void Fail(string message)
    {
        CloseAll();
        Log.Warn($"Capture failed: {message}");
        Failed?.Invoke(this, message);
    }

    private void CloseAll()
    {
        var overlays = _overlays.ToList();
        _overlays.Clear();
        try
        {
            foreach (var overlay in overlays)
            {
                try
                {
                    overlay.CloseOverlay();
                }
                catch (InvalidOperationException ex)
                {
                    Log.Warn("A capture overlay could not be closed cleanly.", ex);
                }
            }
        }
        finally
        {
            ComeBack(); // the app's own windows always come back, whatever happened above
        }
    }

    /// <summary>
    /// Hides this app's visible editor and Settings windows before the screen is frozen, so the capture shows (and can
    /// scroll) the apps behind them instead. They disappear at once (no fade) and the screen is redrawn without them.
    /// </summary>
    private void StepAside()
    {
        var windows = Application.Current?.Windows.OfType<Window>().Where(w => w is IStepsAsideDuringCapture && w.IsVisible).ToList() ?? [];
        foreach (var window in windows)
        {
            SetTransitions(window, enabled: false);
            window.Hide();
            _steppedAside.Add(window);
        }

        if (_steppedAside.Count > 0)
        {
            NativeMethods.DwmFlush();
            NativeMethods.DwmFlush();
        }
    }

    /// <summary>Brings the hidden windows back without taking the focus (a new editor opens in front of them).</summary>
    private void ComeBack()
    {
        foreach (var window in _steppedAside)
        {
            bool activates = window.ShowActivated;
            try
            {
                window.ShowActivated = false;
                window.Show();
            }
            catch (InvalidOperationException ex)
            {
                Log.Warn("A window could not come back after the capture; it was closed meanwhile.", ex);
            }
            finally
            {
                window.ShowActivated = activates;
                SetTransitions(window, enabled: true);
            }
        }

        _steppedAside.Clear();
    }

    private static void SetTransitions(Window window, bool enabled)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        int disabled = enabled ? 0 : 1;
        NativeMethods.DwmSetWindowAttributeInt(hwnd, NativeMethods.DWMWA_TRANSITIONS_FORCEDISABLED, ref disabled, sizeof(int));
    }

    private void FocusOverlayUnderCursor()
    {
        NativeMethods.GetCursorPos(out var cursor);
        var target = _overlays.FirstOrDefault(o => o.Monitor.Bounds.Contains(cursor.X, cursor.Y)) ?? _overlays.FirstOrDefault();
        target?.FocusOverlay();
    }
}
