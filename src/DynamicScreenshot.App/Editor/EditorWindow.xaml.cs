using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DynamicScreenshot.App.Editor.Tools;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// The post-capture editor: thin icon-only tool strip on the left, flyout options beside the active tool,
/// zoomable canvas, compact top bar (undo/redo/copy/export). Split into partial files:
/// Tools (tool switching, flyouts, text editing, crop), View (zoom, tiles, window placement),
/// Output (copy, export, close prompt, toast).
/// </summary>
internal partial class EditorWindow : Window, IEditorContext
{
    private static readonly IReadOnlySet<Guid> NoIds = new HashSet<Guid>();

    private readonly IEditorHost _host;
    private readonly Dictionary<EditorTool, IEditorTool> _tools;
    private readonly FlyoutBuilder _flyouts;
    private History<EditorDocument> _history;
    private ToolOptions _options = new();
    private IEditorTool _tool;
    private Guid? _selectedId;

    internal EditorWindow(PixelBuffer image, IEditorHost host, PixelRect screenArea)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        _history = History<EditorDocument>.Start(EditorDocument.Create(image));
        InitializeComponent();

        _flyouts = new FlyoutBuilder(() => _options, options => _options = options);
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
            [EditorTool.Blur] = new ObscureTool(this, redact: false),
            [EditorTool.Redact] = new ObscureTool(this, redact: true),
            [EditorTool.Eraser] = new EraserTool(this),
        };
        _tool = _tools[EditorTool.Select];

        HookCanvasEvents();
        HookWindowEvents();
        ExportSheet.ExportRequested += OnExportRequested;
        ExportSheet.Cancelled += (_, _) => CloseExportPanel();
        PlaceWindow(screenArea, image);
        Loaded += OnLoaded;
    }

    public EditorDocument Document => _history.Present;

    public ToolOptions Options => _options;

    public double HitTolerance => 6 / EffectiveScale;

    public double HandleRadius => 8 / EffectiveScale;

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

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _dpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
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
        StateChanged += (_, _) =>
        {
            bool maximized = WindowState == WindowState.Maximized;
            MaximizeIcon.Data = (Geometry)FindResource(maximized ? "Icon.Restore" : "Icon.Maximize");
            Frame.Margin = maximized ? new Thickness(7) : new Thickness(0); // WindowChrome overhangs the screen when maximized
        };
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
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

        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.Z)
        {
            Redo();
            e.Handled = true;
            return;
        }

        if (key == Key.Escape && Flyout.IsOpen)
        {
            CloseFlyout();
            e.Handled = true;
            return;
        }

        if (_tool.OnKeyDown(e))
        {
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.None && ToolForKey(key) is { } tool)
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
                CopyToClipboard();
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

    private static EditorTool? ToolForKey(Key key) => key switch
    {
        Key.V => EditorTool.Select,
        Key.C => EditorTool.Crop,
        Key.P => EditorTool.Pen,
        Key.H => EditorTool.Highlighter,
        Key.A => EditorTool.Arrow,
        Key.R => EditorTool.Shape,
        Key.T => EditorTool.Text,
        Key.N => EditorTool.Step,
        Key.B => EditorTool.Blur,
        Key.D => EditorTool.Redact,
        Key.E => EditorTool.Eraser,
        _ => null,
    };

    private void OnUndo(object sender, RoutedEventArgs e) => Undo();

    private void OnRedo(object sender, RoutedEventArgs e) => Redo();

    private void OnNewCapture(object sender, RoutedEventArgs e) => _host.StartCapture();

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
