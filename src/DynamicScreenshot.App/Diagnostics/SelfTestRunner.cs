using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Diagnostics;

internal sealed record SelfTestResult(string Name, bool Passed, string Details, TimeSpan Duration);

/// <summary>
/// End-to-end checks on this PC with the real pieces: screen capture, scroll input, stitching,
/// annotation flattening and file export. Run with <c>DynamicScreenshot.exe --selftest [--browser] [--report folder]</c>.
/// </summary>
internal static class SelfTestRunner
{
    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(90);

    public static async Task<int> RunAsync(AppArguments arguments)
    {
        string folder = arguments.ReportFolder ?? Path.Combine(Path.GetTempPath(), "DynamicScreenshot-selftest");
        Directory.CreateDirectory(folder);
        Log.Info($"Self-test started; report folder {folder}.");
        var results = new List<SelfTestResult>();
        PixelBuffer? stitched = null;

        // --only <words> runs just the checks whose names contain those words.
        async Task Run(string name, Func<Task<(bool Passed, string Details)>> test)
        {
            if (arguments.Only is { Length: > 0 } only && !name.Contains(only, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            results.Add(await RunCaseAsync(name, test));
        }

        if (arguments.WebsitePictures)
        {
            // Pictures for the landing page, not a test: real input on QRARG's public website, so it runs only when asked for.
            await Run("Pictures: QShot on the QRARG website, for the landing page", () => UiFlowTests.WebsitePicturesAsync(folder));
            return FinishRun(folder, results);
        }

        await Run("Scrolling capture — vertical (sticky header + scrollbar)", async () =>
        {
            var (passed, details, image) = await CaptureFixtureAsync(horizontal: false, folder);
            stitched = image;
            return (passed, details);
        });
        await Run("Scrolling capture — horizontal", async () =>
        {
            var (passed, details, _) = await CaptureFixtureAsync(horizontal: true, folder);
            return (passed, details);
        });
        await Run("Annotations flatten correctly (redact, blur, arrow, text)", () => Task.FromResult(CheckFlattening(folder)));
        await Run("Decorations render (spotlight, stickers, text styles and fonts, dashed lines)", () => Task.FromResult(DecorationChecks.Run(folder)));
        await Run("Share icons render from their logos", () => Task.FromResult(ShareIconChecks.Run(folder)));
        await Run("Text recognition and selectable PDF text", () => TextChecks.RunAsync(folder));
        await Run("Export PNG, JPEG, PDF (single page and A4 pages)", () => CheckExportsAsync(stitched ?? SampleImage(), folder));
        if (arguments.IncludeBrowser)
        {
            await Run("Scrolling capture — Microsoft Edge web page", () => BrowserFixture.RunAsync(folder));
        }

        if (arguments.UiTests)
        {
            await Run("UI: global hotkey Alt + S", UiFlowTests.HotkeyAsync);
            await Run("UI: Print Screen as the default screenshot app", UiFlowTests.PrintScreenAsync);
            await Run("UI: capture overlay — Lightshot select, resize, draw, Esc and finish", () => UiFlowTests.OverlaySelectionAsync(folder));
            await Run("UI: capture overlay — recolor drawn marks, and the color picker", () => UiFlowTests.OverlayRecolorAsync(folder));
            await Run("UI: capture overlay — magnifier while adjusting, and the wheel sizing tools, text and marks", () => UiFlowTests.OverlayMagnifierAndWheelAsync(folder));
            await Run("UI: capture overlay — drawing tools pause while scrolling and come back", () => UiFlowTests.OverlayToolsPauseAsync(folder));
            await Run("UI: capture overlay — scroll capture of another app", () => UiFlowTests.OverlayScrollCaptureAsync(folder));
            await Run("UI: capture overlay — direction buttons and keys start and stop the scrolling capture", () => UiFlowTests.OverlayDirectionsAsync(folder));
            await Run("UI: capture overlay — start and stop marks keep exactly the part between them", () => UiFlowTests.OverlayStartStopAsync(folder));
            await Run("UI: capture overlay — sideways start and stop marks", () => UiFlowTests.OverlayStartStopSidewaysAsync(folder));
            await Run("UI: capture overlay — drawing in the middle of a scrolling capture lands on its content", () => UiFlowTests.OverlayDrawMidCaptureAsync(folder));
            if (arguments.IncludeBrowser)
            {
                await Run("UI: capture overlay — scroll capture of an Edge web page", () => UiFlowTests.OverlayEdgeCaptureAsync(folder));
                await Run("UI: capture overlay — directions on an Edge web page, which can't scroll sideways", () => UiFlowTests.OverlayEdgeDirectionsAsync(folder));
            }

            await Run("UI: settings window", () => UiFlowTests.SettingsAsync(folder));
            await Run("UI: tray icon opens Settings, no taskbar button", () => UiFlowTests.TrayAsync(folder));
        }

        return FinishRun(folder, results);
    }

    private static int FinishRun(string folder, List<SelfTestResult> results)
    {
        string report = WriteReport(folder, results);
        Log.Info($"Self-test finished: {results.Count(r => r.Passed)}/{results.Count} passed. Report: {report}");
        return results.All(r => r.Passed) ? 0 : 1;
    }

    internal static async Task<(PixelBuffer? Image, EngineStatus Status, int Frames)> RunEngineAsync(
        PixelRect area, StitchAxis axis, IntPtr target, IntPtr root, ScrollDirection direction)
    {
        using var engine = new ScrollCaptureEngine(area, axis, target, root);
        var ended = new TaskCompletionSource<EngineSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        EngineSnapshot? last = null;
        engine.Updated += snapshot =>
        {
            last = snapshot;
            if (snapshot.Status is EngineStatus.EndReached or EngineStatus.NeedsAttention or EngineStatus.Failed)
            {
                ended.TrySetResult(snapshot);
            }
        };
        engine.Start();
        engine.SetAuto(direction);
        await Task.WhenAny(ended.Task, Task.Delay(CaptureTimeout));
        var image = (await engine.FinishAsync())?.Image;
        var final = ended.Task.IsCompleted ? ended.Task.Result : last;
        return (image, final?.Status ?? EngineStatus.Starting, final?.Frames ?? 0);
    }

    private static async Task<SelfTestResult> RunCaseAsync(string name, Func<Task<(bool Passed, string Details)>> test)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var (passed, details) = await test();
            return new SelfTestResult(name, passed, details, watch.Elapsed);
        }
        catch (Exception ex)
        {
            Log.Error($"Self-test case '{name}' crashed.", ex);
            return new SelfTestResult(name, false, $"Crashed: {ex.GetType().Name}: {ex.Message}", watch.Elapsed);
        }
    }

