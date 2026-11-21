using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// Opens a long marker page in Microsoft Edge (isolated temporary profile), scroll-captures its page area
/// with the real engine, verifies every row, then closes Edge and removes the profile.
/// </summary>
internal static class BrowserFixture
{
    private const string WindowTitle = "DS Fixture";

    private const string Page = """
        <!doctype html><html><head><meta charset="utf-8"><title>DS Fixture</title>
        <style>
        html,body{margin:0;background:#fff;font:15px "Segoe UI",sans-serif}
        header{position:sticky;top:0;height:56px;background:rgb(34,85,153);color:#fff;font-size:20px;line-height:56px;padding-left:16px;z-index:2}
        .row{position:relative;height:48px}
        .m{position:absolute;left:12px;top:0;width:40px;height:40px}
        .t{position:absolute;left:64px;top:6px;white-space:nowrap}
        .b{position:absolute;left:64px;bottom:10px;height:6px}
        </style></head><body><header>Sticky header — Dynamic Screenshot browser test</header><div id="rows"></div>
        <script>
        const words=['alpha','bravo','charlie','delta','echo','foxtrot','golf','hotel','india','juliet'];
        const rows=document.getElementById('rows');
        for(let i=0;i<150;i++){
          let s='';for(let k=0;k<6;k++)s+=words[(i*7+k*3)%10]+' ';
          const r=document.createElement('div');r.className='row';
          r.innerHTML=`<div class="m" style="background:rgb(48,${i},192)"></div><div class="t">Row ${String(i).padStart(3,'0')} — ${s}</div>`+
            `<div class="b" style="width:${40+(i*37)%300}px;background:rgb(${(i*53)%256},${120+(i*7)%100},200)"></div>`;
          rows.appendChild(r);
        }
        </script></body></html>
        """;

    /// <summary>
    /// The same page, captured the way a user does it: through the real capture overlay. The test gets the page area
    /// and the Edge window (to bring it back to the front between captures).
    /// </summary>
    public static async Task<(bool Passed, string Details)> RunThroughOverlayAsync(string folder, string profileName, Func<PixelRect, IntPtr, Task<(bool Passed, string Details)>> captureThroughOverlay)
    {
        string? edge = FindEdge();
        if (edge is null)
        {
            return (false, "Microsoft Edge is not installed.");
        }

        string page = Path.Combine(folder, "fixture.html");
        string profile = Path.Combine(folder, profileName);
        await File.WriteAllTextAsync(page, Page);
        using var process = StartEdge(edge, profile, page);
        try
        {
            var window = await WaitForWindowAsync(WindowTitle, TimeSpan.FromSeconds(30));
            if (window == IntPtr.Zero)
            {
                return (false, "The Edge window did not appear within 30 seconds.");
            }

            await Task.Delay(2500); // let Edge finish setting up its window and load the page
            await BringToFrontAsync(window); // always on top, so the capture sees this page, never the user's windows
            if (!await WaitForPageAsync(window))
            {
                return (false, "The test page was not drawn within 15 seconds.");
            }

            var bounds = WindowLocator.GetVisibleBounds(window);
            return await captureThroughOverlay(PageArea(bounds), window);
        }
        finally
        {
            Close(process, profile);
        }
    }

    /// <summary>
    /// Puts the test window above every other window (so screen captures see it, never the user's own windows)
    /// and gives it the keyboard focus. Returns false when Windows refused the focus.
    /// </summary>
    internal static async Task<bool> BringToFrontAsync(IntPtr window)
    {
        NativeMethods.SetWindowPos(window, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE);
        uint foregroundThread = NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out _);
        uint thisThread = NativeMethods.GetCurrentThreadId();
        bool attached = foregroundThread != 0 && foregroundThread != thisThread && NativeMethods.AttachThreadInput(thisThread, foregroundThread, true);
        try
        {
            NativeMethods.BringWindowToTop(window);
            NativeMethods.SetForegroundWindow(window);
        }
        finally
        {
            if (attached)
            {
                NativeMethods.AttachThreadInput(thisThread, foregroundThread, false);
            }
        }

