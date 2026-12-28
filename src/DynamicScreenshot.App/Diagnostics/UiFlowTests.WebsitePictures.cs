using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Controls;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// Pictures for the landing page: QShot at work on QRARG's public Projects page, in a maximized Edge app window with a
/// temporary profile, driven with real mouse and keyboard input. Every picture is cut to Edge's page area, so nothing
/// else on the screen is ever saved. Run with <c>--selftest --pictures --report &lt;folder&gt;</c> (needs Edge and an
/// internet connection). Places on the page are in CSS pixels, across from the page's middle (its content is centered).
/// </summary>
internal static partial class UiFlowTests
{
    private const string PicturesPage = "https://xrenes.github.io/qrarg/projects";

    public static Task<(bool Passed, string Details)> WebsitePicturesAsync(string folder) =>
        BrowserFixture.RunOnWebPageAsync(folder, PicturesPage, "QRARG", async (page, _) =>
        {
            var check = new Checklist();
            double scale = Monitors.FromPoint(Monitors.GetAll(), page.X + (page.Width / 2), page.Y + (page.Height / 2)).Scale;
            double middle = page.Width / scale / 2;
            double bottom = page.Height / scale;
            Point At(double fromMiddle, double y) => new(page.X + ((middle + fromMiddle) * scale), page.Y + (y * scale));
            var saved = new List<string>();
            void Picture(string name)
            {
                Save(ScreenCapture.Capture(page), folder, name);
                saved.Add(name);
            }

            // While scrolling, the overlay keeps itself out of screen captures (so the stitched frames show only the
            // page): this picture lays the overlay's own drawing over the page instead.
            void PictureWithOverlay(string name, CaptureOverlayWindow overlay)
            {
                Save(WithOverlay(ScreenCapture.Capture(page), page, overlay), folder, name);
                saved.Add(name);
            }

            Picture("web-page.png");
            await DrawOnPageAsync(check, At, Picture);
            await ScrollPageAsync(check, At, bottom, folder, PictureWithOverlay);
            return check.Result($"saved {string.Join(", ", saved)} ({page.Width}×{page.Height} px, scale {scale:0.##}).");
        });

    /// <summary>Select the page's heading, stats and filters, then the magnifier, the marks, the color picker and the save options.</summary>
    private static async Task DrawOnPageAsync(Checklist check, Func<double, double, Point> at, Action<string> picture)
    {
        var coordinator = new CaptureCoordinator();
        try
        {
            coordinator.Start(new AppSettings());
            await Task.Delay(800);
            var overlay = Overlays().FirstOrDefault(o => o.Monitor.IsPrimary);
            check.Expect(overlay is not null, "the overlay opens over the page");
            if (overlay is null)
            {
                return;
            }

            await InputDriver.DragAsync(at(-565, 112), at(565, 532), steps: 24);
            check.Expect(overlay.ToolPanel.IsVisible && overlay.ActionPanel.IsVisible, "the area is selected and its bars show");

            // The magnifier: grab the corner, show it, and put the corner back where it was.
            await InputDriver.PressAsync(at(565, 532));
            await InputDriver.GlideAsync(at(565, 532), at(590, 552));
            check.Expect(overlay.IsLoupeShown, "grabbing the corner shows the magnifier");
            picture("web-magnifier.png");
            await InputDriver.GlideAsync(at(590, 552), at(565, 532));
            await InputDriver.ReleaseAsync();
            picture("web-selected.png");

            // Marks in the starting red: a box round the numbers, an arrow to it, numbered steps and a label.
            await InputDriver.KeysAsync((byte)'R');
            await InputDriver.DragAsync(at(-262, 314), at(248, 358));
            await InputDriver.KeysAsync((byte)'A');
            await InputDriver.DragAsync(at(440, 232), at(266, 326));
            await InputDriver.KeysAsync((byte)'N');
            await InputDriver.ClickAsync(at(-215, 155));
            await InputDriver.ClickAsync(at(-292, 336));
            await InputDriver.ClickAsync(at(-190, 483));
            await InputDriver.KeysAsync((byte)'T');
            await InputDriver.ClickAsync(at(342, 196));
            await InputDriver.KeysAsync(InputDriver.Shift, (byte)'O');
            await InputDriver.TypeAsync("ur work");
            await InputDriver.KeysAsync(InputDriver.Enter);

            // A yellow marker over the word "Projects".
            await InputDriver.KeysAsync((byte)'H');
            if (await PickSwatchAsync(overlay, c => c.R + c.G - (2 * c.B)) is { } yellow)
            {
                check.Expect(true, $"the marker is yellow ({yellow})");
            }

            await EscapeUntilAsync(() => !overlay.OptionsCard.IsVisible, 2);
            await InputDriver.DragAsync(at(10, 156), at(168, 156));
            check.Expect(overlay.MarkCount >= 7, $"box, arrow, three steps, a label and the marker are drawn ({overlay.MarkCount} marks)");
            await RestMouseAsync(at(700, 700));
            picture("web-drawn.png");

            // Recolor: pick the box with Select, open the colors and the picker at the end of the row.
            await InputDriver.KeysAsync((byte)'V');
            await InputDriver.ClickAsync(at(-262, 336));
            if (overlay.ColorButton is { } colorButton)
            {
                await InputDriver.ClickAsync(Center(colorButton));
                var add = Descendants<Button>(overlay.OptionsHost).FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Pick any color");
                if (add is not null)
                {
                    await InputDriver.ClickAsync(Center(add));
                }

                check.Expect(Descendants<ColorPickerPanel>(overlay.OptionsHost).Any(), "the color picker opens under the colors");
                await RestMouseAsync(at(700, 700));
                picture("web-colors.png");
            }

            // Esc in layers: the hex box, the panel, then the tool (never one more: that would close the overlay).
            await EscapeUntilAsync(() => overlay.ActiveTool is null && !overlay.OptionsCard.IsVisible, 5);
            await InputDriver.ClickAsync(Center(overlay.SaveButton));
            check.Expect(
                await WaitUntil(() => overlay.OutputCard.IsVisible, TimeSpan.FromSeconds(1)),
                $"Save shows its options (tool {overlay.ActiveTool?.ToString() ?? "none"}, colors {(overlay.OptionsCard.IsVisible ? "open" : "closed")}, overlay {(coordinator.IsActive ? "open" : "closed")})");
            await RestMouseAsync(at(700, 700));
            picture("web-save.png");
        }
        finally
        {
            coordinator.Cancel();
            await Task.Delay(500);
        }
    }

