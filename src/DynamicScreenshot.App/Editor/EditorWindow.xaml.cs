using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Editor.Tools;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// The post-capture editor: thin icon-only tool strip on the left (built from Settings), flyout options beside
/// the active tool, zoomable canvas, compact top bar (undo/redo/copy/export/settings). Without a taskbar button
/// (the default) it minimizes to the notification area. Split into partial files: Tools (tool switching,
/// flyouts, text editing, crop), View (zoom, tiles, window placement), Output (copy, export, close prompt, toast).
/// </summary>
internal partial class EditorWindow : Window, IEditorContext, IStepsAsideDuringCapture
{
    private static readonly IReadOnlySet<Guid> NoIds = new HashSet<Guid>();

    private readonly IEditorHost _host;
    private readonly Dictionary<EditorTool, IEditorTool> _tools;
    private readonly FlyoutBuilder _flyouts;
    private History<EditorDocument> _history;
    private AppSettings _appliedSettings;
    private ToolOptions _options;
    private IEditorTool _tool;
    private Guid? _selectedId;
    private WindowState _restoreState = WindowState.Normal;

    internal EditorWindow(PixelBuffer image, IEditorHost host, PixelRect screenArea)
        : this(EditorDocument.Create(image ?? throw new ArgumentNullException(nameof(image))), host, screenArea)
    {
    }

    /// <summary>
    /// Opens a screenshot that may already carry drawings (made on the capture overlay) and carries on with the
    /// overlay's tool options and tool, so the work continues where it was.
    /// </summary>
    internal EditorWindow(EditorDocument document, IEditorHost host, PixelRect screenArea, EditorStart? start = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        _appliedSettings = host.Settings;
        _options = start?.Options ?? ToolOptions.FromSettings(_appliedSettings);
        _history = History<EditorDocument>.Start(document);
        InitializeComponent();

        _flyouts = new FlyoutBuilder(() => _options, options => _options = options, RefreshFlyout);
        _tools = new Dictionary<EditorTool, IEditorTool>
        {
            [EditorTool.Select] = new SelectTool(this),
            [EditorTool.Crop] = new CropTool(this),
            [EditorTool.Pen] = new StrokeTool(this, StrokeKind.Pen),
            [EditorTool.Highlighter] = new StrokeTool(this, StrokeKind.Highlighter),
            [EditorTool.Arrow] = new ArrowTool(this),
            [EditorTool.Shape] = new ShapeTool(this),
            [EditorTool.Text] = new TextTool(this),
            [EditorTool.Step] = new StepTool(this),
            [EditorTool.Stamp] = new StampTool(this),
            [EditorTool.Spotlight] = new SpotlightTool(this),
            [EditorTool.Blur] = new ObscureTool(this, redact: false),
            [EditorTool.Redact] = new ObscureTool(this, redact: true),
            [EditorTool.Eraser] = new EraserTool(this),
        };
        _tool = _tools[StartingTool(start)];

        BuildToolStrip();
        ApplyTaskbarSetting();
        HookCanvasEvents();
        HookWindowEvents();
        ExportSheet.ExportRequested += OnExportRequested;
        ExportSheet.Cancelled += (_, _) => CloseExportPanel();
        PlaceWindow(screenArea, document.Image);
        _host.SettingsChanged += OnHostSettingsChanged;
        Closed += (_, _) => _host.SettingsChanged -= OnHostSettingsChanged;
        Loaded += OnLoaded;
    }

    /// <summary>Raised when the editor hides itself in the notification area instead of minimizing.</summary>
    public event EventHandler? HiddenToTray;

    public EditorDocument Document => _history.Present;

    public ToolOptions Options => _options;

    public double HitTolerance => 6 / EffectiveScale;

    public double HandleRadius => 8 / EffectiveScale;

    /// <summary>True until the screenshot has been saved or copied since the last change.</summary>
    internal bool HasUnsavedWork => !_savedSinceChange;

    public Guid? SelectedId
    {
        get => _selectedId;
        set
        {
            _selectedId = value;
            Surface.SelectedId = value;
        }
    }

