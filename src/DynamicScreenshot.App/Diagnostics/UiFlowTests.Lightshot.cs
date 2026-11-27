using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// The capture overlay as Lightshot users know it, driven with real mouse and keyboard input on a test backdrop of
/// our own: select, resize on the spot, the tool bar beside the area and the action bar under it, drawing, undo,
/// the option panel, Esc in layers, Enter and Ctrl + C to finish — and the drawing tools pausing while a scrolling
/// capture runs and coming back when it stops.
/// </summary>
internal static partial class UiFlowTests
{
    public static async Task<(bool Passed, string Details)> OverlaySelectionAsync(string folder)
    {
        var check = new Checklist();
        var primary = Monitors.GetAll().FirstOrDefault(m => m.IsPrimary);
        if (primary is null)
        {
            return (false, "No primary display was found.");
        }

        // The area, its bars and the saved pictures all sit on a test backdrop of our own, so this test never
        // selects or saves what is on the user's screen.
        var screen = primary.Bounds;
        var stage = new PixelRect(screen.X + 220, screen.Y + 130, 560, 480);
        var backdrop = ShowBackdrop(stage, primary.Scale);
        var coordinator = new CaptureCoordinator();
        CaptureResult? result = null;
        coordinator.Completed += (_, r) => result = r;
        try
        {
            await Task.Delay(300);
            var overlay = await OpenAndSelectAsync(coordinator, screen, check);
            if (overlay is null)
            {
                return check.Result(string.Empty);
            }

            Save(ScreenCapture.Capture(stage), folder, "ui-overlay-selected.png");
            check.Expect(overlay.ToolPanel.IsVisible && overlay.ActionPanel.IsVisible, "the tool bar and the action bar appear with the area");
            var tools = overlay.ToolPanel.PointToScreen(new Point(0, 0));
            var actions = overlay.ActionPanel.PointToScreen(new Point(0, 0));
            check.Expect(
                tools.X >= screen.X + 700 && actions.Y >= screen.Y + 500,
                $"tools stand right of the area and actions lie under it, as in Lightshot (tools at {tools.X:0},{tools.Y:0}; actions at {actions.X:0},{actions.Y:0})");
            check.Expect(!overlay.PreviewCard.IsVisible && !overlay.Hud.IsVisible, "no scrolling preview before scrolling starts");
            check.Expect(overlay.SizeText.Text == "400 × 300", $"size label shows 400 × 300 (shows '{overlay.SizeText.Text}')");

            await InputDriver.DragAsync(new Point(screen.X + 700, screen.Y + 500), new Point(screen.X + 740, screen.Y + 540));
            check.Expect(overlay.SizeText.Text == "440 × 340", $"dragging the corner resizes the area on the spot (shows '{overlay.SizeText.Text}')");

            await InputDriver.KeysAsync((byte)'P');
            check.Expect(overlay.ActiveTool == EditorTool.Pen && overlay.ToolButton("Pen")?.IsChecked == true, "P picks the pen and lights it up on the tool bar");
            await InputDriver.DragAsync(new Point(screen.X + 360, screen.Y + 260), new Point(screen.X + 520, screen.Y + 330));
            check.Expect(overlay.MarkCount == 1 && overlay.SizeText.Text == "440 × 340", "dragging inside the area draws on it, and the area stays put");
            await InputDriver.KeysAsync(InputDriver.Control, (byte)'Z');
            check.Expect(overlay.MarkCount == 0, "Ctrl + Z undoes it");

            if (overlay.ToolButton("Arrow") is { } arrow)
            {
                await InputDriver.ClickAsync(Center(arrow));
            }

            check.Expect(overlay.ActiveTool == EditorTool.Arrow, "clicking Arrow on the tool bar picks it");
            await InputDriver.DragAsync(new Point(screen.X + 380, screen.Y + 420), new Point(screen.X + 560, screen.Y + 300));
            check.Expect(overlay.MarkCount == 1, "the arrow is drawn");
            if (overlay.ColorButton is { } color)
            {
                await InputDriver.ClickAsync(Center(color));
            }

            check.Expect(overlay.OptionsCard.IsVisible, "the color button opens the arrow's color and size");
            Save(ScreenCapture.Capture(stage), folder, "ui-overlay-drawn.png");
            await InputDriver.KeysAsync(InputDriver.Escape);
            check.Expect(!overlay.OptionsCard.IsVisible && overlay.ActiveTool == EditorTool.Arrow, "Esc closes the panel first and keeps the tool");
            await InputDriver.KeysAsync(InputDriver.Escape);
            check.Expect(overlay.ActiveTool is null && coordinator.IsActive, "the next Esc puts the tool down; the area stays");

            var before = overlay.SelectedArea;
            await InputDriver.DragAsync(new Point(screen.X + 600, screen.Y + 480), new Point(screen.X + 610, screen.Y + 470));
            check.Expect(
                overlay.SelectedArea == before with { X = before.X + 10, Y = before.Y - 10 },
                $"without a tool, dragging inside moves the area ({before} → {overlay.SelectedArea})");

            await InputDriver.KeysAsync(InputDriver.Enter);
            await WaitUntil(() => result is not null, TimeSpan.FromSeconds(3));
            check.Expect(
                result is { Action: CaptureAction.Edit, Image.Width: 440, Image.Height: 340 } && result.Document.Annotations.Count == 1,
                $"Enter hands the area and its arrow to the editor (got {result?.Action} {result?.Image.Width}×{result?.Image.Height}, {result?.Document.Annotations.Count} mark(s))");
            check.Expect(!Overlays().Any(o => o.IsVisible), "the overlay closes");

            result = null;
            if (await OpenAndSelectAsync(coordinator, screen, check) is not null)
            {
                await InputDriver.KeysAsync(InputDriver.Escape);
                check.Expect(await WaitUntil(() => !coordinator.IsActive, TimeSpan.FromSeconds(2)) && result is null, "Esc makes everything disappear at once when no tool is picked");
            }

            if (await OpenAndSelectAsync(coordinator, screen, check) is not null)
            {
                await InputDriver.KeysAsync((byte)'R');
                await InputDriver.DragAsync(new Point(screen.X + 340, screen.Y + 240), new Point(screen.X + 480, screen.Y + 330));
                await InputDriver.KeysAsync(InputDriver.Control, (byte)'C');
                await WaitUntil(() => result is not null, TimeSpan.FromSeconds(3));
                check.Expect(
                    result is { Action: CaptureAction.Copy } && result.Document.Annotations is [ShapeAnnotation { Kind: ShapeKind.Rectangle }],
                    $"R draws a rectangle and Ctrl + C copies the area with it (got {result?.Action}, {result?.Document.Annotations.Count} mark(s))");
            }

            return check.Result("Lightshot-style overlay: select, resize on the spot, tool bar beside and action bar under the area, pen and arrow, undo, color panel, Esc in layers, move, Enter and Ctrl + C.");
        }
        finally
        {
            if (coordinator.IsActive)
            {
                coordinator.Cancel();
            }

            backdrop.Close();
        }
    }