    private static async Task<(bool Passed, string Details, PixelBuffer? Image)> CaptureFixtureAsync(bool horizontal, string folder)
    {
        var fixture = new ScrollFixtureWindow(horizontal);
        fixture.Show();
        fixture.Activate();
        await Task.Delay(700);
        try
        {
            var area = fixture.CaptureArea();
            var hwnd = new WindowInteropHelper(fixture).Handle;
            var (image, status, frames) = await RunEngineAsync(
                area, horizontal ? StitchAxis.Horizontal : StitchAxis.Vertical, hwnd, hwnd, horizontal ? ScrollDirection.Right : ScrollDirection.Down);
            if (image is null)
            {
                return (false, $"No image was produced (engine status: {status}).", null);
            }

            string file = Path.Combine(folder, horizontal ? "fixture-horizontal.png" : "fixture-vertical.png");
            ExportService.Export(image, new ExportRequest(file, ExportFormat.Png, 90, new PdfExportOptions(), 1));
            var (passed, details) = horizontal
                ? ScrollFixtureWindow.VerifyHorizontal(image, fixture.Scale)
                : ScrollFixtureWindow.VerifyVertical(image, fixture.Scale);
            return (passed, $"{details} Output {image.Width}×{image.Height} px from a {area.Width}×{area.Height} px area, {frames} frames, end state: {status}. Saved {Path.GetFileName(file)}.", image);
        }
        finally
        {
            fixture.Close();
        }
    }

    private static (bool Passed, string Details) CheckFlattening(string folder)
    {
        var image = SampleImage();
        var redact = new ObscureAnnotation(new RectD(20, 20, 120, 60), ObscureMode.Redact, 0, ArgbColor.Black);
        var blur = new ObscureAnnotation(new RectD(200, 20, 150, 100), ObscureMode.Blur, 8, ArgbColor.Black);
        var arrow = new LineAnnotation(new PointD(40, 260), new PointD(300, 170), Palette.Red, 6, LineKind.Arrow);
        var text = new TextAnnotation(new PointD(30, 120), "Hello", Palette.Blue, 30, Bold: true, TextStyle.Plain);
        var document = EditorDocument.Create(image).Add(redact).Add(blur).Add(arrow).Add(text);

        var flat = DocumentFlattener.Flatten(document, new EffectCache());
        ExportService.Export(flat, new ExportRequest(Path.Combine(folder, "flatten.png"), ExportFormat.Png, 90, new PdfExportOptions(), 1));

        var problems = new List<string>();
        bool redacted = Enumerable.Range(20, 60).All(y => Enumerable.Range(20, 120).All(x => (flat.GetPixel(x, y) & 0xFFFFFF) == 0));
        if (!redacted)
        {
            problems.Add("redacted area still has original pixels");
        }

        var blurArea = new PixelRect(200, 20, 150, 100);
        if (flat.Crop(blurArea).ContentEquals(image.Crop(blurArea)))
        {
            problems.Add("blur area is unchanged");
        }

        int shaft = flat.GetPixel(170, 215);
        if (((shaft >> 16) & 0xFF) < 200 || ((shaft >> 8) & 0xFF) > 120)
        {
            problems.Add($"arrow shaft pixel is #{shaft & 0xFFFFFF:X6}, expected red");
        }

        var textArea = new PixelRect(30, 120, 80, 36);
        if (flat.Crop(textArea).ContentEquals(image.Crop(textArea)))
        {
            problems.Add("text was not drawn");
        }

        if (flat.GetPixel(395, 295) != image.GetPixel(395, 295))
        {
            problems.Add("pixels outside annotations changed");
        }

        return problems.Count == 0
            ? (true, "Redaction removes the original pixels; blur, arrow and text render where expected; other pixels untouched. Saved flatten.png.")
            : (false, string.Join("; ", problems) + ".");
    }

