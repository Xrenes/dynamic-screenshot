using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.App.Settings;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// UI tests that drive the real windows with real mouse and keyboard input, the way a person would:
/// global hotkey, capture overlay (select + scroll capture of another app), every editor tool and option,
/// and the settings window. Screenshots of each screen are saved next to the report.
/// </summary>
internal static partial class UiFlowTests
{
    public static async Task<(bool Passed, string Details)> HotkeyAsync()
    {
        using var hotkeys = new HotkeyManager();
        if (!hotkeys.TryRegister(HotkeyGesture.Default, out var error))
        {
            return (false, $"Alt + S could not be registered: {error}");
        }

        int presses = 0;
        hotkeys.Pressed += (_, _) => presses++;
        await InputDriver.KeysAsync(InputDriver.Alt, (byte)'S');
        return await WaitUntil(() => presses > 0, TimeSpan.FromSeconds(2))
            ? (true, "Alt + S registered system-wide and the key press reached the app.")
            : (false, "Alt + S registered but the key press never arrived.");
    }

    public static async Task<(bool Passed, string Details)> OverlaySelectionAsync(string folder)
    {
        var check = new Checklist();
        var primary = Monitors.GetAll().FirstOrDefault(m => m.IsPrimary);
        if (primary is null)
        {
            return (false, "No primary display was found.");
        }

        // The selection, its controls and the saved picture all sit on a test backdrop of our own, so this
        // test never selects or saves what is on the user's screen.
        var screen = primary.Bounds;
        var stage = new PixelRect(screen.X + 220, screen.Y + 130, 560, 480);
        var backdrop = ShowBackdrop(stage, primary.Scale);
        var coordinator = new CaptureCoordinator();
        try
        {
            await Task.Delay(300);
            CaptureResult? result = null;
            coordinator.Completed += (_, r) => result = r;
            coordinator.Start(new AppSettings());
            await Task.Delay(700);

            var overlay = Overlays().FirstOrDefault(o => o.Monitor.IsPrimary);
            check.Expect(overlay is not null, "overlay opens on the primary display");
            if (overlay is null)
            {
                return check.Result(string.Empty);
            }

            await InputDriver.DragAsync(new Point(screen.X + 300, screen.Y + 200), new Point(screen.X + 700, screen.Y + 500));
            Save(ScreenCapture.Capture(stage), folder, "ui-overlay-selected.png");
            check.Expect(overlay.Hud.IsVisible, "capture controls appear after selecting");
            check.Expect(overlay.TabDown.IsVisible && overlay.TabRight.IsVisible, "extension handles appear around the selection");
            check.Expect(overlay.SizeText.Text == "400 × 300", $"size label shows 400 × 300 (shows '{overlay.SizeText.Text}')");

            await InputDriver.KeysAsync(InputDriver.Enter);
            await WaitUntil(() => result is not null, TimeSpan.FromSeconds(3));
            check.Expect(result is { CopyOnly: false, Image.Width: 400, Image.Height: 300 }, $"Enter captures exactly the selection (got {result?.Image.Width}×{result?.Image.Height})");
            check.Expect(!Overlays().Any(o => o.IsVisible), "overlay closes after capturing");
            return check.Result("blurred overlay, drag-select, size label, controls, extension handles and Enter-to-capture.");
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

    /// <summary>A plain window of our own (placed in physical pixels) for the overlay test to select on.</summary>
    private static Window ShowBackdrop(PixelRect area, double scale)
    {
        var lines = new StackPanel { Margin = new Thickness(16) };
        for (int line = 1; line <= 14; line++)
        {
            lines.Children.Add(new TextBlock
            {
                Text = $"Test backdrop · line {line:00} · alpha bravo charlie delta echo",
                FontSize = 16,
                Foreground = Brushes.Black,
                Margin = new Thickness(0, 0, 0, 12),
            });
        }

        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            Left = area.X / scale,
            Top = area.Y / scale,
            Width = area.Width / scale,
            Height = area.Height / scale,
            Background = new LinearGradientBrush(Color.FromRgb(0xE6, 0xEE, 0xFF), Color.FromRgb(0xFF, 0xF2, 0xDC), 90),
            Content = lines,
        };
        window.Show();
        NativeMethods.SetWindowPos(new WindowInteropHelper(window).Handle, NativeMethods.HWND_TOPMOST, area.X, area.Y, area.Width, area.Height, NativeMethods.SWP_NOACTIVATE);
        return window;
    }

    public static async Task<(bool Passed, string Details)> OverlayScrollCaptureAsync(string folder)
    {
        var check = new Checklist();
        string areaFile = Path.Combine(folder, "fixture-area.txt");
        File.Delete(areaFile);
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.ArgumentList.Add("--fixture");
        start.ArgumentList.Add(areaFile);
        using var fixture = Process.Start(start) ?? throw new InvalidOperationException("The test page could not be started.");
        var coordinator = new CaptureCoordinator();
        try
        {
            if (!await WaitUntil(() => File.Exists(areaFile), TimeSpan.FromSeconds(15)))
            {
                return (false, "The test page did not open.");
            }

            await Task.Delay(400);
            int[] parts = File.ReadAllText(areaFile).Split(',').Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            var area = new PixelRect(parts[0], parts[1], parts[2], parts[3]);

            CaptureResult? result = null;
            coordinator.Completed += (_, r) => result = r;
            coordinator.Start(new AppSettings());
            await Task.Delay(700);
            await InputDriver.DragAsync(new Point(area.X, area.Y), new Point(area.Right, area.Bottom));
            var overlay = Overlays().First(o => o.Monitor.Bounds.Contains(area.X + 5, area.Y + 5));
            check.Expect(overlay.SizeText.Text == $"{area.Width} × {area.Height}", "the other app's page area is selected");

            await InputDriver.KeysAsync(InputDriver.Space); // start scrolling capture (auto)
            bool ended = await WaitUntil(() => overlay.LiveStatus.Text.Contains("Reached the end", StringComparison.Ordinal), TimeSpan.FromSeconds(90));
            check.Expect(ended, $"auto-scroll reaches the end (status: '{overlay.LiveStatus.Text}')");
            check.Expect(overlay.PreviewCard.IsVisible && overlay.PreviewImage.Source is not null, "live preview shows the growing screenshot");

            await InputDriver.KeysAsync(InputDriver.Enter); // Done
            await WaitUntil(() => result is not null, TimeSpan.FromSeconds(10));
            if (result is null)
            {
                check.Expect(false, "Done produces a screenshot");
                return check.Result(string.Empty);
            }

            Save(result.Image, folder, "ui-scroll-capture.png");
            double scale = Monitors.FromPoint(Monitors.GetAll(), area.X, area.Y).Scale;
            var (rowsOk, rowDetails) = ScrollFixtureWindow.VerifyVertical(result.Image, scale);
            check.Expect(rowsOk, rowDetails);
            return check.Result($"selected another app with the mouse, Space started scrolling capture, Enter finished: {result.Image.Width}×{result.Image.Height} px. {rowDetails}");
        }
        finally
        {
            coordinator.Cancel();
            try
            {
                fixture.Kill();
            }
            catch (InvalidOperationException)
            {
                // already closed
            }
        }
    }

    /// <summary>A big screenshot shows the loading card while it opens and while it saves as a PDF with selectable text.</summary>
    public static async Task<(bool Passed, string Details)> LoadingAsync(string folder)
    {
        var check = new Checklist();
        var host = new TestEditorHost(folder);
        const int Lines = 90;
        var lines = Enumerable.Range(1, Lines).Select(n => ($"Report line {n:000}: totals and notes for the long capture", 16.0, 40.0 + ((n - 1) * 150))).ToList();
        var image = TextChecks.TextPage(1300, 40 + (Lines * 150), lines);
        var editor = new EditorWindow(image, host, new PixelRect(100, 100, 1300, 900)) { Topmost = true };
        editor.Show();
        check.Expect(
            await WaitUntil(() => editor.BusyOverlay.IsVisible && editor.BusyTitle.Text.StartsWith("Opening", StringComparison.Ordinal), TimeSpan.FromSeconds(5)),
            "opening a big screenshot shows the loading card");
        check.Expect(await WaitUntil(() => !editor.IsBusy && !editor.BusyOverlay.IsVisible, TimeSpan.FromSeconds(30)), "the card goes away once the screenshot is open");
        if (!await FocusAsync(editor))
        {
            check.Expect(false, "the editor could not get the keyboard focus, so no keys were sent");
            editor.DiscardAndClose();
            return check.Result(string.Empty);
        }

        await InputDriver.KeysAsync(InputDriver.Control, (byte)'S');
        await InputDriver.ClickAsync(Center(editor.ExportSheet.FormatPdf));
        check.Expect(editor.ExportSheet.SelectableText.IsChecked == true, "Selectable text is on for PDFs");
        int before = Directory.GetFiles(folder, "screenshot-*.pdf").Length;
        editor.ExportSheet.QuickSaveButton.BringIntoView();
        await Task.Delay(250);
        await InputDriver.ClickAsync(Center(editor.ExportSheet.QuickSaveButton));
        bool saving = await WaitUntil(() => editor.BusyOverlay.IsVisible && editor.BusyOverlay.Opacity > 0.5, TimeSpan.FromSeconds(5));
        if (saving)
        {
            await Task.Delay(300);
            SaveWindow(editor, folder, "ui-loading-card.png");
        }

        check.Expect(saving, $"saving shows the loading card ('{editor.BusyTitle.Text}' · '{editor.BusyDetail.Text}')");
        check.Expect(
            await WaitUntil(() => Directory.GetFiles(folder, "screenshot-*.pdf").Length > before && !editor.IsBusy, TimeSpan.FromSeconds(120)),
            "the PDF is saved and the card goes away");
        string? pdf = Directory.GetFiles(folder, "screenshot-*.pdf").OrderBy(File.GetLastWriteTimeUtc).LastOrDefault();
        string content = pdf is null ? string.Empty : File.ReadAllText(pdf, Encoding.Latin1);
        check.Expect(content.Contains("BT 3 Tr", StringComparison.Ordinal) && content.Contains("/ToUnicode", StringComparison.Ordinal), "the PDF has a selectable text layer");
        editor.Close();
        await Task.Delay(400);
        return check.Result($"loading card while opening a {image.Width:N0} × {image.Height:N0} px screenshot and while saving it as a PDF with selectable text.");
    }

    /// <summary>A web page in Edge, scroll-captured through the real overlay (the everyday use case).</summary>
    public static Task<(bool Passed, string Details)> OverlayEdgeCaptureAsync(string folder) =>
        BrowserFixture.RunThroughOverlayAsync(folder, "edge-profile-overlay", async (area, _) =>
        {
            var coordinator = new CaptureCoordinator();
            CaptureResult? result = null;
            coordinator.Completed += (_, r) => result = r;
            try
            {
                coordinator.Start(new AppSettings());
                await Task.Delay(700);
                await InputDriver.DragAsync(new Point(area.X, area.Y), new Point(area.Right, area.Bottom));
                var overlay = Overlays().First(o => o.Monitor.Bounds.Contains(area.X + 5, area.Y + 5));
                await InputDriver.KeysAsync(InputDriver.Space);
                bool ended = await WaitUntil(() => overlay.LiveStatus.Text.Contains("Reached the end", StringComparison.Ordinal), TimeSpan.FromSeconds(90));
                string status = overlay.LiveStatus.Text;
                await InputDriver.KeysAsync(InputDriver.Enter);
                await WaitUntil(() => result is not null, TimeSpan.FromSeconds(10));
                if (result is null)
                {
                    return (false, $"No screenshot was produced (status: '{status}').");
                }

                Save(result.Image, folder, "ui-edge-overlay.png");
                double scale = Monitors.FromPoint(Monitors.GetAll(), area.X, area.Y).Scale;
                var (rowsOk, details) = ScrollFixtureWindow.VerifyVertical(result.Image, scale, checkHeader: false);
                return (rowsOk && ended, $"{details} {result.Image.Width}×{result.Image.Height} px; final status: '{status}'.");
            }
            finally
            {
                coordinator.Cancel();
            }
        });

    public static async Task<(bool Passed, string Details)> EditorAsync(string folder)
    {
        var check = new Checklist();
        var host = new TestEditorHost(folder);
        var editor = new EditorWindow(SampleImage(600, 400), host, new PixelRect(100, 100, 600, 400)) { Topmost = true };
        editor.Show();
        await Task.Delay(1000);
        if (!await FocusAsync(editor))
        {
            editor.DiscardAndClose();
            return (false, "The editor could not get the keyboard focus, so no input was sent.");
        }

        Point At(double x, double y) => editor.Surface.PointToScreen(new Point(x, y));
        T? Last<T>() where T : Annotation => editor.Document.Annotations.OfType<T>().LastOrDefault();
        async Task UseTool(string tag, bool keepOptionsOpen = false)
        {
            await InputDriver.ClickAsync(Center(editor.ToolStrip.Children.OfType<RadioButton>().First(b => (string)b.Tag == tag)));
            if (!keepOptionsOpen && editor.Flyout.IsOpen)
            {
                await InputDriver.KeysAsync(InputDriver.Escape); // the options flyout can sit over the drawing spot
            }
        }

        // Pen + its option flyout
        await UseTool("Pen", keepOptionsOpen: true);
        check.Expect(editor.Flyout.IsOpen, "pen options flyout opens beside the tool");
        var swatches = Descendants<RadioButton>(editor.FlyoutHost).ToList();
        if (swatches.Count >= 5)
        {
            await InputDriver.ClickAsync(Center(swatches[4]));
        }

        check.Expect(editor.Options.PenColor == Palette.Blue, "picking the blue swatch changes the pen color");
        check.Expect(editor.Flyout.IsOpen, "the pen options stay open after picking a color");
        Save(ScreenCapture.Capture(WindowLocator.GetVisibleBounds(new WindowInteropHelper(editor).Handle)), folder, "ui-editor-flyout.png");
        await InputDriver.DragAsync(At(300, 25), At(420, 45)); // clear of the open flyout, which sits beside the tool strip
        check.Expect(Last<StrokeAnnotation>()?.Color == Palette.Blue, "pen draws a blue stroke");
        check.Expect(!editor.Flyout.IsOpen, "drawing on the canvas closes the flyout");
        await UseTool("Pen", keepOptionsOpen: true);
        check.Expect(editor.Flyout.IsOpen, "clicking the active tool reopens its options");
        await UseTool("Pen", keepOptionsOpen: true);
        check.Expect(!editor.Flyout.IsOpen, "clicking it again closes them");

        // Every drawing tool
        await UseTool("Highlighter");
        await InputDriver.DragAsync(At(40, 150), At(260, 150));
        check.Expect(Last<StrokeAnnotation>()?.Kind == StrokeKind.Highlighter, "highlighter draws");
        await UseTool("Arrow");
        await InputDriver.DragAsync(At(320, 60), At(520, 160));
        var arrow = Last<LineAnnotation>();
        check.Expect(arrow?.Kind == LineKind.Arrow, "arrow draws");
        await UseTool("Shape");
        await InputDriver.DragAsync(At(300, 220), At(420, 300));
        var shape = Last<ShapeAnnotation>();
        check.Expect(shape?.Kind == ShapeKind.Rectangle, "rectangle draws");
        await UseTool("Text");
        await InputDriver.ClickAsync(At(60, 330));
        string textState = $"editors: {editor.EditLayer.Children.Count}, focus: {System.Windows.Input.Keyboard.FocusedElement?.GetType().Name ?? "none"}, flyout open: {editor.Flyout.IsOpen}";
        await InputDriver.TypeAsync("hello");
        await InputDriver.KeysAsync(InputDriver.Enter);
        check.Expect(Last<TextAnnotation>()?.Text == "hello", $"typed text is placed (got '{Last<TextAnnotation>()?.Text}'; after click {textState})");

        // Copy text: Windows text recognition reads the text in the screenshot (the "hello" just typed)
        Clipboard.Clear();
        await InputDriver.ClickAsync(Center(editor.CopyTextButton));
        await WaitUntil(Clipboard.ContainsText, TimeSpan.FromSeconds(15));
        string read = Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty;
        check.Expect(read.Contains("hello", StringComparison.OrdinalIgnoreCase), $"Copy text reads the text in the screenshot (got '{read.ReplaceLineEndings(" / ")}')");
        await UseTool("Step");
        await InputDriver.ClickAsync(At(480, 250));
        await InputDriver.ClickAsync(At(540, 250));
        check.Expect(editor.Document.Annotations.OfType<StepAnnotation>().Select(s => s.Number).SequenceEqual([1, 2]), "numbered steps count 1, 2");
        await UseTool("Blur");
        await InputDriver.DragAsync(At(440, 20), At(580, 80));
        check.Expect(Last<ObscureAnnotation>()?.Mode == ObscureMode.Blur, "blur area is added");
        await UseTool("Redact");
        await InputDriver.DragAsync(At(440, 320), At(580, 380));
        check.Expect(Last<ObscureAnnotation>()?.Mode == ObscureMode.Redact, "redaction is added");
        check.Expect(editor.Document.Annotations.Count == 9, $"9 annotations drawn (got {editor.Document.Annotations.Count})");
        Save(ScreenCapture.Capture(WindowLocator.GetVisibleBounds(new WindowInteropHelper(editor).Handle)), folder, "ui-editor-annotated.png");

        // Decorated tools: a sticker, a spotlight, and text with a chosen font and style
        await UseTool("Stamp", keepOptionsOpen: true);
        var star = Descendants<RadioButton>(editor.FlyoutHost).FirstOrDefault(b => b.Tag as string == nameof(StampSymbol.Star));
        if (star is not null)
        {
            await InputDriver.ClickAsync(Center(star));
            await Task.Delay(300); // the flyout is rebuilt to show the sticker's color
        }

        check.Expect(editor.Options.StampSymbol == StampSymbol.Star && editor.Options.StampColor == Palette.Yellow, "picking the star sticker also picks its color");
        check.Expect(editor.Flyout.IsOpen, "the options flyout stays open while choosing");
        Save(ScreenCapture.Capture(WindowLocator.GetVisibleBounds(new WindowInteropHelper(editor).Handle)), folder, "ui-editor-stickers.png");
        if (editor.Flyout.IsOpen)
        {
            await InputDriver.KeysAsync(InputDriver.Escape);
        }

        await InputDriver.ClickAsync(At(250, 200));
        check.Expect(Last<StampAnnotation>()?.Symbol == StampSymbol.Star, "clicking places the star sticker");

        await UseTool("Spotlight");
        await InputDriver.DragAsync(At(30, 20), At(200, 120));
        var spotlight = Last<SpotlightAnnotation>();
        check.Expect(spotlight is { Bounds.Width: > 150 }, "dragging adds a spotlight");
        var lit = DocumentFlattener.Flatten(editor.Document, editor.Surface.Effects);
        var original = editor.Document.Image;
        check.Expect(
            Brightness(lit.GetPixel(590, 230)) < Brightness(original.GetPixel(590, 230)) - 40 && lit.GetPixel(180, 40) == original.GetPixel(180, 40),
            "the spotlight dims everything else and keeps its own area unchanged");

        await UseTool("Text", keepOptionsOpen: true);
        var fonts = Descendants<ComboBox>(editor.FlyoutHost).FirstOrDefault();
        var georgia = fonts?.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag as string == "Georgia");
        if (fonts is not null && georgia is not null)
        {
            fonts.SelectedItem = georgia;
        }

        var outline = Descendants<RadioButton>(editor.FlyoutHost).FirstOrDefault(b => b.Content as string == "Outline");
        if (outline is not null)
        {
            await InputDriver.ClickAsync(Center(outline));
        }

        Save(ScreenCapture.Capture(WindowLocator.GetVisibleBounds(new WindowInteropHelper(editor).Handle)), folder, "ui-editor-text-options.png");
        if (editor.Flyout.IsOpen)
        {
            await InputDriver.KeysAsync(InputDriver.Escape);
        }

        await InputDriver.ClickAsync(At(200, 250));
        await InputDriver.TypeAsync("fancy"); // the input driver types unshifted letters
        await InputDriver.KeysAsync(InputDriver.Enter);
        var fancy = Last<TextAnnotation>();
        check.Expect(fancy is { Text: "fancy", FontFamily: "Georgia", Style: TextStyle.Outline }, $"text uses the chosen font and style (got '{fancy?.Text}', {fancy?.FontFamily}, {fancy?.Style})");
        Save(ScreenCapture.Capture(WindowLocator.GetVisibleBounds(new WindowInteropHelper(editor).Handle)), folder, "ui-editor-decorated.png");

        // The Settings button, and toolbar changes from Settings reaching the open editor
        await InputDriver.ClickAsync(Center(editor.SettingsButton));
        check.Expect(host.SettingsRequests == 1, "the editor's Settings button opens Settings");
        host.Apply(host.Settings with { HiddenTools = EditorToolSet.Of(EditorTool.Highlighter, EditorTool.Spotlight) });
        await Task.Delay(200);
        var shown = ToolTags(editor);
        check.Expect(!shown.Contains("Highlighter") && !shown.Contains("Spotlight") && shown.Contains("Stamp"), $"hidden tools leave the open editor's toolbar (shows {string.Join(", ", shown)})");
        await InputDriver.KeysAsync((byte)'H');
        check.Expect(editor.ToolStrip.Children.OfType<RadioButton>().First(b => b.Tag as string == "Text").IsChecked == true, "a hidden tool's shortcut does nothing");
        host.Apply(host.Settings with { HiddenTools = EditorToolSet.Empty });
        await Task.Delay(200);
        check.Expect(ToolTags(editor).Contains("Highlighter"), "showing tools again puts them back");

        // Select, move, delete
        await UseTool("Select");
        if (shape is not null)
        {
            await InputDriver.ClickAsync(At(shape.Bounds.X + 30, shape.Bounds.Y));
            check.Expect(editor.SelectedId == shape.Id, "clicking a shape's outline selects it");
            await InputDriver.DragAsync(At(shape.Bounds.X + 30, shape.Bounds.Y), At(shape.Bounds.X - 30, shape.Bounds.Y + 30));
            var moved = editor.Document.Find(shape.Id) as ShapeAnnotation;
            check.Expect(moved is not null && Math.Abs(moved.Bounds.X - (shape.Bounds.X - 60)) < 4 && Math.Abs(moved.Bounds.Y - (shape.Bounds.Y + 30)) < 4, "dragging moves the selected shape");
            await InputDriver.KeysAsync(InputDriver.Delete);
            check.Expect(editor.Document.Find(shape.Id) is null, "Delete removes the selected shape");
        }

        // Eraser, undo, redo
        await UseTool("Eraser");
        if (arrow is not null)
        {
            var middle = new Point((arrow.Start.X + arrow.End.X) / 2, (arrow.Start.Y + arrow.End.Y) / 2);
            string under = AnnotationGeometry.HitTopmost(editor.Document, middle, editor.HitTolerance)?.GetType().Name ?? "nothing";
            await InputDriver.ClickAsync(At(middle.X, middle.Y));
            check.Expect(editor.Document.Find(arrow.Id) is null, $"eraser removes the arrow (topmost there: {under})");
            await InputDriver.KeysAsync(InputDriver.Control, (byte)'Z');
            check.Expect(editor.Document.Find(arrow.Id) is not null, "Ctrl+Z brings the arrow back");
            await InputDriver.KeysAsync(InputDriver.Control, (byte)'Y');
            check.Expect(editor.Document.Find(arrow.Id) is null, "Ctrl+Y removes it again");
        }

        // Zoom and copy
        string zoomBefore = editor.ZoomText.Text;
        await InputDriver.KeysAsync(InputDriver.Control, InputDriver.OemPlus);
        check.Expect(editor.ZoomText.Text != zoomBefore, $"Ctrl+= zooms in ({zoomBefore} → {editor.ZoomText.Text})");
        await InputDriver.KeysAsync(InputDriver.Control, (byte)'0');
        await InputDriver.KeysAsync(InputDriver.Control, (byte)'C');
        await WaitUntil(Clipboard.ContainsImage, TimeSpan.FromSeconds(5)); // copying runs behind the loading card
        var copied = Clipboard.ContainsImage() ? Clipboard.GetImage() : null;
        check.Expect(copied is { PixelWidth: 600, PixelHeight: 400 }, $"Ctrl+C copies the 600×400 image (got {copied?.PixelWidth}×{copied?.PixelHeight})");

        // Crop
        await UseTool("Crop");
        check.Expect(editor.CropBar.IsVisible, "crop bar appears");
        await InputDriver.DragAsync(At(598, 398), At(498, 298)); // grab the corner handle, pull it in by 100 px
        await InputDriver.KeysAsync(InputDriver.Enter);
        check.Expect(editor.Document.Width == 500 && editor.Document.Height == 300, $"crop gives 500×300 (got {editor.Document.Width}×{editor.Document.Height})");

        // Export as printable PDF with Quick save
        await InputDriver.KeysAsync(InputDriver.Control, (byte)'S');
        check.Expect(editor.ExportOverlay.IsVisible, "Ctrl+S opens the export sheet");
        await InputDriver.ClickAsync(Center(editor.ExportSheet.FormatPdf));
        await InputDriver.ClickAsync(Center(editor.ExportSheet.LayoutMultipage));
        check.Expect(editor.ExportSheet.PaperOptions.IsVisible, "printable pages show paper and orientation options");
        Save(ScreenCapture.Capture(WindowLocator.GetVisibleBounds(new WindowInteropHelper(editor).Handle)), folder, "ui-editor-export.png");
        int pdfsBefore = Directory.GetFiles(folder, "screenshot-*.pdf").Length;
        editor.ExportSheet.QuickSaveButton.BringIntoView();
        await Task.Delay(250);
        await InputDriver.ClickAsync(Center(editor.ExportSheet.QuickSaveButton));
        await WaitUntil(() => Directory.GetFiles(folder, "screenshot-*.pdf").Length > pdfsBefore, TimeSpan.FromSeconds(10));
        string? pdf = Directory.GetFiles(folder, "screenshot-*.pdf").OrderBy(File.GetLastWriteTimeUtc).LastOrDefault();
        check.Expect(pdf is not null && File.ReadAllText(pdf, Encoding.Latin1).StartsWith("%PDF-1.7", StringComparison.Ordinal), "Quick save writes the PDF");
        await WaitUntil(() => !editor.ExportOverlay.IsVisible, TimeSpan.FromSeconds(3));
        check.Expect(!editor.ExportOverlay.IsVisible, "export sheet closes after saving");
        check.Expect(host.Settings.DefaultFormat == ExportFormat.Pdf && host.Settings.PdfLayout == PdfLayoutMode.Multipage, "export choices are remembered");

        editor.Close();
        await Task.Delay(400);
        check.Expect(!editor.IsVisible, "editor closes without a prompt once saved");
        return check.Result("pen (with color option), highlighter, arrow, shape, text, steps, blur, redact, stickers, spotlight, text font and style, Settings button, live toolbar changes, select/move/delete, eraser, undo/redo, zoom, copy, crop and PDF quick-save.");
    }