    /// <summary>
    /// A drawing tool pauses when an arrow key or the mouse wheel starts a scrolling capture, and comes back — with
    /// what was drawn — when the capture stops before anything was captured. The live preview shows only while scrolling.
    /// </summary>
    public static async Task<(bool Passed, string Details)> OverlayToolsPauseAsync(string folder)
    {
        var check = new Checklist();
        var primary = Monitors.GetAll().FirstOrDefault(m => m.IsPrimary);
        if (primary is null)
        {
            return (false, "No primary display was found.");
        }

        var screen = primary.Bounds;
        var stage = new PixelRect(screen.X + 220, screen.Y + 130, 560, 480);
        var backdrop = ShowBackdrop(stage, primary.Scale); // a plain window: it can't scroll, so nothing gets captured
        var coordinator = new CaptureCoordinator();
        try
        {
            await Task.Delay(300);
            var overlay = await OpenAndSelectAsync(coordinator, screen, check);
            if (overlay is null)
            {
                return check.Result(string.Empty);
            }

            await InputDriver.KeysAsync((byte)'P');
            await InputDriver.DragAsync(new Point(screen.X + 360, screen.Y + 260), new Point(screen.X + 520, screen.Y + 330));
            check.Expect(overlay.MarkCount == 1 && !overlay.PreviewCard.IsVisible, "the pen draws, and there is no preview before scrolling");
            Save(ScreenCapture.Capture(stage), folder, "ui-overlay-before-scrolling.png");

            await InputDriver.KeysAsync(InputDriver.Down);
            await ExpectPausedAsync(overlay, check, "↓");
            await InputDriver.KeysAsync(InputDriver.Escape);
            await ExpectResumedAsync(overlay, check, "↓");

            await InputDriver.WheelAsync(new Point(screen.X + 500, screen.Y + 350), -InputDriver.Notch);
            await ExpectPausedAsync(overlay, check, "the mouse wheel");
            await InputDriver.KeysAsync(InputDriver.Escape);
            await ExpectResumedAsync(overlay, check, "the mouse wheel");

            await InputDriver.KeysAsync(InputDriver.Escape);
            await InputDriver.KeysAsync(InputDriver.Escape);
            check.Expect(await WaitUntil(() => !coordinator.IsActive, TimeSpan.FromSeconds(2)), "two more Esc presses put the pen down and close the overlay");
            return check.Result("↓ and the mouse wheel start a scrolling capture with the pen picked; the pen pauses, the preview shows, and both come back as they were when the capture stops.");
        }
        finally
        {
            if (coordinator.IsActive)
            {
                coordinator.Cancel();
            }

            backdrop.Close();
        }
    }

