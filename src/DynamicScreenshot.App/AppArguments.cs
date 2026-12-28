namespace DynamicScreenshot.App;

/// <summary>
/// Command line: <c>--capture</c> starts a capture (also when already running), <c>--settings</c> opens Settings
/// (launching the app again while it runs does the same), <c>--tray</c> starts quietly,
/// <c>--selftest [--report &lt;folder&gt;] [--browser] [--ui]</c> runs the built-in end-to-end tests and exits
/// (<c>--ui</c> adds tests that drive the real windows with mouse and keyboard input; <c>--selftest --pictures</c>
/// instead makes the landing page's pictures of QShot on the QRARG website),
/// <c>--fixture &lt;file&gt;</c> / <c>--fixture-horizontal &lt;file&gt;</c> show the scrolling test page (used by the
/// UI tests as "another app"), <c>--release-printscreen</c> gives Print Screen back to Windows and exits (uninstalling).
/// </summary>
internal sealed record AppArguments(bool Capture, bool Settings, bool Tray, bool SelfTest, bool IncludeBrowser, bool UiTests, string? ReportFolder, string? FixtureFile, bool FixtureHorizontal = false, string? Only = null, bool ReleasePrintScreen = false, bool WebsitePictures = false)
{
    public static AppArguments Parse(IReadOnlyList<string> args)
    {
        bool capture = false, settings = false, tray = false, selfTest = false, browser = false, ui = false, horizontal = false, release = false, pictures = false;
        string? report = null, fixture = null, only = null;
        for (int i = 0; i < args.Count; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--capture":
                    capture = true;
                    break;
                case "--settings":
                    settings = true;
                    break;
                case "--release-printscreen":
                    release = true;
                    break;
                case "--tray":
                    tray = true;
                    break;
                case "--selftest":
                    selfTest = true;
                    break;
                case "--browser":
                    browser = true;
                    break;
                case "--ui":
                    ui = true;
                    break;
                case "--pictures":
                    pictures = true;
                    break;
                case "--report" when i + 1 < args.Count:
                    report = args[++i];
                    break;
                case "--fixture" when i + 1 < args.Count:
                    fixture = args[++i];
                    break;
                case "--fixture-horizontal" when i + 1 < args.Count:
                    fixture = args[++i];
                    horizontal = true;
                    break;
                case "--only" when i + 1 < args.Count:
                    only = args[++i];
                    break;
            }
        }

        return new AppArguments(capture, settings, tray, selfTest, browser, ui, report, fixture, horizontal, only, release, pictures);
    }
}