    public static async Task<(bool Passed, string Details)> SettingsAsync(string folder)
    {
        var check = new Checklist();
        var host = new TestSettingsHost();
        var window = new SettingsWindow(host) { Topmost = true };
        window.Show();
        await Task.Delay(800);
        if (!await FocusAsync(window))
        {
            window.Close();
            return (false, "Settings could not get the keyboard focus, so no input was sent.");
        }
        check.Expect(!HasTaskbarButton(window), "Settings has no taskbar button");
        SaveWindow(window, folder, "ui-settings-general.png");

        // General
        await InputDriver.ClickAsync(Center(window.StartWithWindows));
        await InputDriver.ClickAsync(Center(window.TrayStartsCapture));

        // Capture
        await InputDriver.ClickAsync(Center(window.NavCapture));
        check.Expect(window.PageCapture.IsVisible && !window.PageGeneral.IsVisible, "the page list switches pages");
        await InputDriver.ClickAsync(Center(window.HotkeyButton));
        check.Expect(host.Suspensions == 1, "recording a shortcut pauses the global hotkey");
        await InputDriver.KeysAsync(InputDriver.Control, InputDriver.Shift, InputDriver.F9);
        check.Expect(window.HotkeyButton.Content as string == "Ctrl + Shift + F9", $"recorder captures Ctrl + Shift + F9 (shows '{window.HotkeyButton.Content}')");
        window.BlurSlider.Value = 12;
        SaveWindow(window, folder, "ui-settings-capture.png");

        // Saving
        await InputDriver.ClickAsync(Center(window.NavSaving));
        await InputDriver.ClickAsync(Center(window.FormatJpeg));
        SaveWindow(window, folder, "ui-settings-saving.png");

        // Editor & tools
        await InputDriver.ClickAsync(Center(window.NavTools));
        if (window.ToolToggle(EditorTool.Crop) is { } cropToggle)
        {
            await InputDriver.ClickAsync(Center(cropToggle));
        }

        var fonts = Descendants<ComboBox>(window.FontHost).FirstOrDefault();
        var georgia = fonts?.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag as string == "Georgia");
        if (fonts is not null && georgia is not null)
        {
            fonts.SelectedItem = georgia;
        }

