using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// Picking the scrolling direction with keys, the wheel or a middle-click; the live preview while capturing; changing
/// a first choice that can't scroll; and the editor stepping aside. Each case drives the real overlay with real input.
/// </summary>
internal static partial class UiFlowTests
{
    private const int MarkerTolerance = 10;

    /// <summary>
    /// The first arrow key, wheel turn or middle-click drag picks the direction; once something has been captured the
    /// capture stays on that axis. Each capture runs on a fresh test page in another process, the live preview is
    /// checked while it runs, and the stitched rows or columns are verified afterwards.
    /// </summary>
    public static async Task<(bool Passed, string Details)> OverlayDirectionsAsync(string folder)
    {
        var check = new Checklist();
        var notes = new List<string>();

        await DirectionCaseAsync(folder, horizontal: false, check, notes, "down arrow", async (overlay, area) =>
        {
            await InputDriver.KeysAsync(InputDriver.Down);
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Vertical, TimeSpan.FromSeconds(3)), "↓ starts a downward capture");
            var first = await WaitForPreviewAsync(overlay, vertical: true);
            check.Expect(first.Shown, $"the live preview shows the area as soon as the capture starts ({first.Details})");
            check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), "one press of ↓ scrolls one step");
            await InputDriver.HoldKeyAsync(InputDriver.Down, TimeSpan.FromSeconds(1.5));
            var grown = await WaitForPreviewAsync(overlay, vertical: true, longerThan: first.Length);
            check.Expect(grown.Shown && grown.Length > first.Length, $"the live preview grows with the capture ({first.Length} → {grown.Length} px)");
            await InputDriver.KeysAsync(InputDriver.Left);
            check.Expect(overlay.LiveStatus.Text.Contains("up and down", StringComparison.Ordinal), $"once something is captured, ← keeps the capture vertical and says why ('{overlay.LiveStatus.Text}')");
        });

        await DirectionCaseAsync(folder, horizontal: false, check, notes, "wheel down", async (overlay, area) =>
        {
            var middle = new Point(area.X + (area.Width / 2), area.Y + (area.Height / 2));
            await InputDriver.WheelAsync(middle, -InputDriver.Notch);
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Vertical, TimeSpan.FromSeconds(3)), "turning the wheel down starts a downward capture");
            check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), "the first wheel turn scrolls");
            for (int i = 0; i < 3; i++)
            {
                await InputDriver.WheelAsync(middle, -InputDriver.Notch); // now straight into the app; the capture follows it
            }

            await Task.Delay(1500);
            var preview = LivePreview(overlay, vertical: true);
            check.Expect(preview.Shown, $"the live preview shows the wheel capture ({preview.Details})");
        });

        await DirectionCaseAsync(folder, horizontal: false, check, notes, "middle-click drag", async (overlay, area) =>
        {
            var middle = new Point(area.X + (area.Width / 2), area.Y + (area.Height / 2));
            await InputDriver.MiddleDragAsync(middle, new Point(middle.X + 30, middle.Y + 140), TimeSpan.FromSeconds(2)); // down, drifting a little sideways like a hand does
            check.Expect(overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Vertical && LiveLength(overlay, vertical: true) > area.Height, "middle-click and move down auto-scrolls down");
        });

        await DirectionCaseAsync(folder, horizontal: true, check, notes, "right arrow", async (overlay, area) =>
        {
            await InputDriver.KeysAsync(InputDriver.Right);
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Horizontal, TimeSpan.FromSeconds(3)), "→ starts a sideways capture");
            await InputDriver.HoldKeyAsync(InputDriver.Right, TimeSpan.FromSeconds(1.2));
            check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: false) > area.Width, TimeSpan.FromSeconds(10)), "→ scrolls to the right");
            var preview = await WaitForPreviewAsync(overlay, vertical: false);
            check.Expect(preview.Shown, $"the live preview shows the sideways capture ({preview.Details})");
        });

        await DirectionCaseAsync(folder, horizontal: true, check, notes, "shift wheel", async (overlay, area) =>
        {
            var middle = new Point(area.X + (area.Width / 2), area.Y + (area.Height / 2));
            await InputDriver.WheelAsync(middle, -InputDriver.Notch, shift: true);
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Horizontal, TimeSpan.FromSeconds(3)), "Shift + wheel starts a sideways capture");
            check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: false) > area.Width, TimeSpan.FromSeconds(10)), "Shift + wheel scrolls to the right");
        });

        // The page scrolls only up and down, and Shift + wheel scrolls it down (as Chromium does for posted wheel
        // messages): one press of → must find that out, and ↓ must still be possible since nothing was captured.
        await DirectionCaseAsync(folder, horizontal: false, check, notes, "right then down", (overlay, area) =>
            RightThenDownAsync(overlay, area, check, "right then down"));

        await DirectionCaseAsync(
            folder,
            horizontal: false,
            check,
            notes,
            "editor in front",
            async (overlay, area) =>
            {
                await InputDriver.KeysAsync(InputDriver.Down);
                check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), "editor in front: ↓ scrolls the page that was behind the editor");
                await InputDriver.HoldKeyAsync(InputDriver.Down, TimeSpan.FromSeconds(1));
            },
            coverWith: area => CoverWithEditorAsync(folder, area, check));

        return check.Result(string.Join("; ", notes) + ".");
    }

    /// <summary>
    /// The same choices on a real web page in Edge, a Chromium browser like Chrome and Brave: ↓, the mouse wheel, and
    /// → on a page that can't scroll sideways followed by ↓.
    /// </summary>
    public static Task<(bool Passed, string Details)> OverlayEdgeDirectionsAsync(string folder) =>
        BrowserFixture.RunThroughOverlayAsync(folder, "edge-profile-directions", async (area, window) =>
        {
            var check = new Checklist();
            var notes = new List<string>();
            await EdgeCaseAsync(folder, window, area, check, notes, "web page down arrow", async overlay =>
            {
                await InputDriver.KeysAsync(InputDriver.Down);
                check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Vertical, TimeSpan.FromSeconds(3)), "web page: ↓ starts a downward capture");
                var first = await WaitForPreviewAsync(overlay, vertical: true);
                check.Expect(first.Shown, $"web page: the live preview shows the page right away ({first.Details})");
                check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), "web page: one press of ↓ scrolls the page");
                await InputDriver.HoldKeyAsync(InputDriver.Down, TimeSpan.FromSeconds(1.5));
                var grown = await WaitForPreviewAsync(overlay, vertical: true, longerThan: first.Length);
                check.Expect(grown.Shown && grown.Length > first.Length, $"web page: the live preview grows ({first.Length} → {grown.Length} px)");
            });

            await EdgeCaseAsync(folder, window, area, check, notes, "web page wheel", async overlay =>
            {
                var middle = new Point(area.X + (area.Width / 2), area.Y + (area.Height / 2));
                await InputDriver.WheelAsync(middle, -InputDriver.Notch);
                check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Vertical, TimeSpan.FromSeconds(3)), "web page: turning the wheel down starts a downward capture");
                check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), "web page: the first wheel turn scrolls the page");
                for (int i = 0; i < 4; i++)
                {
                    await InputDriver.WheelAsync(middle, -InputDriver.Notch); // a person keeps turning: now straight into the page
                    await Task.Delay(150);
                }

                await Task.Delay(2000);
            });

            await EdgeCaseAsync(folder, window, area, check, notes, "web page right then down", overlay =>
                RightThenDownAsync(overlay, area, check, "web page"));
            return check.Result(string.Join("; ", notes) + ".");
        });

    /// <summary>→ on a page that only scrolls up and down: one press is enough to say so, and ↓ then switches the axis.</summary>
    private static async Task RightThenDownAsync(CaptureOverlayWindow overlay, PixelRect area, Checklist check, string name)
    {
        await InputDriver.KeysAsync(InputDriver.Right);
        check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Horizontal, TimeSpan.FromSeconds(3)), $"{name}: → starts a sideways capture");
        check.Expect(
            await WaitUntil(() => overlay.LiveStatus.Text.Contains("doesn't scroll sideways", StringComparison.Ordinal), TimeSpan.FromSeconds(15)),
            $"{name}: one press of → finds out the page doesn't scroll sideways ('{overlay.LiveStatus.Text}')");
        await InputDriver.KeysAsync(InputDriver.Down);
        check.Expect(
            await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Vertical, TimeSpan.FromSeconds(3)),
            $"{name}: ↓ then switches to up and down, since nothing was captured yet");
        check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), $"{name}: and the page scrolls down");
        await InputDriver.HoldKeyAsync(InputDriver.Down, TimeSpan.FromSeconds(1));
        var preview = await WaitForPreviewAsync(overlay, vertical: true);
        check.Expect(preview.Shown, $"{name}: the live preview follows the new direction ({preview.Details})");
    }

    private static async Task DirectionCaseAsync(
        string folder,
        bool horizontal,
        Checklist check,
        List<string> notes,
        string name,
        Func<CaptureOverlayWindow, PixelRect, Task> drive,
        Func<PixelRect, Task<Window>>? coverWith = null)
    {
        var fixture = await StartFixtureAsync(folder, horizontal);
        if (fixture is not { } started)
        {
            check.Expect(false, $"{name}: the test page did not open");
            return;
        }

        var (process, area) = started;
        var coordinator = new CaptureCoordinator();
        CaptureResult? result = null;
        coordinator.Completed += (_, r) => result = r;
        Window? cover = null;
        try
        {
            cover = coverWith is null ? null : await coverWith(area);
            coordinator.Start(new AppSettings());
            await Task.Delay(700);
            if (cover is not null)
            {
                check.Expect(!cover.IsVisible, $"{name}: the editor steps aside during the capture, so the page behind it can be selected");
            }

            await InputDriver.DragAsync(new Point(area.X, area.Y), new Point(area.Right, area.Bottom));
            var overlay = Overlays().First(o => o.Monitor.Bounds.Contains(area.X + 5, area.Y + 5));
            await drive(overlay, area);
            await InputDriver.KeysAsync(InputDriver.Enter);
            await WaitUntil(() => result is not null, TimeSpan.FromSeconds(10));
            if (result is null)
            {
                check.Expect(false, $"{name}: Done produced no screenshot");
                return;
            }

            if (cover is not null)
            {
                check.Expect(await WaitUntil(() => cover.IsVisible, TimeSpan.FromSeconds(2)), $"{name}: the editor comes back after the capture");
            }

            Save(result.Image, folder, $"ui-direction-{name.Replace(' ', '-')}.png");
            double scale = Monitors.FromPoint(Monitors.GetAll(), area.X, area.Y).Scale;
            var (rowsOk, rows, details) = ScrollFixtureWindow.VerifyPartial(result.Image, scale, horizontal);
            bool grew = horizontal ? result.Image.Width > area.Width : result.Image.Height > area.Height;
            check.Expect(rowsOk && grew, $"{name}: {details} ({result.Image.Width}×{result.Image.Height} from {area.Width}×{area.Height})");
            notes.Add($"{name}: {rows} {(horizontal ? "columns" : "rows")}, {result.Image.Width}×{result.Image.Height} px");
        }
        finally
        {
            coordinator.Cancel();
            if (cover is EditorWindow editor)
            {
                editor.DiscardAndClose();
            }

            try
            {
                process.Kill();
            }
            catch (InvalidOperationException)
            {
                // already closed
            }

            process.Dispose();
        }
    }

    /// <summary>One capture of the Edge test page, started from the top of the page.</summary>
    private static async Task EdgeCaseAsync(string folder, IntPtr window, PixelRect area, Checklist check, List<string> notes, string name, Func<CaptureOverlayWindow, Task> drive)
    {
        // Back to the top of the page. Keys go only to the test window: nothing is sent unless it has the focus.
        if (!await BrowserFixture.BringToFrontAsync(window))
        {
            check.Expect(false, $"{name}: the test page could not get the focus, so no input was sent");
            return;
        }

        await InputDriver.ClickAsync(new Point(area.X + (area.Width * 0.75), area.Y + (area.Height / 2)));
        await InputDriver.KeysAsync(InputDriver.Control, InputDriver.Home);
        await Task.Delay(800);

        var coordinator = new CaptureCoordinator();
        CaptureResult? result = null;
        coordinator.Completed += (_, r) => result = r;
        try
        {
            coordinator.Start(new AppSettings());
            await Task.Delay(700);
            await InputDriver.DragAsync(new Point(area.X, area.Y), new Point(area.Right, area.Bottom));
            var overlay = Overlays().First(o => o.Monitor.Bounds.Contains(area.X + 5, area.Y + 5));
            await drive(overlay);
            await InputDriver.KeysAsync(InputDriver.Enter);
            await WaitUntil(() => result is not null, TimeSpan.FromSeconds(10));
            if (result is null)
            {
                check.Expect(false, $"{name}: Done produced no screenshot");
                return;
            }

            Save(result.Image, folder, $"ui-direction-{name.Replace(' ', '-')}.png");
            double scale = Monitors.FromPoint(Monitors.GetAll(), area.X, area.Y).Scale;
            var (rowsOk, rows, details) = ScrollFixtureWindow.VerifyPartial(result.Image, scale, horizontal: false, fromTop: false);
            check.Expect(rowsOk && result.Image.Height > area.Height, $"{name}: {details} ({result.Image.Width}×{result.Image.Height} from {area.Width}×{area.Height})");
            notes.Add($"{name}: {rows} rows, {result.Image.Width}×{result.Image.Height} px");
        }
        finally
        {
            coordinator.Cancel();
        }
    }

    /// <summary>An open editor, as after an earlier capture, placed right over the test page.</summary>
    private static async Task<Window> CoverWithEditorAsync(string folder, PixelRect area, Checklist check)
    {
        double scale = Monitors.FromPoint(Monitors.GetAll(), area.X, area.Y).Scale;
        var editor = new EditorWindow(SampleImage(500, 360), new TestEditorHost(folder), area) { Topmost = true };
        editor.Show();
        await Task.Delay(600);
        editor.Left = (area.X / scale) - 16;
        editor.Top = (area.Y / scale) - 16;
        editor.Width = (area.Width / scale) + 32;
        editor.Height = (area.Height / scale) + 32;
        await Task.Delay(400);
        var under = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = area.X + (area.Width / 2), Y = area.Y + (area.Height / 2) });
        check.Expect(under == new WindowInteropHelper(editor).Handle, "editor in front: an open editor covers the page before the capture");
        return editor;
    }

    /// <summary>Starts the scrolling test page in its own process ("another app") and reads where its content is.</summary>
    private static async Task<(Process Process, PixelRect Area)?> StartFixtureAsync(string folder, bool horizontal)
    {
        string areaFile = Path.Combine(folder, horizontal ? "fixture-area-horizontal.txt" : "fixture-area.txt");
        File.Delete(areaFile);
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.ArgumentList.Add(horizontal ? "--fixture-horizontal" : "--fixture");
        start.ArgumentList.Add(areaFile);
        var process = Process.Start(start) ?? throw new InvalidOperationException("The test page could not be started.");
        if (!await WaitUntil(() => File.Exists(areaFile), TimeSpan.FromSeconds(15)))
        {
            process.Kill();
            process.Dispose();
            return null;
        }

        await Task.Delay(400);
        int[] parts = File.ReadAllText(areaFile).Split(',').Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        return (process, new PixelRect(parts[0], parts[1], parts[2], parts[3]));
    }

    /// <summary>The growing screenshot's height (or width) as the capture bar shows it.</summary>
    private static int LiveLength(CaptureOverlayWindow overlay, bool vertical)
    {
        var parts = overlay.LiveSize.Text.Replace("px", string.Empty, StringComparison.Ordinal).Split('×', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && int.TryParse(parts[vertical ? 1 : 0], NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out int length) ? length : 0;
    }

    /// <summary>Waits (up to 4 s) until the live preview shows a picture longer than <paramref name="longerThan"/>.</summary>
    private static async Task<(bool Shown, int Length, string Details)> WaitForPreviewAsync(CaptureOverlayWindow overlay, bool vertical, int longerThan = 0)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(4);
        var state = LivePreview(overlay, vertical);
        while (!(state.Shown && state.Length > longerThan) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100);
            state = LivePreview(overlay, vertical);
        }

        return state;
    }

    /// <summary>
    /// The live preview as the user sees it: the card is shown, no window covers it, and its picture shows the
    /// captured page (the test page's row markers). Length is the picture's size along the capture.
    /// </summary>
    private static (bool Shown, int Length, string Details) LivePreview(CaptureOverlayWindow overlay, bool vertical)
    {
        var card = overlay.PreviewCard;
        if (!card.IsVisible || card.ActualWidth < 8 || card.ActualHeight < 8)
        {
            return (false, 0, "the preview card is hidden");
        }

        if (overlay.PreviewImage.Source is not BitmapSource picture || picture.PixelWidth < 2 || picture.PixelHeight < 2)
        {
            return (false, 0, "the preview card is empty");
        }

        var center = card.PointToScreen(new Point(card.ActualWidth / 2, card.ActualHeight / 2));
        var under = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = (int)center.X, Y = (int)center.Y });
        if (under != new WindowInteropHelper(overlay).Handle)
        {
            return (false, 0, $"another window covers the preview ({WindowLocator.GetClassName(under)})");
        }

        if (!ShowsMarkers(picture))
        {
            return (false, 0, "the preview doesn't show the captured page");
        }

        int length = vertical ? picture.PixelHeight : picture.PixelWidth;
        return (true, length, $"{picture.PixelWidth}×{picture.PixelHeight} px");
    }

    /// <summary>Whether a picture contains the test page's marker blue (rgb 0x30, any, 0xC0).</summary>
    private static bool ShowsMarkers(BitmapSource picture)
    {
        var converted = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        int stride = converted.PixelWidth * 4;
        var pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (Math.Abs(pixels[i + 2] - 0x30) <= MarkerTolerance && Math.Abs(pixels[i] - 0xC0) <= MarkerTolerance)
            {
                return true;
            }
        }

        return false;
    }
}