    /// <summary>A scrolling capture of the whole projects list: the live preview part-way, then the finished long picture.</summary>
    private static async Task ScrollPageAsync(Checklist check, Func<double, double, Point> at, double bottom, string folder, Action<string, CaptureOverlayWindow> picture)
    {
        var coordinator = new CaptureCoordinator();
        CaptureResult? result = null;
        coordinator.Completed += (_, r) => result = r;
        try
        {
            coordinator.Start(new AppSettings());
            await Task.Delay(800);
            var overlay = Overlays().FirstOrDefault(o => o.Monitor.IsPrimary);
            if (overlay is null)
            {
                check.Expect(false, "the overlay opens again for the scrolling capture");
                return;
            }

            await InputDriver.DragAsync(at(-660, 96), at(660, bottom - 4), steps: 24);
            var area = overlay.SelectedArea;
            await InputDriver.KeysAsync(InputDriver.Down);
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive, TimeSpan.FromSeconds(3)), "↓ starts the scrolling capture");
            var outside = OutsidePoint(overlay, area);
            for (int turn = 0; turn < 4; turn++)
            {
                await InputDriver.WheelAsync(outside, -InputDriver.Notch);
                await Task.Delay(350);
            }

            await WaitUntil(() => overlay.PreviewCard.IsVisible, TimeSpan.FromSeconds(3));
            await Task.Delay(900);
            picture("web-scrolling.png", overlay);
            bool ended = await ScrollToEndAsync(overlay, area, TimeSpan.FromSeconds(60));
            check.Expect(ended, $"the capture scrolls to the end of the page (status: '{overlay.LiveStatus.Text}')");
            if (overlay.IsCapturingLive && HasForeground(overlay))
            {
                await FinishCaptureAsync(overlay);
            }

