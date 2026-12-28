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

    /// <summary>Print Screen reaches the app rather than Windows' tool, and Windows' setting is put back afterwards.</summary>
    public static async Task<(bool Passed, string Details)> PrintScreenAsync()
    {
        if (PrintScreenKey.IsTaken())
        {
            return (true, "Skipped: Print Screen already belongs to this app on this PC.");
        }

        const string keyboard = @"HKEY_CURRENT_USER\Control Panel\Keyboard";
        const string setting = "PrintScreenKeyForSnippingEnabled";
        var check = new Checklist();
        object? before = Microsoft.Win32.Registry.GetValue(keyboard, setting, null);
        int tools = Process.GetProcessesByName("SnippingTool").Length + Process.GetProcessesByName("ScreenClippingHost").Length;
        try
        {
            PrintScreenKey.Take();
            check.Expect(Microsoft.Win32.Registry.GetValue(keyboard, setting, null) is 0, "Windows' own Print Screen tool is switched off");
            using var hotkeys = new HotkeyManager();
            check.Expect(hotkeys.TryRegister(HotkeyGesture.PrintScreen, out var error), $"Print Screen is free to use ({error ?? "ok"})");
            int presses = 0;
            hotkeys.Pressed += (_, _) => presses++;
            await InputDriver.KeysAsync((byte)VirtualKeyNames.PrintScreen);
            check.Expect(await WaitUntil(() => presses == 1, TimeSpan.FromSeconds(2)), $"one press reaches the app once ({presses})");
            await Task.Delay(800);
            int now = Process.GetProcessesByName("SnippingTool").Length + Process.GetProcessesByName("ScreenClippingHost").Length;
            check.Expect(now <= tools, "the Windows tool doesn't open");
        }
        finally
        {
            PrintScreenKey.Release();
        }

        check.Expect(Equals(Microsoft.Win32.Registry.GetValue(keyboard, setting, null), before), "turning it off puts Windows' setting back as it was");
        return check.Result("Print Screen starts a capture, the Windows tool stays closed, and the setting is restored.");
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

            await InputDriver.KeysAsync(InputDriver.Down); // ↓ starts the scrolling capture; the wheel does the scrolling
            check.Expect(await WaitUntil(() => overlay.IsCapturingLive, TimeSpan.FromSeconds(3)), "↓ starts the scrolling capture");
            bool ended = await ScrollToEndAsync(overlay, area, TimeSpan.FromSeconds(90));
            check.Expect(ended, $"wheel turns beside the page scroll it to the end (status: '{overlay.LiveStatus.Text}')");
            check.Expect(overlay.PreviewCard.IsVisible && overlay.PreviewImage.Source is not null, "live preview shows the growing screenshot");

            if (overlay.IsCapturingLive && HasForeground(overlay))
            {
                await FinishCaptureAsync(overlay); // Enter finishes (only while the overlay has the keyboard)
            }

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
            return check.Result($"selected another app with the mouse, ↓ started the scrolling capture and wheel turns scrolled to the end, Enter finished: {result.Image.Width}×{result.Image.Height} px. {rowDetails}");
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
                await InputDriver.KeysAsync(InputDriver.Down);
                bool ended = await ScrollToEndAsync(overlay, area, TimeSpan.FromSeconds(90));
                string status = overlay.LiveStatus.Text;
                if (overlay.IsCapturingLive && HasForeground(overlay))
                {
                    await FinishCaptureAsync(overlay);
                }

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
        int recordings = 0;
        foreach (var (keys, name) in new (byte[], string)[]
        {
            ([(byte)VirtualKeyNames.PrintScreen], "PrintScreen"),
            ([(byte)'A'], "A"),
            ([0x20], "Space"),
            ([0x09], "Tab"),
            ([0x5B, InputDriver.Shift, (byte)'S'], "Shift + Win + S"),
            ([InputDriver.Control, 0xBA], "Ctrl + ;"),
        })
        {
            await InputDriver.ClickAsync(Center(window.HotkeyButton));
            recordings++;
            await InputDriver.KeysAsync(keys);
            check.Expect(window.IsActive && window.HotkeyButton.Content as string == name, $"recorder captures {name} (shows '{window.HotkeyButton.Content}')");
        }

        await InputDriver.ClickAsync(Center(window.HotkeyButton));
        recordings++;
        await InputDriver.KeysAsync(InputDriver.Escape);
        check.Expect(window.IsVisible && window.HotkeyButton.Content as string == "Ctrl + ;", "Esc cancels recording and keeps the shortcut and the window");
        await InputDriver.ClickAsync(Center(window.HotkeyButton));
        recordings++;
        check.Expect(host.Suspensions == recordings, "recording a shortcut pauses the global hotkey");
        await InputDriver.KeysAsync(InputDriver.Control, InputDriver.Shift, InputDriver.F9);
        check.Expect(window.HotkeyButton.Content as string == "Ctrl + Shift + F9", $"recorder captures Ctrl + Shift + F9 (shows '{window.HotkeyButton.Content}')");
        await InputDriver.ClickAsync(Center(window.DefaultApp));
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
        check.Expect(applied is { IsDefaultScreenshotApp: false, DefaultAppAsked: true }, "default screenshot app, on from the start, turns off and stays the user's choice");
        check.Expect(applied?.LaunchAtStartup == false, "Start with Windows, on by default, toggles off");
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
            AutoOverlayLook = false,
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
                && restored.TrayClick == defaults.TrayClick && restored.AutoOverlayLook && restored.SaveFolder.Length == 0,
            "Restore defaults puts every option back");
        return check.Result("pages, tray click action, shortcut recorder, toggles, format, tool visibility, font and text style with live preview, Save and Restore defaults.");
    }

    /// <summary>The real app host: the tray logo suits the taskbar, and a tray click opens Settings, with no taskbar button.</summary>
    public static async Task<(bool Passed, string Details)> TrayAsync(string folder)
    {
        var check = new Checklist();
        var store = new SettingsStore(Path.Combine(folder, "tray-test-settings"));
        store.Save(new AppSettings { ShowWelcome = false, ShowNotifications = false, SaveFolder = folder });
        using var host = new AppHost(store); // adds a second tray icon until disposed; the hotkey is not registered

        bool light = TrayIcon.TaskbarIsLight();
        check.Expect(host.Tray.ShowsRedIcon == light, light ? "a light taskbar gets the red logo" : "a dark taskbar gets the white logo");
        host.Tray.ShowIconFor(!light);
        check.Expect(host.Tray.ShowsRedIcon == !light, "the logo swaps when Windows changes between dark and light");
        host.Tray.ShowIconFor(light);
        check.Expect(host.Tray.ShowsRedIcon == light, "and swaps back");

        host.OnTrayClicked();
        await Task.Delay(700);
        var settings = host.SettingsWindow;
        check.Expect(settings is { IsVisible: true }, "clicking the tray icon opens Settings");
        check.Expect(settings is not null && !HasTaskbarButton(settings), "Settings has no taskbar button");
        settings?.Close();
        await Task.Delay(300);

        return check.Result("the tray logo follows the taskbar (white on dark, red on light); a tray click opens Settings, which has no taskbar button.");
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
