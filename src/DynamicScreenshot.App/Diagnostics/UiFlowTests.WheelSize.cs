using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// The magnifier while adjusting the area's corners and edges (not while drawing a new area), and the mouse wheel
/// sizing the tools, the text being typed and a picked mark, driven with real input on a test backdrop of our own.
/// </summary>
internal static partial class UiFlowTests
{
    public static async Task<(bool Passed, string Details)> OverlayMagnifierAndWheelAsync(string folder)
    {
        var check = new Checklist();
        var primary = Monitors.GetAll().FirstOrDefault(m => m.IsPrimary);
        if (primary is null)
        {
            return (false, "No primary display was found.");
        }

        var screen = primary.Bounds;
        double scale = primary.Scale;
        // Big enough that the magnifier, floating outside the area, still lands on the backdrop: the screenshots only
        // ever show the backdrop, never whatever else is on the screen.
        var stage = new PixelRect(screen.X + 160, screen.Y, 980, 920);
        var backdrop = ShowBackdrop(stage, scale);
        var coordinator = new CaptureCoordinator();
        Point At(double x, double y) => new(screen.X + x, screen.Y + y);
        try
        {
            await Task.Delay(300);
            coordinator.Start(new AppSettings());
            await Task.Delay(700);
            var overlay = Overlays().FirstOrDefault(o => o.Monitor.IsPrimary);
            check.Expect(overlay is not null, "the overlay opens on the primary display");
            if (overlay is null)
            {
                return check.Result(string.Empty);
            }

            // A new area: no magnifier.
            await InputDriver.PressAsync(At(300, 200));
            await InputDriver.GlideAsync(At(300, 200), At(700, 500));
            check.Expect(overlay.SelectedArea.Width > 300 && !overlay.IsLoupeShown, "no magnifier while a new area is drawn");
            await InputDriver.ReleaseAsync();
            check.Expect(overlay.SelectedArea == new PixelRect(300, 200, 400, 300), $"the area is drawn (got {overlay.SelectedArea})");

            // A corner: the magnifier shows it in its middle, beside it, and goes away on letting go.
            await InputDriver.PressAsync(At(700, 500));
            check.Expect(overlay.IsLoupeShown, "grabbing the corner shows the magnifier at once");
            await InputDriver.GlideAsync(At(700, 500), At(740, 540));
            ExpectLoupeOn(overlay, check, new Point(740 / scale, 540 / scale), "the corner being dragged");
            Save(ScreenCapture.Capture(stage), folder, "ui-magnifier-corner.png");
            await InputDriver.ReleaseAsync();
            check.Expect(!overlay.IsLoupeShown && overlay.SelectedArea == new PixelRect(300, 200, 440, 340), $"letting go hides it and keeps the new size (got {overlay.SelectedArea})");

            // An edge: the spot on the edge level with the mouse.
            await InputDriver.PressAsync(At(520, 200));
            await InputDriver.GlideAsync(At(520, 200), At(560, 170));
            ExpectLoupeOn(overlay, check, new Point(560 / scale, 170 / scale), "the top edge being dragged");
            Save(ScreenCapture.Capture(stage), folder, "ui-magnifier-edge.png");
            await InputDriver.ReleaseAsync();
            check.Expect(!overlay.IsLoupeShown && overlay.SelectedArea == new PixelRect(300, 170, 440, 370), $"the edge moved (got {overlay.SelectedArea})");

            // Thicker lines to start with; the wheel sizes the pen, with a sample at the mouse that fades.
            await InputDriver.KeysAsync((byte)'P');
            var options = overlay.Options;
            check.Expect(
                options.PenThickness == 6 && options.ArrowThickness == 6 && options.ShapeThickness == 5,
                $"lines start thicker (pen {options.PenThickness}, arrow {options.ArrowThickness}, shapes {options.ShapeThickness})");
            await InputDriver.WheelAsync(At(500, 330), InputDriver.Notch);
            await InputDriver.WheelAsync(At(500, 330), InputDriver.Notch);
            check.Expect(overlay.Options.PenThickness == 8, $"two wheel turns up make the pen 8 px (got {overlay.Options.PenThickness})");
            check.Expect(
                overlay.IsSizeSampleShown && overlay.SizeTagText.Text == "Pen · 8 px",
                $"a sample of the pen and its size show at the mouse (shows '{overlay.SizeTagText.Text}')");
            Save(ScreenCapture.Capture(stage), folder, "ui-wheel-size-pen.png");
            check.Expect(await WaitUntil(() => !overlay.IsSizePreviewShown, TimeSpan.FromSeconds(2.5)), "the sample fades after a moment");

            await InputDriver.DragAsync(At(400, 300), At(520, 360));
            check.Expect(LastMark<StrokeAnnotation>(overlay)?.Thickness == 8, "the pen draws at the new size");

            // While drawing, a turn sizes the line being drawn.
            await InputDriver.PressAsync(At(420, 420));
            await InputDriver.GlideAsync(At(420, 420), At(470, 440), steps: 6);
            await InputDriver.WheelAsync(At(470, 440), InputDriver.Notch);
            check.Expect(overlay.Options.PenThickness == 9 && overlay.IsSizePreviewShown && !overlay.IsSizeSampleShown, "a turn while drawing sizes the line being drawn (its size shows, no sample)");
            await InputDriver.GlideAsync(At(470, 440), At(520, 450), steps: 6);
            await InputDriver.ReleaseAsync();
            check.Expect(LastMark<StrokeAnnotation>(overlay)?.Thickness == 9, "that line is drawn at the size picked mid-way");

            // Every tool with a size shows its own sample.
            foreach (var (key, name) in new (char Key, string Name)[]
            {
                ('L', "Line"), ('A', "Arrow"), ('R', "Rectangle"), ('O', "Ellipse"), ('H', "Marker"), ('N', "Steps"), ('S', "Stickers"), ('B', "Blur"),
            })
            {
                await InputDriver.KeysAsync((byte)key);
                await InputDriver.WheelAsync(At(600, 260), InputDriver.Notch);
                check.Expect(
                    overlay.IsSizeSampleShown && overlay.SizeTagText.Text.StartsWith(name, StringComparison.Ordinal),
                    $"{name}: a sample shows at the mouse (shows '{overlay.SizeTagText.Text}')");
                Save(ScreenCapture.Capture(stage), folder, $"ui-wheel-size-{name.ToLowerInvariant()}.png");
            }

            // Text: the wheel sizes the text tool (an "Aa" sample), then the text being typed.
            await InputDriver.KeysAsync((byte)'T');
            double before = overlay.Options.FontSize;
            await InputDriver.WheelAsync(At(600, 260), InputDriver.Notch);
            check.Expect(
                overlay.Options.FontSize == before + 2 && overlay.IsSizeSampleShown,
                $"Text: a turn makes the text 2 px bigger and shows an Aa sample (size {overlay.Options.FontSize}, was {before})");
            Save(ScreenCapture.Capture(stage), folder, "ui-wheel-size-text.png");
            await InputDriver.ClickAsync(At(330, 230));
            await InputDriver.TypeAsync("hi");
            await InputDriver.WheelAsync(At(345, 245), InputDriver.Notch);
            await InputDriver.WheelAsync(At(345, 245), InputDriver.Notch);
            await InputDriver.KeysAsync(InputDriver.Enter);
            var text = LastMark<TextAnnotation>(overlay);
            check.Expect(
                text is { Text: "hi" } && text.FontSize == before + 6,
                $"turns while typing size the text being typed (size {text?.FontSize}, expected {before + 6})");

            // Select: the wheel sizes the picked mark; the whole run of turns is one undo step.
            await InputDriver.KeysAsync((byte)'V');
            await InputDriver.ClickAsync(At(338, 242));
            check.Expect(text is not null && overlay.SelectedId == text.Id, "Select picks the text");
            int marks = overlay.MarkCount;
            for (int i = 0; i < 3; i++)
            {
                await InputDriver.WheelAsync(At(338, 242), -InputDriver.Notch);
            }

            var smaller = LastMark<TextAnnotation>(overlay);
            check.Expect(
                smaller?.FontSize == before && overlay.MarkCount == marks && overlay.SizeTagText.Text == $"Text · {before:0} px",
                $"three turns down make the picked text 6 px smaller (size {smaller?.FontSize}, expected {before})");
            await InputDriver.KeysAsync(InputDriver.Control, (byte)'Z');
            check.Expect(LastMark<TextAnnotation>(overlay)?.FontSize == before + 6, "one Ctrl + Z undoes all three turns");

            await InputDriver.KeysAsync(InputDriver.Escape);
            await InputDriver.KeysAsync(InputDriver.Escape);
            check.Expect(await WaitUntil(() => !coordinator.IsActive, TimeSpan.FromSeconds(2)), "Esc puts Select down, then closes the overlay");
            return check.Result("the magnifier shows only while adjusting, centered on the grabbed corner or edge; the wheel sizes tools (with a sample at the mouse), typed text and picked marks.");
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

    private static void ExpectLoupeOn(CaptureOverlayWindow overlay, Checklist check, Point spot, string what)
    {
        var loupe = new Rect(Canvas.GetLeft(overlay.Loupe), Canvas.GetTop(overlay.Loupe), overlay.Loupe.Width, overlay.Loupe.Height);
        var area = AreaInWindowUnits(overlay);
        check.Expect(overlay.IsLoupeShown, $"the magnifier shows while dragging {what}");
        check.Expect(
            (overlay.LoupeSpot - spot).Length < 1.5,
            $"its middle is {what} ({overlay.LoupeSpot.X:0.#},{overlay.LoupeSpot.Y:0.#}; expected {spot.X:0.#},{spot.Y:0.#})");
        check.Expect(loupe.Width == 110 && !loupe.Contains(spot), $"it is small (radius {loupe.Width / 2}) and stays clear of {what}");
        check.Expect(!loupe.IntersectsWith(area), $"it sits outside the area (magnifier {loupe}, area {area})");
    }

    /// <summary>The selected area in the overlay's window units.</summary>
    private static Rect AreaInWindowUnits(CaptureOverlayWindow overlay)
    {
        double scale = VisualTreeHelper.GetDpi(overlay).DpiScaleX;
        var area = overlay.SelectedArea;
        return new Rect(area.X / scale, area.Y / scale, area.Width / scale, area.Height / scale);
    }

    private static T? LastMark<T>(CaptureOverlayWindow overlay)
        where T : Annotation => overlay.Document.Annotations.OfType<T>().LastOrDefault();
}
