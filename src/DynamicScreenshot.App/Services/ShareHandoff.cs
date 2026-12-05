using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Streams;

namespace DynamicScreenshot.App.Services;

/// <summary>
/// Hands a saved screenshot to an installed app's own share flow, so it arrives attached: the Windows share panel
/// (WhatsApp, Teams, Messenger, Mail and other share targets), Telegram's "send file" command, or a new email with the
/// file attached (Simple MAPI). Websites can't be handed a file; those are opened for pasting instead.
/// </summary>
internal static class ShareHandoff
{
    private static readonly TimeSpan HelperLifetime = TimeSpan.FromMinutes(3);

    /// <summary>Opens the Windows share panel with the file attached. Must run on the UI thread.</summary>
    public static async Task<bool> ShowShareSheetAsync(string filePath, string title)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(filePath);
            var helper = CreateHelperWindow();
            var hwnd = new WindowInteropHelper(helper).Handle;
            var manager = DataTransferManagerInterop.GetForWindow(hwnd);
            manager.DataRequested += (_, e) =>
            {
                var data = e.Request.Data;
                data.Properties.Title = title;
                data.Properties.Description = Path.GetFileName(filePath);
                data.SetStorageItems([file]);
                data.SetBitmap(RandomAccessStreamReference.CreateFromFile(file));
            };
            DataTransferManagerInterop.ShowShareUIForWindow(hwnd);

            // The panel is anchored to the helper; it goes away by itself a little later.
            var timer = new DispatcherTimer { Interval = HelperLifetime };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                helper.Close();
            };
            timer.Start();
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or FileNotFoundException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Warn("The Windows share panel couldn't be opened.", ex);
            return false;
        }
    }

    /// <summary>Telegram Desktop's own share dialog with the file attached (its -sendpath command).</summary>
    public static bool SendWithTelegram(string filePath)
    {
        if (ExecutableFor("tg") is not { } exe)
        {
            return false;
        }

        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            start.ArgumentList.Add("-sendpath");
            start.ArgumentList.Add(filePath);
            Process.Start(start)?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warn("Telegram couldn't be started to send the file.", ex);
            return false;
        }
    }

    /// <summary>A new email in the default mail app with the file attached (Simple MAPI). Runs on its own thread.</summary>
    public static Task<bool> EmailAsync(string filePath)
    {
        var done = new TaskCompletionSource<bool>();
        var thread = new Thread(() =>
        {
            try
            {
                done.TrySetResult(SendMail(filePath));
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or COMException or SEHException)
            {
                Log.Warn("No mail app took the attachment.", ex);
                done.TrySetResult(false);
            }
        })
        {
            IsBackground = true,
            Name = "Share by email",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        // MAPI returns only once the email is sent or closed; a quick failure means no mail app took it.
        return Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(4))).ContinueWith(t => t.Result != done.Task || done.Task.Result, TaskScheduler.Default);
    }

    /// <summary>The program registered for a link scheme ("tg"), when it is a plain executable.</summary>
    private static string? ExecutableFor(string scheme)
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey($@"{scheme}\shell\open\command");
            if (key?.GetValue(null) is not string command || string.IsNullOrWhiteSpace(command))
            {
                return null;
            }

            string exe = command.TrimStart().StartsWith('"')
                ? command.TrimStart()[1..].Split('"')[0]
                : command.Split(' ')[0];
            return exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe) ? exe : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>A tiny transparent window at the screen's center for the share panel to belong to.</summary>
    private static Window CreateHelperWindow()
    {
        var area = SystemParameters.WorkArea;
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Topmost = true,
            Width = 1,
            Height = 1,
            Left = area.Left + (area.Width / 2),
            Top = area.Top + (area.Height / 2),
            Title = "Share screenshot",
        };
        window.Show();
        window.Activate();
        return window;
    }

    // ---- Simple MAPI ----

    private const int MapiLogonUi = 0x1;
    private const int MapiDialog = 0x8;
    private const int SuccessSuccess = 0;
    private const int MapiUserAbort = 1;

    private static bool SendMail(string filePath)
    {
        var file = new MapiFileDesc { Position = -1, PathName = filePath, FileName = Path.GetFileName(filePath) };
        int size = Marshal.SizeOf<MapiFileDesc>();
        IntPtr files = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(file, files, false);
            var message = new MapiMessage { Subject = "Screenshot", FileCount = 1, Files = files };
            int result = MAPISendMail(IntPtr.Zero, IntPtr.Zero, message, MapiLogonUi | MapiDialog, 0);
            if (result is not (SuccessSuccess or MapiUserAbort))
            {
                Log.Warn($"The mail app didn't take the attachment (MAPI error {result}).");
            }

            return result is SuccessSuccess or MapiUserAbort;
        }
        finally
        {
            Marshal.DestroyStructure<MapiFileDesc>(files);
            Marshal.FreeHGlobal(files);
        }
    }

    [DllImport("MAPI32.DLL", CharSet = CharSet.Ansi)]
    private static extern int MAPISendMail(IntPtr session, IntPtr uiParam, MapiMessage message, int flags, int reserved);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private sealed class MapiMessage
    {
        public int Reserved;
        public string? Subject;
        public string? NoteText;
        public string? MessageType;
        public string? DateReceived;
        public string? ConversationId;
        public int Flags;
        public IntPtr Originator;
        public int RecipientCount;
        public IntPtr Recipients;
        public int FileCount;
        public IntPtr Files;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct MapiFileDesc
    {
        public int Reserved;
        public int Flags;
        public int Position;
        public string? PathName;
        public string? FileName;
        public IntPtr FileType;
    }
}
