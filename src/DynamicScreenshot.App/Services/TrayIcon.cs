using System.Windows;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace DynamicScreenshot.App.Services;

/// <summary>A window the tray menu can bring back (an open editor).</summary>
internal sealed record TrayMenuEntry(string Text, Action Open);

/// <summary>
/// The notification-area icon (the app's only presence outside its windows), its dark context menu and
/// balloon notifications. A left-click raises <see cref="Clicked"/>; the owner decides what it does.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly WinForms.ToolStripMenuItem _captureItem;
    private readonly WinForms.ToolStripSeparator _windowsSeparator = new();
    private readonly List<WinForms.ToolStripItem> _windowItems = [];
    private readonly Func<IReadOnlyList<TrayMenuEntry>> _windowEntries;
    private Action? _balloonAction;

    public TrayIcon(Func<IReadOnlyList<TrayMenuEntry>> windowEntries)
    {
        _windowEntries = windowEntries ?? throw new ArgumentNullException(nameof(windowEntries));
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
        _menu.Items.Add(_windowsSeparator); // open editors are listed after this separator
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        AddItem("Check for updates", (_, _) => UpdateCheckRequested?.Invoke(this, EventArgs.Empty));
        AddItem("Exit", (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));
        _menu.Opening += (_, _) => RefreshWindowItems();
        RefreshWindowItems();

        _icon = new WinForms.NotifyIcon
        {
            Icon = LoadIcon(),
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
    }

    /// <summary>Left-click on the icon.</summary>
    public event EventHandler? Clicked;

    public event EventHandler? CaptureRequested;

    public event EventHandler? SettingsRequested;

    public event EventHandler? OpenFolderRequested;

    public event EventHandler? ExitRequested;

    public event EventHandler? UpdateCheckRequested;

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
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }

    /// <summary>Lists the open editors (the menu is the way back to an editor hidden in the tray).</summary>
    private void RefreshWindowItems()
    {
        foreach (var item in _windowItems)
        {
            _menu.Items.Remove(item);
            item.Dispose();
        }

        _windowItems.Clear();
        var entries = _windowEntries();
        _windowsSeparator.Available = entries.Count > 0;
        int index = _menu.Items.IndexOf(_windowsSeparator) + 1;
        foreach (var entry in entries)
        {
            var item = new WinForms.ToolStripMenuItem(entry.Text, null, (_, _) => entry.Open()) { Padding = new WinForms.Padding(4, 3, 4, 3) };
            _menu.Items.Insert(index++, item);
            _windowItems.Add(item);
        }
    }

    private WinForms.ToolStripMenuItem AddItem(string text, EventHandler onClick)
    {
        var item = new WinForms.ToolStripMenuItem(text, null, onClick) { Padding = new WinForms.Padding(4, 3, 4, 3) };
        _menu.Items.Add(item);
        return item;
    }

    private static Drawing.Icon LoadIcon()
    {
        var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/AppIcon.ico"))
            ?? throw new InvalidOperationException("The app icon resource is missing.");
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