    private static async Task ExpectPausedAsync(CaptureOverlayWindow overlay, Checklist check, string input)
    {
        check.Expect(await WaitUntil(() => overlay.IsCapturingLive, TimeSpan.FromSeconds(3)), $"{input} starts the scrolling capture even with the pen picked");
        check.Expect(overlay.PausedTool == EditorTool.Pen && overlay.ActiveTool is null && !overlay.ToolPanel.IsVisible, $"{input}: the pen pauses and the tool bar steps aside");
        check.Expect(await WaitUntil(() => overlay.PreviewCard.IsVisible, TimeSpan.FromSeconds(3)), $"{input}: the live preview appears once scrolling starts");
        await Task.Delay(1500); // the backdrop can't scroll, so nothing gets captured
    }

    private static async Task ExpectResumedAsync(CaptureOverlayWindow overlay, Checklist check, string input)
    {
        check.Expect(await WaitUntil(() => !overlay.IsCapturingLive, TimeSpan.FromSeconds(3)), $"{input}: Esc stops a capture that captured nothing");
        check.Expect(
            overlay.ActiveTool == EditorTool.Pen && overlay.PausedTool is null && overlay.ToolPanel.IsVisible,
            $"{input}: the pen comes back after scrolling (tool {overlay.ActiveTool?.ToString() ?? "none"})");
        check.Expect(overlay.MarkCount == 1 && !overlay.PreviewCard.IsVisible, $"{input}: the drawing is still there and the preview is gone again");
    }

    /// <summary>Opens the overlay and drags out a 400 × 300 area on the test backdrop.</summary>
    private static async Task<CaptureOverlayWindow?> OpenAndSelectAsync(CaptureCoordinator coordinator, PixelRect screen, Checklist check)
    {
        coordinator.Start(new AppSettings());
        await Task.Delay(700);
        var overlay = Overlays().FirstOrDefault(o => o.Monitor.IsPrimary);
        check.Expect(overlay is not null, "the overlay opens on the primary display");
        if (overlay is null)
        {
            return null;
        }

        await InputDriver.DragAsync(new Point(screen.X + 300, screen.Y + 200), new Point(screen.X + 700, screen.Y + 500));
        return overlay;
    }

    /// <summary>
    /// Holds ↓ in a running scrolling capture until it reports the end of the page (or the time runs out). The status
    /// is watched as it changes (a later ↓ step replaces "Reached the end" within moments), and keys are only sent
    /// while the capture is running and the overlay really is the foreground window, so none can reach another app.
    /// </summary>
    private static async Task<bool> ScrollToEndAsync(CaptureOverlayWindow overlay, TimeSpan timeout)
    {
        bool reached = false;
        var status = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        void OnStatus(object? sender, EventArgs e) => reached |= overlay.LiveStatus.Text.Contains("Reached the end", StringComparison.Ordinal);
        status.AddValueChanged(overlay.LiveStatus, OnStatus);
        try
        {
            OnStatus(null, EventArgs.Empty);
            var deadline = DateTime.UtcNow + timeout;
            while (!reached && DateTime.UtcNow < deadline && overlay.IsCapturingLive)
            {
                if (!HasForeground(overlay))
                {
                    Log.Warn($"Scroll test: the overlay lost the foreground to {WindowLocator.GetClassName(NativeMethods.GetForegroundWindow())}; no more keys are sent.");
                    break;
                }

                await InputDriver.HoldKeyAsync(InputDriver.Down, TimeSpan.FromSeconds(1.5));
                await WaitUntil(() => reached, TimeSpan.FromSeconds(1));
            }

            return reached;
        }
        finally
        {
            status.RemoveValueChanged(overlay.LiveStatus, OnStatus);
        }
    }

    private static bool HasForeground(Window window) => NativeMethods.GetForegroundWindow() == new WindowInteropHelper(window).Handle;
}