    private static async Task<(bool Passed, string Details)> CheckExportsAsync(PixelBuffer image, string folder)
    {
        var notes = new List<string>();
        bool ok = true;

        string png = Path.Combine(folder, "export.png");
        await ExportService.ExportAsync(image, new ExportRequest(png, ExportFormat.Png, 90, new PdfExportOptions(), 1));
        bool lossless = Decode(png).ContentEquals(image);
        ok &= lossless;
        notes.Add(lossless ? "PNG is pixel-identical" : "PNG differs from the source");

        string jpg = Path.Combine(folder, "export.jpg");
        await ExportService.ExportAsync(image, new ExportRequest(jpg, ExportFormat.Jpeg, 90, new PdfExportOptions(), 1));
        var jpeg = Decode(jpg);
        bool jpegOk = jpeg.Width == image.Width && jpeg.Height == image.Height;
        ok &= jpegOk;
        notes.Add(jpegOk ? $"JPEG decodes at {jpeg.Width}×{jpeg.Height}" : "JPEG has the wrong size");

        var continuous = new PdfExportOptions();
        if (PdfLayoutPlanner.FitsOnContinuousPage(image.Width, image.Height, continuous))
        {
            string single = Path.Combine(folder, "export-single.pdf");
            int pages = await ExportService.ExportAsync(image, new ExportRequest(single, ExportFormat.Pdf, 90, continuous, 1));
            bool singleOk = pages == 1 && File.ReadAllText(single, Encoding.Latin1).Contains("/Count 1 ", StringComparison.Ordinal);
            ok &= singleOk;
            notes.Add(singleOk ? "single-page PDF written" : "single-page PDF is wrong");
        }

        var a4 = new PdfExportOptions { Layout = PdfLayoutMode.Multipage, Paper = PaperSize.A4 };
        string multi = Path.Combine(folder, "export-a4.pdf");
        int expected = PdfLayoutPlanner.Plan(image.Width, image.Height, a4).Count;
        int written = await ExportService.ExportAsync(image, new ExportRequest(multi, ExportFormat.Pdf, 90, a4, 1));
        string pdfText = File.ReadAllText(multi, Encoding.Latin1);
        bool multiOk = written == expected && pdfText.StartsWith("%PDF-1.7", StringComparison.Ordinal) && pdfText.TrimEnd().EndsWith("%%EOF", StringComparison.Ordinal);
        ok &= multiOk;
        notes.Add(multiOk ? $"A4 PDF has {written} page(s)" : $"A4 PDF wrote {written} pages, expected {expected}");

        string half = Path.Combine(folder, "export-50.png");
        await ExportService.ExportAsync(image, new ExportRequest(half, ExportFormat.Png, 90, new PdfExportOptions(), 0.5));
        var scaled = Decode(half);
        bool scaleOk = Math.Abs(scaled.Width - (image.Width / 2.0)) <= 1 && Math.Abs(scaled.Height - (image.Height / 2.0)) <= 1;
        ok &= scaleOk;
        notes.Add(scaleOk ? "50% size export is half size" : "50% export has the wrong size");

        return (ok, string.Join("; ", notes) + ".");
    }

    private static PixelBuffer Decode(string path)
    {
        var decoder = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        return BitmapInterop.FromBitmapSource(decoder.Frames[0]);
    }

    /// <summary>A 400×300 test card with gradients and a grid, so effects visibly change it.</summary>
    private static PixelBuffer SampleImage()
    {
        const int Width = 400, Height = 300;
        var pixels = new int[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                bool grid = x % 20 == 0 || y % 20 == 0;
                int r = grid ? 40 : 120 + (x * 100 / Width);
                int g = grid ? 40 : 140 + (y * 100 / Height);
                int b = grid ? 40 : 200;
                pixels[(y * Width) + x] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
            }
        }

        return PixelBuffer.Wrap(Width, Height, pixels);
    }

    private static string WriteReport(string folder, IReadOnlyList<SelfTestResult> results)
    {
        var report = new StringBuilder();
        report.AppendLine("# QShot — self-test report");
        report.AppendLine();
        report.AppendLine(CultureInfo.InvariantCulture, $"Run: {DateTime.Now:yyyy-MM-dd HH:mm:ss}  ·  {results.Count(r => r.Passed)}/{results.Count} passed");
        report.AppendLine();
        report.AppendLine("| Result | Check | Time | Details |");
        report.AppendLine("|---|---|---|---|");
        foreach (var result in results)
        {
            string details = result.Details.Replace("|", "/", StringComparison.Ordinal);
            report.AppendLine(CultureInfo.InvariantCulture, $"| {(result.Passed ? "PASS" : "FAIL")} | {result.Name} | {result.Duration.TotalSeconds:0.0}s | {details} |");
        }

        string path = Path.Combine(folder, "report.md");
        File.WriteAllText(path, report.ToString());
        return path;
    }
}
