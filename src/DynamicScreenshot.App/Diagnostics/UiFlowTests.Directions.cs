using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// The scrolling capture's directions: the ↑ ↓ ← → buttons above the tool bar and the arrow keys start it, the page
/// moves only when the user scrolls it (never by itself, never from a held key), the lit button follows the scrolling,
/// and pressing it again stops. Also: the live preview, a first choice that can't scroll, the editor stepping aside,
/// and drawing in the middle of a capture. Each case drives the real overlay with real input on a test page.
/// </summary>
internal static partial class UiFlowTests
{
    private const int MarkerTolerance = 10;

    /// <summary>The last capture a direction case produced, and what was under a mark drawn mid-capture.</summary>
    private static CaptureResult? _lastDirectionResult;
    private static (PixelBuffer? Under, PixelRect Probe)? _drawCheck;

    public static async Task<(bool Passed, string Details)> OverlayDirectionsAsync(string folder)
    {
        var check = new Checklist();
        var notes = new List<string>();

        await DirectionCaseAsync(folder, horizontal: false, check, notes, "unlock button", async (overlay, area) =>
        {
            await InputDriver.ClickAsync(Center(overlay.ScanButton));
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Vertical, TimeSpan.FromSeconds(3)), "the lock button unlocks scrolling (up and down)");
            check.Expect(overlay.IsScanLit, "the lock shows unlocked");
            var first = await WaitForPreviewAsync(overlay, vertical: true);
            check.Expect(first.Shown, $"the live preview shows the area as soon as the capture starts ({first.Details})");
            await Task.Delay(1500);
            check.Expect(LiveLength(overlay, vertical: true) == area.Height, $"nothing scrolls by itself ({LiveLength(overlay, vertical: true)} px tall from {area.Height})");

            await WheelOverAreaAsync(area, notches: 3);
            check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), "the capture follows the user's own wheel over the page");
            var grown = await WaitForPreviewAsync(overlay, vertical: true, longerThan: first.Length);
            check.Expect(grown.Shown && grown.Length > first.Length, $"the live preview grows with the capture ({first.Length} → {grown.Length} px)");

            await InputDriver.KeysAsync(InputDriver.Left);
            check.Expect(overlay.LiveStatus.Text.Contains("up and down", StringComparison.Ordinal), $"once something is captured, ← keeps the capture vertical and says why ('{overlay.LiveStatus.Text}')");

            await InputDriver.ClickAsync(Center(overlay.ScanButton));
            check.Expect(await WaitUntil(() => overlay.IsCapturePausedForDrawing, TimeSpan.FromSeconds(3)), "clicking the lock again stops scrolling");
            check.Expect(!overlay.IsScanLit && overlay.ToolPanel.IsVisible, "locked: the tools are out for editing");
            int stopped = LiveLength(overlay, vertical: true);
            await InputDriver.HoldKeyAsync(InputDriver.Down, TimeSpan.FromSeconds(1.2));
            check.Expect(overlay.IsCapturingLive && overlay.IsScanLit, "↓ goes on capturing; holding it doesn't toggle it back off");
            await Task.Delay(800);
            check.Expect(LiveLength(overlay, vertical: true) == stopped, $"holding ↓ doesn't scroll by itself ({stopped} → {LiveLength(overlay, vertical: true)} px)");

            await WheelOverAreaAsync(area, notches: 2);
            check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > stopped, TimeSpan.FromSeconds(10)), "after going on, the capture follows the wheel again");
        });

        await DirectionCaseAsync(folder, horizontal: false, check, notes, "wheel alone", async (overlay, area) =>
        {
            await WheelOverAreaAsync(area, notches: 1);
            await Task.Delay(800);
            check.Expect(!overlay.IsCapturingLive, "turning the wheel over the area doesn't start a capture by itself");
            await InputDriver.KeysAsync(InputDriver.Down);
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.IsScanLit, TimeSpan.FromSeconds(3)), "↓ starts it, as its button does, and lights the button");
            await WheelOverAreaAsync(area, notches: 4);
            check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), "the wheel over the page is captured");
            await Task.Delay(1000);
            var preview = LivePreview(overlay, vertical: true);
            check.Expect(preview.Shown, $"the live preview shows the wheel capture ({preview.Details})");
        });

        await DirectionCaseAsync(folder, horizontal: true, check, notes, "right button", async (overlay, area) =>
        {
            await InputDriver.ClickAsync(Center(overlay.ScanButton));
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive, TimeSpan.FromSeconds(3)), "the lock button unlocks scrolling");
            var outside = OutsidePoint(overlay, area);
            for (int i = 0; i < 4; i++)
            {
                await InputDriver.WheelAsync(outside, -InputDriver.Notch, shift: true); // one step per turn, away from the page
                await Task.Delay(250);
            }

            check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: false) > area.Width, TimeSpan.FromSeconds(10)), "a Shift + wheel turn beside the page scrolls it one step right");
            check.Expect(overlay.CaptureAxis == StitchAxis.Horizontal && overlay.IsScanLit, "Shift + wheel switched the unlocked capture to sideways");
            var preview = await WaitForPreviewAsync(overlay, vertical: false);
            check.Expect(preview.Shown, $"the live preview shows the sideways capture ({preview.Details})");
        });

        // The page scrolls only up and down, and Shift + wheel scrolls it down (as Chromium does for posted wheel
        // messages): the first step right must find that out, and ↓ must still be possible since nothing was captured.
        await DirectionCaseAsync(folder, horizontal: false, check, notes, "right then down", (overlay, area) =>
            RightThenDownAsync(overlay, area, check, "right then down"));

        return check.Result(string.Join("; ", notes) + ".");
    }

    /// <summary>
    /// Drawing in the middle of a capture: stop with the lit direction, draw, go on, finish. The mark is shown over the
    /// live page while it scrolls, and ends up on the same content in the long screenshot.
    /// </summary>
    public static async Task<(bool Passed, string Details)> OverlayDrawMidCaptureAsync(string folder)
    {
        var check = new Checklist();
        var notes = new List<string>();
        await DirectionCaseAsync(folder, horizontal: false, check, notes, "draw mid-capture", async (overlay, area) =>
        {
            await InputDriver.ClickAsync(Center(overlay.ScanButton));
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive, TimeSpan.FromSeconds(3)), "the ↓ button starts the capture");
            await WheelOverAreaAsync(area, notches: 4);
            check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), "the page is scrolled and captured");
            check.Expect(!overlay.ToolPanel.IsVisible, "while unlocked, the tools stay away");

            await InputDriver.ClickAsync(Center(overlay.ScanButton));
            check.Expect(await WaitUntil(() => overlay.IsCapturePausedForDrawing, TimeSpan.FromSeconds(3)), "the lit ↓ stops the capture for drawing");
            await InputDriver.KeysAsync((byte)'P');
            var from = new Point(area.X + (area.Width * 0.12), area.Y + (area.Height * 0.55));
            await InputDriver.DragAsync(from, new Point(from.X + (area.Width * 0.2), from.Y + 40));
            check.Expect(overlay.MarkCount == 1, $"the pen draws on the stopped view ({overlay.MarkCount} mark(s))");

            // What is under the mark right now, to find it again in the long screenshot.
            var frozen = overlay.Document;
            var mark = frozen.Annotations.LastOrDefault();
            var probe = mark is null ? default : ProbeAround(AnnotationTransfer.AnchorOf(mark), frozen.Image);
            var under = probe.IsEmpty ? null : frozen.Image.Crop(probe);

            await InputDriver.KeysAsync(InputDriver.Down);
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.IsScanLit, TimeSpan.FromSeconds(3)), "↓ goes on capturing");
            check.Expect(await WaitUntil(() => overlay.LiveMarksShown, TimeSpan.FromSeconds(4)), "the drawing stays on screen over the live page");
            int before = LiveLength(overlay, vertical: true);
            await WheelOverAreaAsync(area, notches: 3);
            check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > before, TimeSpan.FromSeconds(10)), "the capture goes on growing");
            check.Expect(await WaitUntil(() => overlay.LiveMarksShown, TimeSpan.FromSeconds(4)), "after scrolling, the drawing shows again, moved with the page");
            check.Expect(!overlay.ToolPanel.IsVisible, "nothing can be edited while unlocked");

            _drawCheck = (under, probe);
        });

        if (_lastDirectionResult is { } result && _drawCheck is { Under: { } under } draw)
        {
            var moved = result.Document.Annotations.LastOrDefault();
            check.Expect(moved is not null, "the drawing reaches the editor with the long screenshot");
            if (moved is not null)
            {
                var spot = ProbeAround(AnnotationTransfer.AnchorOf(moved), result.Image);
                bool same = spot.Width == draw.Probe.Width && spot.Height == draw.Probe.Height && result.Image.Crop(spot).ContentEquals(under);
                check.Expect(same, $"the drawing lands on the same content in the long screenshot (probe {draw.Probe} → {spot})");
                notes.Add($"mark moved from {draw.Probe} to {spot}");
            }
        }
        else
        {
            check.Expect(false, "the capture produced a screenshot with the drawing");
        }

        _drawCheck = null;
        return check.Result(string.Join("; ", notes) + ".");
    }

    /// <summary>
    /// The Start and Stop stamps: capture too much, scroll back, stamp the start on a line of the page, scroll on, stamp
    /// the stop. The result begins with exactly the line that was clicked and ends with exactly the other.
    /// </summary>
    public static async Task<(bool Passed, string Details)> OverlayStartStopAsync(string folder)
    {
        var check = new Checklist();
        var notes = new List<string>();
        PixelBuffer? startView = null;
        PixelBuffer? stopView = null;
        int whole = 0;
        int startLine = 0;
        int stopLine = 0;
        await DirectionCaseAsync(folder, horizontal: false, check, notes, "start and stop", async (overlay, area) =>
        {
            startLine = (int)(area.Height * 0.4);
            stopLine = (int)(area.Height * 0.7);
            check.Expect(!overlay.MarkStartButton.IsVisible && !overlay.MarkStopButton.IsVisible, "no stamps while scrolling is locked");
            ExpectNoTextUnder(overlay, area, check, "area selected");
            await InputDriver.ClickAsync(Center(overlay.ScanButton));
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive, TimeSpan.FromSeconds(3)), "the lock unlocks scrolling");
            check.Expect(await WaitUntil(() => overlay.MarkStartButton.IsVisible && !overlay.LiveStatus.IsVisible, TimeSpan.FromSeconds(3)), "the stamps show in the capture bar, instead of the text");
            ExpectNoTextUnder(overlay, area, check, "unlocked");
            await ScrollPageAsync(overlay, area, 8);
            ExpectNoTextUnder(overlay, area, check, "after scrolling");
            whole = LiveLength(overlay, vertical: true);
            check.Expect(whole > area.Height * 1.5, $"too much is captured ({whole} px)");

            await ScrollPageAsync(overlay, area, -5);
            startView = ScreenCapture.Capture(area);
            await InputDriver.ClickAsync(Center(overlay.MarkStartButton));
            check.Expect(overlay.ArmedStamp == StampKind.Start && overlay.Marks.IsEmpty, "Start is picked and waits for a click on the page");
            await InputDriver.ClickAsync(new Point(area.X + (area.Width / 2), area.Y + startLine));
            check.Expect(await WaitUntil(() => overlay.Marks.Start is not null, TimeSpan.FromSeconds(3)), $"a click on the page stamps the start there ({overlay.Marks})");
            check.Expect(overlay.ArmedStamp is null && LiveLength(overlay, vertical: true) < whole, "the size shows what is left");
            await Task.Delay(300);
            check.Expect(ScreenCapture.Capture(area).ContentEquals(startView), "the stamp isn't in the captured picture");

            // Picked before scrolling on: the wheel still scrolls the page.
            int? start = overlay.Marks.Start;
            await InputDriver.ClickAsync(Center(overlay.MarkStopButton));
            await ScrollPageAsync(overlay, area, 5);
            stopView = ScreenCapture.Capture(area);
            check.Expect(!stopView.ContentEquals(startView), "with a stamp in hand the wheel still scrolls the page");
            await InputDriver.ClickAsync(new Point(area.X + (area.Width / 2), area.Y + stopLine));
            check.Expect(await WaitUntil(() => overlay.IsCapturePausedForDrawing, TimeSpan.FromSeconds(3)), "Stop is stamped and scrolling locks");
            check.Expect(overlay.Marks.Start == start && overlay.Marks.Stop > start, $"both are stamped ({overlay.Marks})");
            ExpectNoTextUnder(overlay, area, check, "locked");
            check.Expect(!overlay.Hud.IsVisible && !overlay.LiveSize.IsVisible && !overlay.SizeLabel.IsVisible, "locked: no capture bar and no text by the area");
            SavePicture(overlay.PreviewImage.Source as BitmapSource, Path.Combine(folder, "ui-stamps-preview.png"));
        }, fromTop: false);

        if (_lastDirectionResult is { } result && startView is not null && stopView is not null)
        {
            var image = result.Image;
            check.Expect(image.Height < whole, $"the result is shorter than everything captured ({image.Height} of {whole} px)");
            const int edge = 24; // the test window's rounded corners show through at the far edges

            bool Same(PixelBuffer view, int at)
            {
                var strip = new PixelRect(edge, 0, Math.Min(image.Width, view.Width) - (2 * edge), view.Height);
                return at >= 0 && image.Height >= at + view.Height
                    && Enumerable.Range(0, 1 + view.Width - image.Width).Any(trimmed => // columns trimmed off the left edge
                        image.Crop(strip with { Y = at }).ContentEquals(view.Crop(strip with { X = edge + trimmed })));
            }

            var below = startView.CropRows(startLine, startView.Height - startLine);
            var above = stopView.CropRows(stopView.Height / 4, stopLine - (stopView.Height / 4)); // without the sticky header
            check.Expect(Same(below, 0), "it begins with exactly the line stamped as the start");
            check.Expect(Same(above, image.Height - above.Height), "it ends with exactly the line stamped as the stop");
        }

        return check.Result(string.Join("; ", notes) + ".");
    }

    /// <summary>No words on the area or anywhere below it (the bars there have icons only).</summary>
    private static void ExpectNoTextUnder(CaptureOverlayWindow overlay, PixelRect area, Checklist check, string when)
    {
        var texts = Descendants<TextBlock>(overlay)
            .Where(text => text.IsVisible && text.ActualWidth > 0 && !string.IsNullOrWhiteSpace(text.Text))
            .Where(text =>
            {
                var at = text.PointToScreen(new Point(0, 0));
                return at.Y >= area.Y && at.X < area.Right && at.X + text.ActualWidth > area.X;
            })
            .Select(text => text.Text)
            .ToList();
        check.Expect(texts.Count == 0, $"{when}: no text on or under the area ({string.Join(" | ", texts)})");
    }

    /// <summary>Sideways: a Start placed before scrolling stays on its spot when the page then goes sideways.</summary>
    public static async Task<(bool Passed, string Details)> OverlayStartStopSidewaysAsync(string folder)
    {
        var check = new Checklist();
        var notes = new List<string>();
        PixelBuffer? startView = null;
        int startLine = 0;
        int length = 0;
        await DirectionCaseAsync(folder, horizontal: true, check, notes, "start and stop sideways", async (overlay, area) =>
        {
            startLine = (int)(area.Width * 0.4);
            await InputDriver.ClickAsync(Center(overlay.ScanButton));
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.MarkStartButton.IsVisible, TimeSpan.FromSeconds(3)), "the lock unlocks scrolling");
            await Task.Delay(700);
            startView = ScreenCapture.Capture(area);
            await InputDriver.ClickAsync(Center(overlay.MarkStartButton));
            await InputDriver.ClickAsync(new Point(area.X + startLine, area.Y + (area.Height / 2)));
            check.Expect(await WaitUntil(() => overlay.Marks.Start is not null, TimeSpan.FromSeconds(3)), "Start is stamped before anything scrolled");

            var middle = new Point(area.X + (area.Width / 2), area.Y + (area.Height / 2));
            for (int i = 0; i < 6; i++)
            {
                await InputDriver.WheelAsync(middle, -InputDriver.Notch, shift: true); // over the page itself
                await Task.Delay(500);
            }

            await Task.Delay(700);
            check.Expect(overlay.CaptureAxis == StitchAxis.Horizontal, "the capture follows the page sideways");
            check.Expect(Math.Abs((overlay.Marks.Start ?? -99) - startLine) <= 1, $"Start stays on the spot that was clicked ({overlay.Marks.Start}, clicked {startLine})");
            await InputDriver.ClickAsync(Center(overlay.MarkStopButton));
            await InputDriver.ClickAsync(new Point(area.X + (area.Width * 0.7), area.Y + (area.Height / 2)));
            check.Expect(await WaitUntil(() => overlay.IsCapturePausedForDrawing, TimeSpan.FromSeconds(3)), "Stop is stamped and scrolling locks");
            length = (overlay.Marks.Stop - overlay.Marks.Start) ?? 0;
            SavePicture(overlay.PreviewImage.Source as BitmapSource, Path.Combine(folder, "ui-stamps-preview-sideways.png"));
        }, fromTop: false);

        if (_lastDirectionResult is { } result && startView is not null)
        {
            var image = result.Image;
            check.Expect(length > 0 && image.Width == length, $"exactly the part between the stamps is kept ({image.Width} of {length} px)");
            var strip = new PixelRect(startLine, startView.Height / 4, Math.Min(200, image.Width), startView.Height / 4);
            check.Expect(
                Enumerable.Range(0, 1 + startView.Height - image.Height).Any(trimmed => strip.Y - trimmed >= 0
                    && image.Crop(new PixelRect(0, strip.Y - trimmed, strip.Width, strip.Height)).ContentEquals(startView.Crop(strip))),
                "it begins with exactly the column stamped as the start");
        }

        return check.Result(string.Join("; ", notes) + ".");
    }

    private static void SavePicture(BitmapSource? picture, string path)
    {
        if (picture is not null)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));
            using var file = File.Create(path);
            encoder.Save(file);
        }
    }

    /// <summary>Turns the wheel over the page (up when negative) and waits for the capture to settle.</summary>
    private static async Task ScrollPageAsync(CaptureOverlayWindow overlay, PixelRect area, int notches)
    {
        var middle = new Point(area.X + (area.Width / 2), area.Y + (area.Height / 2));
        for (int i = 0; i < Math.Abs(notches); i++)
        {
            await InputDriver.WheelAsync(middle, notches > 0 ? -InputDriver.Notch : InputDriver.Notch);
            await Task.Delay(500);
        }

        await Task.Delay(700);
    }

    /// <summary>A 48 × 16 patch at a mark's anchor (clipped to the image), to compare content under it.</summary>
    private static PixelRect ProbeAround(PointD anchor, PixelBuffer image) =>
        new PixelRect((int)Math.Floor(anchor.X) - 24, (int)Math.Floor(anchor.Y) - 8, 48, 16).Intersect(new PixelRect(0, 0, image.Width, image.Height));

    /// <summary>The same choices on a real web page in Edge, a Chromium browser like Chrome and Brave.</summary>
    public static Task<(bool Passed, string Details)> OverlayEdgeDirectionsAsync(string folder) =>
        BrowserFixture.RunThroughOverlayAsync(folder, "edge-profile-directions", async (area, window) =>
        {
            var check = new Checklist();
            var notes = new List<string>();
            await EdgeCaseAsync(folder, window, area, check, notes, "web page down button", async overlay =>
            {
                await InputDriver.ClickAsync(Center(overlay.ScanButton));
                check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Vertical, TimeSpan.FromSeconds(3)), "web page: the ↓ button starts a downward capture");
                var first = await WaitForPreviewAsync(overlay, vertical: true);
                check.Expect(first.Shown, $"web page: the live preview shows the page right away ({first.Details})");
                await Task.Delay(1200);
                check.Expect(LiveLength(overlay, vertical: true) == area.Height, "web page: nothing scrolls by itself");
                for (int i = 0; i < 4; i++)
                {
                    await WheelOverAreaAsync(area, notches: 1); // a person turning the wheel over the page
                    await Task.Delay(150);
                }

                check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), "web page: the wheel over the page is captured");
                var grown = await WaitForPreviewAsync(overlay, vertical: true, longerThan: first.Length);
                check.Expect(grown.Shown && grown.Length > first.Length, $"web page: the live preview grows ({first.Length} → {grown.Length} px)");
            });

            await EdgeCaseAsync(folder, window, area, check, notes, "web page wheel alone", async overlay =>
            {
                await WheelOverAreaAsync(area, notches: 1);
                await Task.Delay(800);
                check.Expect(!overlay.IsCapturingLive, "web page: the wheel alone doesn't start a capture");
                await InputDriver.KeysAsync(InputDriver.Down);
                check.Expect(await WaitUntil(() => overlay.IsCapturingLive, TimeSpan.FromSeconds(3)), "web page: ↓ starts it");
                for (int i = 0; i < 4; i++)
                {
                    await WheelOverAreaAsync(area, notches: 1);
                    await Task.Delay(150);
                }

                await Task.Delay(1500);
            });

            await EdgeCaseAsync(folder, window, area, check, notes, "web page right then down", overlay =>
                RightThenDownAsync(overlay, area, check, "web page"));
            return check.Result(string.Join("; ", notes) + ".");
        });

    /// <summary>→ on a page that only scrolls up and down: the first step right finds that out, and ↓ then switches the axis.</summary>
    private static async Task RightThenDownAsync(CaptureOverlayWindow overlay, PixelRect area, Checklist check, string name)
    {
        await InputDriver.KeysAsync(InputDriver.Right);
        check.Expect(await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Horizontal, TimeSpan.FromSeconds(3)), $"{name}: → starts a sideways capture");
        await InputDriver.WheelAsync(OutsidePoint(overlay, area), -InputDriver.Notch, shift: true);
        check.Expect(
            await WaitUntil(() => overlay.LiveStatus.Text.Contains("doesn't scroll sideways", StringComparison.Ordinal), TimeSpan.FromSeconds(15)),
            $"{name}: the first step right finds out the page doesn't scroll sideways ('{overlay.LiveStatus.Text}')");
        await InputDriver.KeysAsync(InputDriver.Down);
        check.Expect(
            await WaitUntil(() => overlay.IsCapturingLive && overlay.CaptureAxis == StitchAxis.Vertical && overlay.IsScanLit, TimeSpan.FromSeconds(3)),
            $"{name}: ↓ then switches to up and down, since nothing was captured yet");
        await WheelOverAreaAsync(area, notches: 4);
        check.Expect(await WaitUntil(() => LiveLength(overlay, vertical: true) > area.Height, TimeSpan.FromSeconds(10)), $"{name}: and the page scrolled with the wheel is captured");
        var preview = await WaitForPreviewAsync(overlay, vertical: true);
        check.Expect(preview.Shown, $"{name}: the live preview follows the new direction ({preview.Details})");
    }

    /// <summary>Enter stops scrolling and saves the long screenshot in one press.</summary>
    private static async Task FinishCaptureAsync(CaptureOverlayWindow overlay) => await InputDriver.KeysAsync(InputDriver.Enter);

    /// <summary>Turns the wheel down over the middle of the page, as a person would (it goes straight to the app).</summary>
    private static async Task WheelOverAreaAsync(PixelRect area, int notches)
    {
        var middle = new Point(area.X + (area.Width / 2), area.Y + (area.Height / 2));
        for (int i = 0; i < notches; i++)
        {
            await InputDriver.WheelAsync(middle, -InputDriver.Notch);
        }
    }

    /// <summary>A point on the overlay away from the area and its bars (for wheel turns that scroll one step).</summary>
    private static Point OutsidePoint(CaptureOverlayWindow overlay, PixelRect area)
    {
        var screen = overlay.Monitor.Bounds;
        var candidates = new[]
        {
            new Point(screen.X + 24, screen.Y + 24),
            new Point(screen.X + 24, screen.Bottom - 24),
            new Point(screen.Right - 24, screen.Y + 24),
        };
        return candidates.FirstOrDefault(p => !area.Contains((int)p.X, (int)p.Y), candidates[^1]);
    }

    private static async Task DirectionCaseAsync(
        string folder,
        bool horizontal,
        Checklist check,
        List<string> notes,
        string name,
        Func<CaptureOverlayWindow, PixelRect, Task> drive,
        Func<PixelRect, Task<Window>>? coverWith = null,
        bool fromTop = true)
    {
        _lastDirectionResult = null;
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
                check.Expect(!cover.IsVisible, $"{name}: the app's window steps aside during the capture, so the page behind it can be selected");
            }

            await InputDriver.DragAsync(new Point(area.X, area.Y), new Point(area.Right, area.Bottom));
            var overlay = Overlays().First(o => o.Monitor.Bounds.Contains(area.X + 5, area.Y + 5));
            await drive(overlay, area);
            await FinishCaptureAsync(overlay);
            await WaitUntil(() => result is not null, TimeSpan.FromSeconds(10));
            if (result is null)
            {
                check.Expect(false, $"{name}: Done produced no screenshot");
                return;
            }

            _lastDirectionResult = result;
            if (cover is not null)
            {
                check.Expect(await WaitUntil(() => cover.IsVisible, TimeSpan.FromSeconds(2)), $"{name}: the app's window comes back after the capture");
            }

            Save(result.Image, folder, $"ui-direction-{name.Replace(' ', '-')}.png");
            double scale = Monitors.FromPoint(Monitors.GetAll(), area.X, area.Y).Scale;
            var (rowsOk, rows, details) = ScrollFixtureWindow.VerifyPartial(result.Image, scale, horizontal, fromTop);
            bool grew = horizontal ? result.Image.Width > area.Width : result.Image.Height > area.Height;
            check.Expect(rowsOk && grew, $"{name}: {details} ({result.Image.Width}×{result.Image.Height} from {area.Width}×{area.Height})");
            notes.Add($"{name}: {rows} {(horizontal ? "columns" : "rows")}, {result.Image.Width}×{result.Image.Height} px");
        }
        finally
        {
            coordinator.Cancel();
            cover?.Close();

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
            await FinishCaptureAsync(overlay);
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
