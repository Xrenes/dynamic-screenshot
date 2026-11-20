namespace DynamicScreenshot.App;

/// <summary>
/// Command line: <c>--capture</c> starts a capture (also when already running), <c>--settings</c> opens Settings
/// (launching the app again while it runs does the same), <c>--tray</c> starts quietly,
/// <c>--selftest [--report &lt;folder&gt;] [--browser] [--ui]</c> runs the built-in end-to-end tests and exits
/// (<c>--ui</c> adds tests that drive the real windows with mouse and keyboard input),
/// <c>--fixture &lt;file&gt;</c> shows the scrolling test page (used by the UI tests as "another app").
/// </summary>
internal sealed record AppArguments(bool Capture, bool Settings, bool Tray, bool SelfTest, bool IncludeBrowser, bool UiTests, string? ReportFolder, string? FixtureFile)
{
    public static AppArguments Parse(IReadOnlyList<string> args)
    {
        bool capture = false, settings = false, tray = false, selfTest = false, browser = false, ui = false;
        string? report = null, fixture = null;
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
                case "--report" when i + 1 < args.Count:
                    report = args[++i];
                    break;
                case "--fixture" when i + 1 < args.Count:
                    fixture = args[++i];
                    break;
            }
        }

        return new AppArguments(capture, settings, tray, selfTest, browser, ui, report, fixture);
    }
}