        window.StyleShadow.BringIntoView(); // the default-style card is below the fold
        await Task.Delay(300);
        await InputDriver.ClickAsync(Center(window.StyleShadow));
        var preview = window.TextPreview.Annotation as TextAnnotation;
        check.Expect(preview is { FontFamily: "Georgia", Style: TextStyle.Shadow }, $"the preview follows the chosen font and style (shows {preview?.FontFamily}, {preview?.Style})");
        SaveWindow(window, folder, "ui-settings-tools.png");
        await InputDriver.ClickAsync(Center(window.SaveButton));

        var applied = host.Applied;
        check.Expect(applied?.Hotkey == new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, InputDriver.F9), "the new shortcut is saved");
        check.Expect(applied?.LaunchAtStartup == true, "Start with Windows toggles on");
        check.Expect(applied?.TrayClick == TrayClickAction.Capture, "the tray icon click action is saved");
        check.Expect(applied?.DefaultFormat == ExportFormat.Jpeg, "default format changes to JPEG");
        check.Expect(applied?.BlurStrength == 12, "blur strength is saved");
        check.Expect(applied?.HiddenTools == EditorToolSet.Of(EditorTool.Crop), $"switching Crop off hides it (saved: {applied?.HiddenTools})");
        check.Expect(applied is { TextFont: "Georgia", TextStyle: TextStyle.Shadow }, "the default font and text style are saved");
        check.Expect(!window.IsVisible, "Save closes the window");

        // Restore defaults
        var customized = new TestSettingsHost(new AppSettings
        {
            HiddenTools = EditorToolSet.Of(EditorTool.Pen, EditorTool.Blur),
            TextStyle = TextStyle.Label,
            TrayClick = TrayClickAction.Capture,
            BlurStrength = 20,
            SaveFolder = folder,
        });
        var again = new SettingsWindow(customized) { Topmost = true };
        again.Show();
        again.Activate();
        await Task.Delay(600);
        await InputDriver.ClickAsync(Center(Descendants<Button>(again).First(b => b.Content as string == "Restore defaults")));
        await InputDriver.ClickAsync(Center(again.SaveButton));
        var defaults = new AppSettings();
        check.Expect(
            customized.Applied is { } restored && restored.HiddenTools.IsEmpty && restored.TextStyle == defaults.TextStyle
                && restored.TrayClick == defaults.TrayClick && restored.BlurStrength == defaults.BlurStrength && restored.SaveFolder.Length == 0,
            "Restore defaults puts every option back");
        return check.Result("pages, tray click action, shortcut recorder, toggles, format, tool visibility, font and text style with live preview, Save and Restore defaults.");
    }

    /// <summary>The real app host: tray click, no taskbar buttons, minimize to the tray, the editor's Settings button.</summary>
    public static async Task<(bool Passed, string Details)> TrayAsync(string folder)
    {
        var check = new Checklist();
        var store = new SettingsStore(Path.Combine(folder, "tray-test-settings"));
        store.Save(new AppSettings { ShowWelcome = false, ShowNotifications = false, SaveFolder = folder });
        using var host = new AppHost(store); // adds a second tray icon until disposed; the hotkey is not registered

        host.OnTrayClicked();
        await Task.Delay(700);
        var settings = host.SettingsWindow;
        check.Expect(settings is { IsVisible: true }, "with no editor open, clicking the tray icon opens Settings");
        check.Expect(settings is not null && !HasTaskbarButton(settings), "Settings has no taskbar button");
        settings?.Close();
        await Task.Delay(300);

        var editor = host.OpenEditor(SampleImage(500, 320), new PixelRect(120, 120, 500, 320));
        await Task.Delay(1000);
        check.Expect(!HasTaskbarButton(editor), "the editor has no taskbar button");
        await InputDriver.ClickAsync(Center(editor.MinimizeButton));
        await Task.Delay(500);
        check.Expect(!editor.IsVisible && host.Editors.Contains(editor), "minimize hides the editor in the notification area and keeps it open");

        host.OnTrayClicked();
        await Task.Delay(700);
        check.Expect(editor.IsVisible, "clicking the tray icon brings the editor back");
        check.Expect(host.SettingsWindow is null, "while an editor is open, the click shows the editor instead of Settings");

        await InputDriver.ClickAsync(Center(editor.SettingsButton));
        await Task.Delay(700);
        check.Expect(host.SettingsWindow is { IsVisible: true }, "the editor's Settings button opens Settings");
        if (host.SettingsWindow is { } fromEditor)
        {
            SaveWindow(fromEditor, folder, "ui-tray-settings-from-editor.png");
        }

        host.SettingsWindow?.Close();
        editor.DiscardAndClose();
        await Task.Delay(400);
        check.Expect(host.Editors.Count == 0, "a closed editor leaves the tray menu");
        return check.Result("tray click opens Settings, no taskbar buttons, minimize to tray, tray click restores the editor, editor's Settings button.");
    }

    /// <summary>Gives a test window the keyboard focus; tests only send keys when this succeeds, so keys never reach other apps.</summary>
    private static async Task<bool> FocusAsync(Window window)
    {
        window.Activate();
        await Task.Delay(200);
        return window.IsActive || await BrowserFixture.BringToFrontAsync(new WindowInteropHelper(window).Handle);
    }

    /// <summary>Whether Windows gives the window a taskbar button (unowned, not a tool window, or an app window).</summary>
    private static bool HasTaskbarButton(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        bool owned = NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER) != IntPtr.Zero;
        bool toolWindow = (style & NativeMethods.WS_EX_TOOLWINDOW) != 0;
        bool appWindow = (style & NativeMethods.WS_EX_APPWINDOW) != 0;
        return appWindow || (!owned && !toolWindow);
    }

    private static List<string> ToolTags(EditorWindow editor) =>
        editor.ToolStrip.Children.OfType<RadioButton>().Select(b => b.Tag as string ?? string.Empty).ToList();

    private static int Brightness(int argb) => ((argb >> 16) & 0xFF) + ((argb >> 8) & 0xFF) + (argb & 0xFF);

    private static void SaveWindow(Window window, string folder, string name) =>
        Save(ScreenCapture.Capture(WindowLocator.GetVisibleBounds(new WindowInteropHelper(window).Handle)), folder, name);

    private static IEnumerable<CaptureOverlayWindow> Overlays() => Application.Current.Windows.OfType<CaptureOverlayWindow>();

    private static Point Center(FrameworkElement element) =>
        element.PointToScreen(new Point(element.ActualWidth / 2, element.ActualHeight / 2));

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in Descendants<T>(child))
            {
                yield return descendant;
            }
        }
    }

    private static async Task<bool> WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(100);
        }

        return condition();
    }

    private static void Save(PixelBuffer image, string folder, string name) =>
        ExportService.Export(image, new ExportRequest(Path.Combine(folder, name), ExportFormat.Png, 90, new PdfExportOptions(), 1));

    private static PixelBuffer SampleImage(int width, int height)
    {
        var pixels = new int[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool grid = x % 40 == 0 || y % 40 == 0;
                int r = grid ? 210 : 245;
                int g = grid ? 214 : 247 - (y * 30 / height);
                int b = grid ? 222 : 250;
                pixels[(y * width) + x] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
            }
        }

        return PixelBuffer.Wrap(width, height, pixels);
    }

    private sealed class Checklist
    {
        private readonly List<string> _failed = [];
        private int _passed;

        public void Expect(bool condition, string what)
        {
            if (condition)
            {
                _passed++;
            }
            else
            {
                _failed.Add(what);
            }
        }

        public (bool Passed, string Details) Result(string summary) => _failed.Count == 0
            ? (true, $"{_passed} checks passed: {summary}")
            : (false, $"{_failed.Count} of {_passed + _failed.Count} checks failed: {string.Join("; ", _failed)}.");
    }
}
