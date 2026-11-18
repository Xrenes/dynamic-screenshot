using System.Windows;
using System.Windows.Threading;
using DynamicScreenshot.App.Diagnostics;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;

namespace DynamicScreenshot.App;

/// <summary>
/// Entry point. Runs as a single tray instance; launching the exe again (or with <c>--capture</c>)
/// asks the running instance to start a capture. <c>--selftest</c> runs the end-to-end checks and exits.
/// </summary>
public partial class App : Application
{
    private const string InstanceMutexName = @"Local\DynamicScreenshot.Instance.6F1C2D9E";
    private const string CaptureEventName = @"Local\DynamicScreenshot.Capture.6F1C2D9E";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _captureEvent;
    private RegisteredWaitHandle? _captureWait;
    private AppHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterExceptionHandlers();
        Log.PruneOldFiles();
        var arguments = AppArguments.Parse(e.Args);

        if (arguments.FixtureFile is { } areaFile)
        {
            // Test page in its own process, so capture tests scroll "another app".
            var fixture = new ScrollFixtureWindow(horizontal: false);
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
            Shutdown(exitCode);
            return;
        }

        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            SignalRunningInstance();
            _instanceMutex.Dispose();
            _instanceMutex = null;
            Shutdown(0);
            return;
        }

        _captureEvent = new EventWaitHandle(false, EventResetMode.AutoReset, CaptureEventName);
        _host = new AppHost();
        _host.Start(quiet: arguments.Tray);
        _captureWait = ThreadPool.RegisterWaitForSingleObject(
            _captureEvent,
            (_, _) => Dispatcher.InvokeAsync(() => _host?.StartCapture()),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);

        if (arguments.Capture)
        {
            _ = Dispatcher.InvokeAsync(() => _host.StartCapture(), DispatcherPriority.ApplicationIdle);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _captureWait?.Unregister(null);
        _host?.Dispose();
        _captureEvent?.Dispose();
        if (_instanceMutex is not null)
        {
            _instanceMutex.ReleaseMutex();
            _instanceMutex.Dispose();
        }

        Log.Info($"Dynamic Screenshot exited (code {e.ApplicationExitCode}).");
        base.OnExit(e);
    }

    private static void SignalRunningInstance()
    {
        // This process was started by the user, so it may hand foreground rights to the running instance.
        NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
        if (EventWaitHandle.TryOpenExisting(CaptureEventName, out var captureEvent))
        {
            using (captureEvent)
            {
                captureEvent.Set();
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
