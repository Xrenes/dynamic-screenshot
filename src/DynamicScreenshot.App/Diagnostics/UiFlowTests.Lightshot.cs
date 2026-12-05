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
            var directions = overlay.DirectionPanel.PointToScreen(new Point(0, overlay.DirectionPanel.ActualHeight));
            check.Expect(
                overlay.DirectionPanel.IsVisible && directions.Y <= tools.Y + 1 && Math.Abs(directions.X - tools.X) < 40,
                $"the ↑ ↓ ← → keys sit right above the tool bar (keys end at {directions.X:0},{directions.Y:0}; tools start at {tools.X:0},{tools.Y:0})");
            check.Expect(!overlay.IsScanLit, "no direction is lit before a capture");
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

            if (overlay.ToolButton("Pen") is { } pen)
            {
                await InputDriver.PressAndHoldAsync(Center(pen), TimeSpan.FromMilliseconds(800));
                check.Expect(
                    overlay.ActiveTool == EditorTool.Pen && overlay.OptionsCard.IsVisible && pen.IsChecked == true,
                    $"pressing and holding Pen picks it and opens all its options (tool {overlay.ActiveTool?.ToString() ?? "none"}, panel {(overlay.OptionsCard.IsVisible ? "open" : "closed")})");
                await InputDriver.KeysAsync(InputDriver.Escape);
                check.Expect(!overlay.OptionsCard.IsVisible && overlay.ActiveTool == EditorTool.Pen, "letting go kept the pen; Esc closes its panel");
                await InputDriver.KeysAsync(InputDriver.Escape);
            }

            if (overlay.ToolButton("Arrow") is { } arrowAgain)
            {
                await InputDriver.DoubleClickAsync(Center(arrowAgain));
                check.Expect(
                    overlay.ActiveTool == EditorTool.Arrow && overlay.OptionsCard.IsVisible,
                    $"double-clicking Arrow picks it and opens its options (tool {overlay.ActiveTool?.ToString() ?? "none"}, panel {(overlay.OptionsCard.IsVisible ? "open" : "closed")})");
                await InputDriver.KeysAsync(InputDriver.Escape);
                await InputDriver.KeysAsync(InputDriver.Escape);
            }

            check.Expect(overlay.ActiveTool is null && !overlay.OptionsCard.IsVisible, "Esc puts the tool down again");

            await InputDriver.ClickAsync(Center(overlay.SaveButton));
            check.Expect(overlay.OutputCard.IsVisible, "Save opens its options (format, size, quick save or save as)");
            await InputDriver.KeysAsync(InputDriver.Escape);
            await InputDriver.ClickAsync(Center(overlay.CopyButton));
            check.Expect(overlay.OutputCard.IsVisible, "Copy opens its options (image, half size, text)");
            await InputDriver.KeysAsync(InputDriver.Escape);
            check.Expect(!overlay.OutputCard.IsVisible && coordinator.IsActive, "Esc closes the options and keeps the area");

            var before = overlay.SelectedArea;
            await InputDriver.DragAsync(new Point(screen.X + 600, screen.Y + 480), new Point(screen.X + 610, screen.Y + 470));
            check.Expect(
                overlay.SelectedArea == before with { X = before.X + 10, Y = before.Y - 10 },
                $"without a tool, dragging inside moves the area ({before} → {overlay.SelectedArea})");

            await InputDriver.KeysAsync(InputDriver.Enter);
            await WaitUntil(() => result is not null, TimeSpan.FromSeconds(3));
            check.Expect(
                result is { Action: CaptureAction.Save, Image.Width: 440, Image.Height: 340, SavePath: not null } && result.Document.Annotations.Count == 1,
                $"Enter saves the area with its arrow straight away (got {result?.Action} {result?.Image.Width}×{result?.Image.Height}, {result?.Document.Annotations.Count} mark(s))");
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
    /// A drawing tool pauses (still lit) when a direction starts a scrolling capture, what was drawn stays on screen,
    /// and both come back when the lit direction (or Esc) stops a capture that captured nothing. The mouse wheel alone
    /// starts nothing. The live preview shows only while capturing.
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
            await InputDriver.KeysAsync(InputDriver.Down);
            await ExpectResumedAsync(overlay, check, "↓ pressed again");

            await InputDriver.WheelAsync(new Point(screen.X + 500, screen.Y + 350), -InputDriver.Notch);
            await Task.Delay(700);
            check.Expect(!overlay.IsCapturingLive, "the mouse wheel alone doesn't start a capture");

            await InputDriver.ClickAsync(Center(overlay.ScanButton));
            await ExpectPausedAsync(overlay, check, "the ↓ button");
            await InputDriver.ClickAsync(Center(overlay.ScanButton));
            await ExpectResumedAsync(overlay, check, "the ↓ button pressed again");

            await InputDriver.KeysAsync(InputDriver.Down);
            await ExpectPausedAsync(overlay, check, "↓ once more");
            await InputDriver.KeysAsync(InputDriver.Escape);
            await ExpectResumedAsync(overlay, check, "Esc");

            await InputDriver.KeysAsync(InputDriver.Escape);
            await InputDriver.KeysAsync(InputDriver.Escape);
            check.Expect(await WaitUntil(() => !coordinator.IsActive, TimeSpan.FromSeconds(2)), "two more Esc presses put the pen down and close the overlay");
            return check.Result("↓ and its button start a scrolling capture with the pen picked; the pen pauses but stays lit, the drawing stays on screen, the preview shows, and pressing the lit direction again (or Esc) brings everything back. The wheel alone starts nothing.");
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
        check.Expect(overlay.PausedTool == EditorTool.Pen && overlay.ActiveTool is null, $"{input}: the pen pauses");
        check.Expect(overlay.IsScanLit && overlay.DirectionPanel.IsVisible, $"{input}: the lock shows unlocked");
        check.Expect(await WaitUntil(() => overlay.PreviewCard.IsVisible, TimeSpan.FromSeconds(3)), $"{input}: the live preview appears once the capture starts");
        var preview = new Rect(Canvas.GetLeft(overlay.PreviewCard), Canvas.GetTop(overlay.PreviewCard), overlay.PreviewCard.Width, overlay.PreviewCard.Height);
        check.Expect(!preview.IntersectsWith(AreaInWindowUnits(overlay)), $"{input}: the live preview stays outside the area when there's room (preview {preview})");
        await Task.Delay(1200);
        check.Expect(!overlay.ToolPanel.IsVisible && !overlay.ActionPanel.IsVisible, $"{input}: while unlocked nothing can be edited: the tool and action bars stay away");
        check.Expect(await WaitUntil(() => overlay.LiveMarksShown, TimeSpan.FromSeconds(3)), $"{input}: the drawing stays on screen over the live page");
        await Task.Delay(700); // the backdrop can't scroll, so nothing gets captured
    }

    private static async Task ExpectResumedAsync(CaptureOverlayWindow overlay, Checklist check, string input)
    {
        check.Expect(await WaitUntil(() => !overlay.IsCapturingLive, TimeSpan.FromSeconds(3)), $"{input}: stops a capture that captured nothing");
        check.Expect(
            overlay.ActiveTool == EditorTool.Pen && overlay.PausedTool is null && overlay.ToolPanel.IsVisible,
            $"{input}: the pen comes back (tool {overlay.ActiveTool?.ToString() ?? "none"})");
        check.Expect(overlay.MarkCount == 1 && !overlay.PreviewCard.IsVisible, $"{input}: the drawing is still there and the preview is gone again");
        check.Expect(!overlay.IsScanLit && !overlay.LiveMarksShown, $"{input}: no direction lit, and the overlay shows the drawing itself again");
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
    /// Turns the wheel beside the page in a running scrolling capture (each turn scrolls it one step) until the capture
    /// reports the end of the page, or the time runs out. The status is watched as it changes. Turns are only sent
    /// while the capture runs and the overlay is under the mouse there, so none can reach another app.
    /// </summary>
    private static async Task<bool> ScrollToEndAsync(CaptureOverlayWindow overlay, PixelRect area, TimeSpan timeout)
    {
        bool reached = false;
        var status = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        void OnStatus(object? sender, EventArgs e) => reached |= overlay.LiveStatus.Text.Contains("Reached the end", StringComparison.Ordinal);
        status.AddValueChanged(overlay.LiveStatus, OnStatus);
        try
        {
            OnStatus(null, EventArgs.Empty);
            var outside = OutsidePoint(overlay, area);
            var deadline = DateTime.UtcNow + timeout;
            while (!reached && DateTime.UtcNow < deadline && overlay.IsCapturingLive)
            {
                var under = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = (int)outside.X, Y = (int)outside.Y });
                if (under != new WindowInteropHelper(overlay).Handle)
                {
                    Log.Warn($"Scroll test: {WindowLocator.GetClassName(under)} is under the mouse instead of the overlay; no more wheel turns are sent.");
                    break;
                }

                await InputDriver.WheelAsync(outside, -InputDriver.Notch);
                await WaitUntil(() => reached, TimeSpan.FromMilliseconds(150));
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
