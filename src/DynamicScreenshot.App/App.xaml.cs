using System.Windows;
using System.Windows.Threading;
using DynamicScreenshot.App.Diagnostics;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;

namespace DynamicScreenshot.App;

/// <summary>
/// Entry point. Runs as a single instance in the notification area. Launching the exe again opens Settings in the
/// running instance (<c>--capture</c> starts a capture instead). <c>--selftest</c> runs the end-to-end checks and exits.
/// </summary>
public partial class App : Application
{
    private const string InstanceMutexName = @"Local\DynamicScreenshot.Instance.6F1C2D9E";
    private const string CaptureEventName = @"Local\DynamicScreenshot.Capture.6F1C2D9E";
    private const string SettingsEventName = @"Local\DynamicScreenshot.Settings.6F1C2D9E";

    private readonly List<(EventWaitHandle Event, RegisteredWaitHandle Wait)> _signals = [];
    private Mutex? _instanceMutex;
    private AppHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterExceptionHandlers();
        Log.PruneOldFiles();
        var arguments = AppArguments.Parse(e.Args);

        if (arguments.ReleasePrintScreen)
        {
            AppHost.ReleasePrintScreen();
            Shutdown(0);
            return;
        }

        if (arguments.FixtureFile is { } areaFile)
        {
            // Test page in its own process, so capture tests scroll "another app".
            var fixture = new ScrollFixtureWindow(arguments.FixtureHorizontal);
            fixture.Closed += (_, _) => Shutdown(0);
            fixture.ContentRendered += (_, _) =>
            {
                var area = fixture.CaptureArea();
                File.WriteAllText(areaFile, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{area.X},{area.Y},{area.Width},{area.Height}"));
            };
            fixture.Show();
            return;
        }

        if (arguments.SelfTest)
        {
            int exitCode = await SelfTestRunner.RunAsync(arguments);
            // The report is written. Windows' PDF renderer (used only by the self-test to check exported PDFs) can
            // crash some graphics drivers while a process unloads, so end directly with the result.
            Log.Info($"Self-test exiting with code {exitCode}.");
            NativeMethods.TerminateProcess(NativeMethods.GetCurrentProcess(), (uint)exitCode);
            Shutdown(exitCode);
            return;
        }

        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            if (arguments.Capture || !arguments.Tray) // a quiet start (Windows startup) leaves the running app alone
            {
                SignalRunningInstance(arguments.Capture ? CaptureEventName : SettingsEventName);
            }

            _instanceMutex.Dispose();
            _instanceMutex = null;
            Shutdown(0);
            return;
        }

        _host = new AppHost();
        _host.Start(quiet: arguments.Tray);
        ListenForSignal(CaptureEventName, () => _host?.StartCapture());
        ListenForSignal(SettingsEventName, () => _host?.ShowSettings());

        if (arguments.Capture)
        {
            _ = Dispatcher.InvokeAsync(() => _host.StartCapture(), DispatcherPriority.ApplicationIdle);
        }
        else if (arguments.Settings)
        {
            _ = Dispatcher.InvokeAsync(() => _host.ShowSettings(), DispatcherPriority.ApplicationIdle);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        foreach (var (signal, wait) in _signals)
        {
            wait.Unregister(null);
            signal.Dispose();
        }

        _host?.Dispose();
        if (_instanceMutex is not null)
        {
            _instanceMutex.ReleaseMutex();
            _instanceMutex.Dispose();
        }

        Log.Info($"QShot exited (code {e.ApplicationExitCode}).");
        base.OnExit(e);
    }

    /// <summary>Another launch of the exe asks this instance to act, through a named event.</summary>
    private void ListenForSignal(string name, Action action)
    {
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        var wait = ThreadPool.RegisterWaitForSingleObject(
            signal,
            (_, _) => Dispatcher.InvokeAsync(action),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
        _signals.Add((signal, wait));
    }

    private static void SignalRunningInstance(string eventName)
    {
        // This process was started by the user, so it may hand foreground rights to the running instance.
        NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
        if (EventWaitHandle.TryOpenExisting(eventName, out var signal))
        {
            using (signal)
            {
                signal.Set();
            }
        }
    }

    private void RegisterExceptionHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception.", args.Exception);
            args.Handled = true; // keep the tray app alive; the failing action is abandoned
            _host?.Notify("Something went wrong", "That action failed. Details were written to the log.");
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("Unhandled exception.", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task exception.", args.Exception);
            args.SetObserved();
        };
    }
}