        await Task.Delay(400);
        return NativeMethods.GetForegroundWindow() == window;
    }

    private static Process StartEdge(string edge, string profile, string page)
    {
        var start = new ProcessStartInfo(edge) { UseShellExecute = false };
        foreach (var argument in new[]
                 {
                     $"--user-data-dir={profile}", "--inprivate", "--no-first-run", "--no-default-browser-check",
                     "--disable-extensions", "--disable-sync", "--new-window", "--window-position=40,40",
                     "--window-size=1000,820", new Uri(page).AbsoluteUri,
                 })
        {
            start.ArgumentList.Add(argument);
        }

        return Process.Start(start) ?? throw new InvalidOperationException("Edge did not start.");
    }

    public static async Task<(bool Passed, string Details)> RunAsync(string folder)
    {
        string? edge = FindEdge();
        if (edge is null)
        {
            return (false, "Microsoft Edge is not installed.");
        }

        string page = Path.Combine(folder, "fixture.html");
        string profile = Path.Combine(folder, "edge-profile");
        await File.WriteAllTextAsync(page, Page);

        var start = new ProcessStartInfo(edge) { UseShellExecute = false };
        foreach (var argument in new[]
                 {
                     $"--user-data-dir={profile}", "--inprivate", "--no-first-run", "--no-default-browser-check",
                     "--disable-extensions", "--disable-sync",
                     "--new-window", "--window-position=40,40", "--window-size=1000,820", new Uri(page).AbsoluteUri,
                 })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Edge did not start.");
        try
        {
            var window = await WaitForWindowAsync(WindowTitle, TimeSpan.FromSeconds(30));
            if (window == IntPtr.Zero)
            {
                return (false, "The Edge window did not appear within 30 seconds.");
            }

            await Task.Delay(2500); // let Edge finish setting up its window and load the page
            await BringToFrontAsync(window); // always on top, so the capture sees this page, never the user's windows
            if (!await WaitForPageAsync(window))
            {
                return (false, "The test page was not drawn within 15 seconds.");
            }

            var bounds = WindowLocator.GetVisibleBounds(window);
            var content = WindowLocator.Snapshot()
                .CandidatesAt(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2))
                .FirstOrDefault(c => !c.IsTopLevel && c.Root == window);
            PixelRect area;
            IntPtr target;
            string how;
            if (content is not null)
            {
                area = content.Bounds;
                target = content.Handle;
                how = $"page panel {WindowLocator.GetClassName(content.Handle)}";
            }
            else
            {
                area = PageArea(bounds);
                target = window;
                how = "estimated page area (no page panel found)";
            }

            var (image, status, frames) = await SelfTestRunner.RunEngineAsync(area, StitchAxis.Vertical, target, window, ScrollDirection.Down);
            if (image is null)
            {
                return (false, $"No image was produced (engine status: {status}).");
            }

            string file = Path.Combine(folder, "browser-edge.png");
            ExportService.Export(image, new ExportRequest(file, ExportFormat.Png, 90, new PdfExportOptions(), 1));
            var monitor = Monitors.FromPoint(Monitors.GetAll(), area.X + (area.Width / 2), area.Y + (area.Height / 2));
            var (passed, details) = ScrollFixtureWindow.VerifyVertical(image, monitor.Scale, checkHeader: content is not null);
            return (passed, $"{details} Captured the {how}: {image.Width}×{image.Height} px from {area.Width}×{area.Height}, {frames} frames, end state: {status}. Saved {Path.GetFileName(file)}.");
        }
        finally
        {
            Close(process, profile);
        }
    }

    /// <summary>The page part of the Edge window (below the tabs and address bar).</summary>
    private static PixelRect PageArea(PixelRect window) => PixelRect.FromEdges(window.X + 8, window.Y + 130, window.Right - 8, window.Bottom - 8);

    /// <summary>
    /// Waits until the page is really drawn: Edge may show its window (with the page title) a while before it paints
    /// the page, and a capture of that blank window can't be checked. The page's row markers on screen prove it.
    /// </summary>
    private static async Task<bool> WaitForPageAsync(IntPtr window)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            var area = PageArea(WindowLocator.GetVisibleBounds(window));
            if (area.Width > 0 && area.Height > 0 && ShowsMarkers(ScreenCapture.Capture(area)))
            {
                await Task.Delay(400); // let it settle
                return true;
            }

            await Task.Delay(250);
        }

        var bounds = WindowLocator.GetVisibleBounds(window);
        var last = PageArea(bounds);
        string samples = last.Width > 0 && last.Height > 0
            ? string.Join(" ", Enumerable.Range(0, 8).Select(i => ScreenCapture.Capture(last).GetPixel(30, Math.Min(last.Height - 1, i * 60)).ToString("X6", CultureInfo.InvariantCulture)))
            : "(no area)";
        Log.Warn($"Test page not drawn: window 0x{window:X} visible={NativeMethods.IsWindowVisible(window)} '{WindowLocator.GetTitle(window)}' {WindowLocator.GetClassName(window)} at {bounds}; column samples {samples}.");
        return false;
    }

    private static bool ShowsMarkers(PixelBuffer image)
    {
        for (int y = 0; y < image.Height; y += 4)
        {
            for (int x = 0; x < Math.Min(image.Width, 120); x += 2)
            {
                if (ScrollFixtureWindow.TryDecodeMarker(image.GetPixel(x, y), out _))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string? FindEdge() => new[]
    {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe"),
    }.FirstOrDefault(File.Exists);

    private static async Task<IntPtr> WaitForWindowAsync(string titleFragment, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            IntPtr found = IntPtr.Zero;
            NativeMethods.EnumWindows(
                (hwnd, _) =>
                {
                    if (NativeMethods.IsWindowVisible(hwnd) && WindowLocator.GetTitle(hwnd).Contains(titleFragment, StringComparison.Ordinal))
                    {
                        found = hwnd;
                        return false;
                    }

                    return true;
                },
                IntPtr.Zero);
            if (found != IntPtr.Zero)
            {
                return found;
            }

            await Task.Delay(250);
        }

        return IntPtr.Zero;
    }

    private static void Close(Process process, string profile)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            Log.Warn("Could not close the test Edge window.", ex);
        }

        try
        {
            Thread.Sleep(500);
            Directory.Delete(profile, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not remove the temporary Edge profile {profile}.", ex);
        }
    }
}
