using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace DynamicScreenshot.App.Services;

/// <summary>
/// The notification-area icon (the app's only presence outside its windows), its dark context menu and
/// balloon notifications. A left-click raises <see cref="Clicked"/>; the owner decides what it does.
/// The icon follows the taskbar: the white logo on a dark taskbar, the red one on a light taskbar,
/// and it swaps by itself when Windows changes between dark and light mode.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private readonly WinForms.NotifyIcon _icon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly WinForms.ToolStripMenuItem _captureItem;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private Action? _balloonAction;
    private bool _disposed;

    public TrayIcon()
    {
        var font = new Drawing.Font("Segoe UI", 9.5f);
        _menu = new WinForms.ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            ShowImageMargin = false,
            Font = font,
            BackColor = DarkMenuRenderer.Background,
            ForeColor = DarkMenuRenderer.Text,
            Padding = new WinForms.Padding(2, 4, 2, 4),
        };

        _captureItem = AddItem("Capture area", (_, _) => CaptureRequested?.Invoke(this, EventArgs.Empty));
        _captureItem.Font = new Drawing.Font(font, Drawing.FontStyle.Bold);
        AddItem("Settings…", (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty));
        AddItem("Open screenshots folder", (_, _) => OpenFolderRequested?.Invoke(this, EventArgs.Empty));
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        AddItem("Check for updates", (_, _) => UpdateCheckRequested?.Invoke(this, EventArgs.Empty));
        AddItem("Exit", (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        ShowsRedIcon = TaskbarIsLight();
        _icon = new WinForms.NotifyIcon
        {
            Icon = LoadIcon(ShowsRedIcon),
            Text = AppPaths.ProductName,
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
            {
                Clicked?.Invoke(this, EventArgs.Empty);
            }
        };
        _icon.BalloonTipClicked += (_, _) =>
        {
            var action = _balloonAction;
            _balloonAction = null;
            action?.Invoke();
        };
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged; // Windows broadcasts this when dark/light mode changes
    }

    /// <summary>Left-click on the icon.</summary>
    public event EventHandler? Clicked;

    public event EventHandler? CaptureRequested;

    public event EventHandler? SettingsRequested;

    public event EventHandler? OpenFolderRequested;

    public event EventHandler? ExitRequested;

    public event EventHandler? UpdateCheckRequested;

    /// <summary>True while the red logo shows (the taskbar is light); false for the white logo on a dark taskbar.</summary>
    internal bool ShowsRedIcon { get; private set; }

    /// <summary>True when Windows mode is Light, so the taskbar is light. Missing value: the taskbar is dark, as on older Windows.</summary>
    internal static bool TaskbarIsLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>Shows the logo that stands out on this taskbar: red on a light one, white on a dark one.</summary>
    internal void ShowIconFor(bool lightTaskbar)
    {
        if (_disposed || lightTaskbar == ShowsRedIcon)
        {
            return;
        }

        var previous = _icon.Icon;
        _icon.Icon = LoadIcon(lightTaskbar);
        previous?.Dispose();
        ShowsRedIcon = lightTaskbar;
        Log.Info(lightTaskbar ? "The taskbar is light: the tray shows the red logo." : "The taskbar is dark: the tray shows the white logo.");
    }

    public void SetHotkeyText(string? hotkey)
    {
        _captureItem.ShortcutKeyDisplayString = hotkey ?? "no shortcut";
        _icon.Text = hotkey is null ? AppPaths.ProductName : $"{AppPaths.ProductName} — {hotkey}";
    }

    public void Notify(string title, string message, bool isWarning = false, Action? onClick = null)
    {
        _balloonAction = onClick;
        _icon.ShowBalloonTip(4000, title, message, isWarning ? WinForms.ToolTipIcon.Warning : WinForms.ToolTipIcon.Info);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _icon.Visible = false;
        _icon.Icon?.Dispose();
        _icon.Dispose();
        _menu.Dispose();
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        // Any setting change can mean a new mode; reading one registry value is cheap, and nothing changes if the mode did not.
        _dispatcher.BeginInvoke(() => ShowIconFor(TaskbarIsLight()));
    }

    private WinForms.ToolStripMenuItem AddItem(string text, EventHandler onClick)
    {
        var item = new WinForms.ToolStripMenuItem(text, null, onClick) { Padding = new WinForms.Padding(4, 3, 4, 3) };
        _menu.Items.Add(item);
        return item;
    }

    private static Drawing.Icon LoadIcon(bool red)
    {
        var name = red ? "TrayRed.ico" : "TrayWhite.ico";
        var resource = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/{name}"))
            ?? throw new InvalidOperationException($"The tray icon resource {name} is missing.");
        using var stream = resource.Stream;
        return new Drawing.Icon(stream, WinForms.SystemInformation.SmallIconSize);
    }

    private sealed class DarkMenuRenderer : WinForms.ToolStripProfessionalRenderer
    {
        public static readonly Drawing.Color Background = Drawing.Color.FromArgb(27, 29, 36);
        public static readonly Drawing.Color Text = Drawing.Color.FromArgb(236, 238, 243);

        public DarkMenuRenderer()
            : base(new DarkColors())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(WinForms.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Text : Drawing.Color.Gray;
            base.OnRenderItemText(e);
        }

        private sealed class DarkColors : WinForms.ProfessionalColorTable
        {
            private static readonly Drawing.Color Hover = Drawing.Color.FromArgb(44, 49, 61);
            private static readonly Drawing.Color Border = Drawing.Color.FromArgb(48, 52, 64);

            public override Drawing.Color ToolStripDropDownBackground => Background;

            public override Drawing.Color ImageMarginGradientBegin => Background;

            public override Drawing.Color ImageMarginGradientMiddle => Background;

            public override Drawing.Color ImageMarginGradientEnd => Background;

            public override Drawing.Color MenuBorder => Border;

            public override Drawing.Color MenuItemBorder => Hover;

            public override Drawing.Color MenuItemSelected => Hover;

            public override Drawing.Color MenuItemSelectedGradientBegin => Hover;

            public override Drawing.Color MenuItemSelectedGradientEnd => Hover;

            public override Drawing.Color MenuItemPressedGradientBegin => Hover;

            public override Drawing.Color MenuItemPressedGradientEnd => Hover;

            public override Drawing.Color SeparatorDark => Border;

            public override Drawing.Color SeparatorLight => Background;
        }
    }
}