    public void Commit(EditorDocument next)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (ReferenceEquals(next, Document))
        {
            return;
        }

        _history = _history.Push(next);
        OnDocumentChanged();
    }

    public void ShowPreview(Annotation? preview, IReadOnlySet<Guid>? hidden = null)
    {
        Surface.Preview = preview;
        Surface.Hidden = hidden ?? NoIds;
    }

    public void SetCursor(Cursor cursor) => Surface.Cursor = cursor;

    public void SwitchTool(EditorTool tool) => ActivateTool(tool, showFlyout: false);

    /// <summary>Brings the editor back from the notification area (or from behind other windows).</summary>
    public void ShowFromTray()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = _restoreState;
        }

        if (!IsVisible)
        {
            Show();
        }

        this.BringToFront();
    }

    /// <summary>Closes without the unsaved-changes prompt (the user already confirmed, e.g. when exiting).</summary>
    internal void DiscardAndClose()
    {
        _closeConfirmed = true;
        Close();
    }

    /// <summary>The overlay's tool, unless it is hidden in Settings (then Select, which can't be hidden).</summary>
    private EditorTool StartingTool(EditorStart? start) =>
        start is { Tool: var tool } && tool != EditorTool.Crop && (tool == EditorTool.Select || !_appliedSettings.HiddenTools.Contains(tool))
            ? tool
            : EditorTool.Select;

    private void HideToTray()
    {
        CommitTextEditing();
        CloseFlyout();
        Hide();
        HiddenToTray?.Invoke(this, EventArgs.Empty);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _dpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        try
        {
            if (IsLargeImage(Document.Image))
            {
                // Long scrolling captures take a moment to show; keep the window alive with a loading card.
                await RunBusyAsync("Opening the screenshot…", async busy =>
                {
                    await BuildTilesAsync(Document.Image, Stage(busy, $"{Document.Width:N0} × {Document.Height:N0} px"));
                    return true;
                });
            }
        }
        catch (Exception ex) when (ex is OutOfMemoryException or InvalidOperationException or ArgumentException)
        {
            Log.Error("Could not prepare the screenshot for display.", ex);
        }

        OnDocumentChanged();
        _savedSinceChange = false;
        Surface.Cursor = _tool.Cursor;
        ApplyInitialZoom();
    }

    private void OnDocumentChanged()
    {
        var document = Document;
        RebuildTilesIfNeeded(document.Image);
        Surface.Document = document;
        if (_selectedId is { } id && document.Find(id) is null)
        {
            SelectedId = null;
        }

        UndoButton.IsEnabled = _history.CanUndo;
        RedoButton.IsEnabled = _history.CanRedo;
        _savedSinceChange = false;
        int count = document.Annotations.Count;
        ImageInfo.Text = $"{document.Width:N0} × {document.Height:N0} px" + (count > 0 ? $"   ·   {count} annotation{(count == 1 ? string.Empty : "s")}" : string.Empty);
        TitleDetail.Text = $"{document.Width:N0} × {document.Height:N0}";
    }

    /// <summary>Applies changed settings live: toolbar, default style and taskbar visibility.</summary>
    private void OnHostSettingsChanged(object? sender, AppSettings settings)
    {
        var previous = _appliedSettings;
        _appliedSettings = settings;
        _options = _options.WithChangedDefaults(previous, settings);
        if (previous.HiddenTools != settings.HiddenTools)
        {
            if (settings.HiddenTools.Contains(_tool.Kind))
            {
                ActivateTool(EditorTool.Select, showFlyout: false);
            }

            CloseFlyout();
            BuildToolStrip();
        }

        ApplyTaskbarSetting();
    }

    private void ApplyTaskbarSetting()
    {
        ShowInTaskbar = _appliedSettings.ShowEditorInTaskbar;
        MinimizeButton.ToolTip = ShowInTaskbar ? "Minimize" : "Minimize to the notification area";
        if (!ShowInTaskbar && WindowState == WindowState.Minimized && IsVisible)
        {
            HideToTray(); // it lost its taskbar button while minimized: keep it reachable from the tray
        }
    }

    private void Undo()
    {
        CommitTextEditing();
        if (_history.CanUndo)
        {
            _history = _history.Undo();
            OnDocumentChanged();
        }
    }

    private void Redo()
    {
        CommitTextEditing();
        if (_history.CanRedo)
        {
            _history = _history.Redo();
            OnDocumentChanged();
        }
    }

    private void HookWindowEvents()
    {
        PreviewKeyDown += OnWindowKeyDown;
        PreviewMouseDown += OnWindowPreviewMouseDown;
        Deactivated += (_, _) => CloseFlyout();
        LocationChanged += (_, _) => CloseFlyout();
        SizeChanged += (_, _) => CloseFlyout();
        StateChanged += (_, _) => OnWindowStateChanged();
    }

    private void OnWindowStateChanged()
    {
        if (WindowState == WindowState.Minimized)
        {
            if (!ShowInTaskbar)
            {
                // Without a taskbar button a minimized window would be a stub above the taskbar (Win+Down, Win+M).
                HideToTray();
            }

            return;
        }

        _restoreState = WindowState;
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeIcon.Data = (Geometry)FindResource(maximized ? "Icon.Restore" : "Icon.Maximize");
        Frame.Margin = maximized ? new Thickness(7) : new Thickness(0); // WindowChrome overhangs the screen when maximized
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (IsBusy)
        {
            e.Handled = true; // a save, copy or text read is running behind the loading card
            return;
        }

        if (_textEditor is not null && _textEditor.IsKeyboardFocusWithin)
        {
            return;
        }

        if (ExportOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                CloseExportPanel();
                e.Handled = true;
            }

            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if (modifiers == ModifierKeys.Control)
        {
            e.Handled = HandleControlShortcut(key);
            return;
        }

        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key is Key.Z or Key.C)
        {
            if (key == Key.Z)
            {
                Redo();
            }
            else
            {
                _ = CopyTextAsync();
            }

            e.Handled = true;
            return;
        }

        if (key == Key.Escape && Flyout.IsOpen)
        {
            CloseFlyout();
            e.Handled = true;
            return;
        }

        if (key == Key.Escape && _textGrab)
        {
            SetTextGrab(false);
            e.Handled = true;
            return;
        }

        if (_tool.OnKeyDown(e))
        {
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.None && ToolCatalog.ForKey(key, _appliedSettings.HiddenTools) is { } tool)
        {
            ActivateTool(tool, showFlyout: false);
            e.Handled = true;
        }
        else if (key == Key.Escape && _tool.Kind != EditorTool.Select)
        {
            ActivateTool(EditorTool.Select, showFlyout: false);
            e.Handled = true;
        }
    }

    private bool HandleControlShortcut(Key key)
    {
        switch (key)
        {
            case Key.Z:
                Undo();
                return true;
            case Key.Y:
                Redo();
                return true;
            case Key.C:
                _ = CopyToClipboardAsync();
                return true;
            case Key.S:
                OpenExportPanel();
                return true;
            case Key.OemPlus or Key.Add:
                ZoomBy(1.25);
                return true;
            case Key.OemMinus or Key.Subtract:
                ZoomBy(0.8);
                return true;
            case Key.D0 or Key.NumPad0:
                FitPage();
                return true;
            case Key.D1 or Key.NumPad1:
                FitWidth();
                return true;
            default:
                return false;
        }
    }

    private void OnUndo(object sender, RoutedEventArgs e) => Undo();

    private void OnRedo(object sender, RoutedEventArgs e) => Redo();

    private void OnNewCapture(object sender, RoutedEventArgs e) => _host.StartCapture();

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        CommitTextEditing();
        CloseFlyout();
        _host.OpenSettings();
    }

    private void OnMinimize(object sender, RoutedEventArgs e)
    {
        if (ShowInTaskbar)
        {
            WindowState = WindowState.Minimized;
        }
        else
        {
            HideToTray();
        }
    }

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