            await WaitUntil(() => result is not null, TimeSpan.FromSeconds(10));
            check.Expect(result is not null, "Enter finishes the long screenshot");
            if (result is not null)
            {
                Save(result.Image, folder, "web-long.png");
                check.Expect(result.Image.Height > area.Height * 2, $"the long screenshot is taller than two screens ({result.Image.Width}×{result.Image.Height} px)");
            }
        }
        finally
        {
            coordinator.Cancel();
            await Task.Delay(500);
        }
    }

    /// <summary>
    /// The page as the overlay shows it: the overlay's own drawing (rendered by WPF) wherever its window is, and the
    /// live page through the hole the scrolling capture cuts into it.
    /// </summary>
    private static PixelBuffer WithOverlay(PixelBuffer page, PixelRect area, CaptureOverlayWindow overlay)
    {
        if (overlay.Content is not FrameworkElement root)
        {
            return page;
        }

        double scale = VisualTreeHelper.GetDpi(overlay).DpiScaleX;
        var bitmap = new RenderTargetBitmap(
            (int)Math.Round(root.ActualWidth * scale), (int)Math.Round(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        int width = bitmap.PixelWidth, height = bitmap.PixelHeight;
        var over = new int[width * height];
        bitmap.CopyPixels(over, width * 4, 0);
        bool[]? shown = WindowShape(new System.Windows.Interop.WindowInteropHelper(overlay).Handle, width, height);

        var pixels = page.ToArray();
        int dx = area.X - overlay.Monitor.Bounds.X, dy = area.Y - overlay.Monitor.Bounds.Y;
        for (int y = 0; y < page.Height; y++)
        {
            for (int x = 0; x < page.Width; x++)
            {
                int ox = x + dx, oy = y + dy;
                if (ox < 0 || oy < 0 || ox >= width || oy >= height || (shown is not null && !shown[(oy * width) + ox]))
                {
                    continue;
                }

                int o = over[(oy * width) + ox];
                int alpha = (o >> 24) & 0xFF;
                if (alpha == 0)
                {
                    continue;
                }

                int i = (y * page.Width) + x, b = pixels[i], keep = 255 - alpha;
                int r = ((o >> 16) & 0xFF) + ((((b >> 16) & 0xFF) * keep) / 255);
                int g = ((o >> 8) & 0xFF) + ((((b >> 8) & 0xFF) * keep) / 255);
                int bl = (o & 0xFF) + (((b & 0xFF) * keep) / 255);
                pixels[i] = unchecked((int)0xFF000000) | (Math.Min(255, r) << 16) | (Math.Min(255, g) << 8) | Math.Min(255, bl);
            }
        }

        return PixelBuffer.Wrap(page.Width, page.Height, pixels);
    }

    /// <summary>Which of the window's pixels it shows (its window region), or null when it shows them all.</summary>
    private static bool[]? WindowShape(IntPtr hwnd, int width, int height)
    {
        IntPtr region = NativeMethods.CreateRectRgn(0, 0, 0, 0);
        try
        {
            const int Error = 0, NullRegion = 1;
            int kind = NativeMethods.GetWindowRgn(hwnd, region);
            if (kind == Error)
            {
                return null; // no region: the whole window shows
            }

            var shown = new bool[width * height];
            if (kind == NullRegion)
            {
                return shown;
            }

            uint size = NativeMethods.GetRegionData(region, 0, null);
            var data = new byte[size];
            if (NativeMethods.GetRegionData(region, size, data) == 0)
            {
                return null;
            }

            // RGNDATAHEADER: dwSize, iType, nCount, nRgnSize, then the bounds; the rectangles follow it.
            int header = BitConverter.ToInt32(data, 0), count = BitConverter.ToInt32(data, 8);
            for (int n = 0; n < count; n++)
            {
                int at = header + (n * 16);
                int left = Math.Max(0, BitConverter.ToInt32(data, at)), top = Math.Max(0, BitConverter.ToInt32(data, at + 4));
                int right = Math.Min(width, BitConverter.ToInt32(data, at + 8)), bottom = Math.Min(height, BitConverter.ToInt32(data, at + 12));
                for (int y = top; y < bottom; y++)
                {
                    Array.Fill(shown, true, (y * width) + left, Math.Max(0, right - left));
                }
            }

            return shown;
        }
        finally
        {
            NativeMethods.DeleteObject(region);
        }
    }

    /// <summary>Opens the color button's panel and clicks the swatch that scores highest; returns its color.</summary>
    private static async Task<ArgbColor?> PickSwatchAsync(CaptureOverlayWindow overlay, Func<ArgbColor, int> score)
    {
        if (overlay.ColorButton is not { } colorButton)
        {
            return null;
        }

        if (!overlay.OptionsCard.IsVisible)
        {
            await InputDriver.ClickAsync(Center(colorButton));
        }

        var best = Descendants<RadioButton>(overlay.OptionsHost)
            .Where(s => s.Tag is ArgbColor)
            .OrderByDescending(s => score((ArgbColor)s.Tag))
            .FirstOrDefault();
        if (best?.Tag is not ArgbColor color)
        {
            return null;
        }

        await InputDriver.ClickAsync(Center(best));
        return color;
    }

    /// <summary>Moves the mouse off the area and its bars, so no hover look or tooltip shows in a picture.</summary>
    private static async Task RestMouseAsync(Point point)
    {
        InputDriver.MoveTo(point);
        await Task.Delay(350);
    }

    /// <summary>Presses Esc until <paramref name="done"/> holds, at most <paramref name="most"/> times (one more would close the overlay).</summary>
    private static async Task EscapeUntilAsync(Func<bool> done, int most)
    {
        for (int i = 0; i < most && !done(); i++)
        {
            await InputDriver.KeysAsync(InputDriver.Escape);
        }
    }
}
