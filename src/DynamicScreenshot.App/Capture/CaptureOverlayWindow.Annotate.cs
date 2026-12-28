using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DynamicScreenshot.App.Controls;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Editor.Tools;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Drawing on the selected area, the Lightshot way: a click on the tool bar picks a tool (click it again, press Esc
/// or right-click to put it down and adjust the area again), presses inside the area draw, the color button sets the
/// color and size, the mouse wheel sizes the tool live, and Ctrl + Z undoes. The editor's own tools do the drawing, so
/// a mark looks the same here, in the editor and in saved files; marks are kept in screen pixels, so resizing the area
/// afterwards keeps them in place.
/// </summary>
internal partial class CaptureOverlayWindow : IEditorContext
{
    private static readonly IReadOnlySet<Guid> NoIds = new HashSet<Guid>();
    private static readonly TimeSpan NoteDuration = TimeSpan.FromSeconds(1.6);
    private static readonly TimeSpan HoldToOpenOptions = TimeSpan.FromMilliseconds(450);

    private DispatcherTimer? _holdTimer;
    private (OverlayToolInfo Info, ToggleButton Button)? _holdTarget;
    private bool _suppressToolClick;

    private readonly List<(OverlayToolInfo Info, ToggleButton Button)> _toolButtons = [];
    private Dictionary<EditorTool, IEditorTool> _tools = [];
    private FlyoutBuilder _flyouts = null!; // set by InitializeDrawing, from the constructor
    private History<EditorDocument> _history = null!;
    private ToolOptions _options = new();
    private IEditorTool? _tool;
    private OverlayToolInfo? _toolInfo;
    private Guid? _selectedId;
    private TextBox? _textEditor;
    private TextAnnotation? _textTemplate;
    private bool _textIsNew;
    private FrameworkElement? _optionsAnchor;
    private Button? _colorButton;
    private Button? _undoButton;
    private Ellipse? _colorSwatch;

    public EditorDocument Document => _history.Present;

    public ToolOptions Options => _options;

    /// <summary>Hit-test slack in screen pixels (about 6 window units).</summary>
    public double HitTolerance => 6 * _scale;

    public double HandleRadius => 8 * _scale;

    public Guid? SelectedId
    {
        get => _selectedId;
        set
        {
            bool changed = _selectedId != value;
            _selectedId = value;
            Surface.SelectedId = value;
            if (changed && IsLoaded)
            {
                OnSelectedMarkChanged();
            }
        }
    }

    /// <summary>The tool in use, or null while the area itself is being adjusted (for the UI tests).</summary>
    internal EditorTool? ActiveTool => _tool?.Kind;

    /// <summary>How many marks were drawn (for the UI tests).</summary>
    internal int MarkCount => Document.Annotations.Count;

    /// <summary>The tool bar's color button (for the UI tests).</summary>
    internal Button? ColorButton => _colorButton;

    /// <summary>The tool bar's button for a tool (for the UI tests).</summary>
    internal ToggleButton? ToolButton(string name) => _toolButtons.FirstOrDefault(entry => entry.Info.Name == name).Button;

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

    public void BeginTextEditing(TextAnnotation? existing, PointD position)
    {
        CommitTextEditing();
        var template = existing ?? CanvasTextEditor.NewMark(_options, position);
        _textTemplate = template;
        _textIsNew = existing is null;
        if (existing is not null)
        {
            ShowPreview(null, new HashSet<Guid> { existing.Id });
        }

        var box = CanvasTextEditor.Create(template, (Style)FindResource("CanvasTextBox"));
        box.PreviewKeyDown += OnTextEditorKeyDown; // Preview: the multi-line TextBox would otherwise eat Enter
        box.PreviewMouseWheel += OnTextEditorWheel; // and the wheel: it sizes the text instead of scrolling the box
        box.LostKeyboardFocus += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            if (ReferenceEquals(_textEditor, box))
            {
                CommitTextEditing(); // only this box: a newer one opened meanwhile must not be finished by it
            }
        });
        EditLayer.Children.Add(box);
        _textEditor = box;
    }

    /// <summary>There is no crop tool here: the selected area is the crop.</summary>
    public void SetCropRect(RectD? rect)
    {
    }

    public void SetCursor(Cursor cursor) => Cursor = cursor;

    public void SwitchTool(EditorTool tool)
    {
        if (OverlayToolCatalog.For(tool, _options.Shape) is { } info)
        {
            ActivateTool(info);
        }
        else
        {
            DropTool();
        }
    }

    private void InitializeDrawing(PixelBuffer snapshot)
    {
        _options = ToolOptions.FromSettings(_settings);
        _history = History<EditorDocument>.Start(EditorDocument.Create(snapshot));
        _flyouts = new FlyoutBuilder(() => _options, options =>
        {
            _options = options;
            OnOptionsChanged();
        }, RefreshOptions)
        {
            CustomColors = () => _coordinator.CustomColorList,
            AddCustomColor = _coordinator.AddCustomColor,
            ColorPicked = RecolorSelected,
            SelectedColor = () => SelectedMark is { } mark ? AnnotationColors.ColorOf(mark) : null,
        };
        _tools = new Dictionary<EditorTool, IEditorTool>
        {
            [EditorTool.Select] = new SelectTool(this),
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
        Surface.Document = Document;
        BuildToolStrip();
    }

    // ---- tools ----

    private void OnToolButtonClick(OverlayToolInfo info)
    {
        if (_mode == OverlayMode.Live)
        {
            // The page is still and a tool was picked: pause the capture and draw on the area as it is now.
            if (SuspendLiveForEditing())
            {
                _pausedTool = null; // this tool, not the one that waited
                ActivateTool(info);
            }

            SyncToolButtons();
            return;
        }

        if (_toolInfo == info)
        {
            DropTool(); // a second click puts the tool down, as in Lightshot
        }
        else
        {
            ActivateTool(info);
        }
    }

    private void ActivateTool(OverlayToolInfo info)
    {
        if (_textGrab)
        {
            SetTextGrab(false); // picking a drawing tool turns Grab text off
        }

        CommitTextEditing();
        CloseOptions();
        HideSizePreview();
        if (info.Shape is { } shape)
        {
            _options = _options with { Shape = shape };
        }

        var tool = _tools[info.Tool];
        if (!ReferenceEquals(tool, _tool))
        {
            _tool?.OnDeactivated();
            ShowPreview(null);
            _tool = tool;
            tool.OnActivated();
        }

        _toolInfo = info;
        SyncToolButtons();
        LayoutHint();
    }

    /// <summary>No tool: presses inside the area move it again, and its edges resize it.</summary>
    private void DropTool()
    {
        CommitTextEditing();
        CloseOptions();
        HideSizePreview();
        if (_tool is not null)
        {
            _tool.OnDeactivated();
            ShowPreview(null);
        }

        _tool = null;
        _toolInfo = null;
        SyncToolButtons();
        LayoutHint();
    }

    private void BuildToolStrip()
    {
        ToolStrip.Children.Clear();
        _toolButtons.Clear();
        var shown = OverlayToolCatalog.All.Where(info => OverlayToolCatalog.IsShown(info, _settings.HiddenTools)).ToList();
        foreach (var info in shown.Where(info => info.Group == OverlayToolCatalog.LightshotGroup))
        {
            AddToolButton(info);
        }

        AddColorButton();
        AddUndoButton();
        foreach (var info in shown.Where(info => info.Group != OverlayToolCatalog.LightshotGroup))
        {
            AddToolButton(info); // no divider: the bar is split into two balanced columns instead
        }

        AddSettingsButton();

        SyncToolButtons();
    }

    private void AddToolButton(OverlayToolInfo info)
    {
        var button = new ToggleButton
        {
            Style = (Style)FindResource("OverlayToolButton"),
            ToolTip = info.ToolTip,
            Content = new IconGlyph { Data = (Geometry)FindResource(info.IconKey), IconSize = 18 },
        };
        AutomationProperties.SetName(button, info.Name);
        button.Click += (_, _) =>
        {
            if (_suppressToolClick)
            {
                _suppressToolClick = false; // the press already opened the options; letting go must not toggle the tool
                SyncToolButtons();
                return;
            }

            OnToolButtonClick(info);
        };
        button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount >= 2)
            {
                e.Handled = true; // a double-click opens everything the tool offers, instead of toggling it again
                EndToolHold();
                ShowToolOptions(info, button);
                return;
            }

            BeginToolHold(info, button);
        };
        button.PreviewMouseLeftButtonUp += (_, _) => EndToolHold();
        button.MouseLeave += (_, _) => EndToolHold();
        button.MouseRightButtonUp += (_, e) =>
        {
            ShowToolOptions(info, button); // right-click: pick the tool and show its color, size and style
            e.Handled = true;
        };
        ToolStrip.Children.Add(button);
        _toolButtons.Add((info, button));
    }

    // ---- press and hold, or double-click: the tool's options ----

    private void BeginToolHold(OverlayToolInfo info, ToggleButton button)
    {
        _suppressToolClick = false;
        if (_holdTimer is null)
        {
            _holdTimer = new DispatcherTimer { Interval = HoldToOpenOptions };
            _holdTimer.Tick += (_, _) =>
            {
                _holdTimer.Stop();
                if (_holdTarget is { } target && target.Button.IsPressed)
                {
                    _suppressToolClick = true;
                    ShowToolOptions(target.Info, target.Button);
                }

                _holdTarget = null;
            };
        }

        _holdTarget = (info, button);
        _holdTimer.Stop();
        _holdTimer.Start();
    }

    private void EndToolHold()
    {
        _holdTimer?.Stop();
        _holdTarget = null;
    }

    /// <summary>
    /// Picks the tool and opens its panel: every color, size and style it has (a double-click, a press and hold, or a
    /// right-click on its button). During a scrolling capture this pauses it first, as picking a tool does.
    /// </summary>
    private void ShowToolOptions(OverlayToolInfo info, FrameworkElement anchor)
    {
        if (_mode == OverlayMode.Live)
        {
            if (!SuspendLiveForEditing())
            {
                SyncToolButtons();
                return;
            }

            _pausedTool = null;
        }

        if (_toolInfo != info)
        {
            ActivateTool(info);
        }

        OpenOptions(anchor);
        SyncToolButtons();
    }

    private void AddColorButton()
    {
        _colorSwatch = new Ellipse { Width = 16, Height = 16, Stroke = (Brush)FindResource("Brush.Text"), StrokeThickness = 1.5 };
        var button = new Button
        {
            Style = (Style)FindResource("OverlayActionButton"),
            Width = 34,
            Height = 34,
            Margin = new Thickness(1),
            Content = _colorSwatch,
            ToolTip = "Color and size",
        };
        AutomationProperties.SetName(button, "Color");
        button.Click += (_, _) => ToggleOptions(button);
        ToolStrip.Children.Add(button);
        _colorButton = button;
    }

    /// <summary>Settings, at the end of the tool bar: the capture closes and the Settings window opens.</summary>
    private void AddSettingsButton()
    {
        var button = new Button
        {
            Style = (Style)FindResource("OverlayActionButton"),
            Width = 34,
            Height = 34,
            Margin = new Thickness(1),
            Content = new IconGlyph { Data = (Geometry)FindResource("Icon.Settings"), IconSize = 18 },
            ToolTip = "Settings",
        };
        AutomationProperties.SetName(button, "Settings");
        button.Click += (_, _) => _coordinator.RequestSettings();
        ToolStrip.Children.Add(button);
    }

    private void AddUndoButton()
    {
        var button = new Button
        {
            Style = (Style)FindResource("OverlayActionButton"),
            Width = 34,
            Height = 34,
            Margin = new Thickness(1),
            Content = new IconGlyph { Data = (Geometry)FindResource("Icon.Undo"), IconSize = 18 },
            ToolTip = "Undo (Ctrl+Z)",
            IsEnabled = _history.CanUndo,
        };
        AutomationProperties.SetName(button, "Undo");
        button.Click += (_, _) => Undo();
        ToolStrip.Children.Add(button);
        _undoButton = button;
    }

    private void SyncToolButtons()
    {
        // While a scrolling capture runs, the tool that was in use stays lit: it comes back when the capture stops.
        var lit = _toolInfo ?? (_mode is OverlayMode.Live or OverlayMode.Finishing ? _pausedTool : null);
        foreach (var (info, button) in _toolButtons)
        {
            button.IsChecked = lit is { } active && OverlayToolCatalog.Matches(info, active.Tool, _options.Shape);
        }

        if (_colorSwatch is not null)
        {
            // With a mark picked (Select), the button shows that mark's color: picking another one recolors it.
            var color = SelectedMark is { } mark && AnnotationColors.ColorOf(mark) is { } own ? own : _options.ColorFor(lit?.Tool ?? EditorTool.Pen);
            _colorSwatch.Fill = AnnotationPainter.BrushFor(color);
        }
    }

    /// <summary>The mark picked with Select, while the Select tool is in use.</summary>
    private Annotation? SelectedMark => _tool?.Kind == EditorTool.Select && _selectedId is { } id ? Document.Find(id) : null;

    /// <summary>A color picked in the panel while a mark is picked with Select: that mark takes the color (one undo step).</summary>
    private void RecolorSelected(ArgbColor color)
    {
        if (SelectedMark is { } mark && AnnotationColors.WithColor(mark, color) is { } recolored && recolored != mark)
        {
            DynamicScreenshot.App.Services.Log.Info($"Recolored a {mark.GetType().Name.Replace("Annotation", string.Empty, StringComparison.Ordinal).ToLowerInvariant()} to {color}.");
            Commit(Document.Replace(recolored));
        }

        SyncToolButtons();
    }

    /// <summary>Picking another mark with Select: the color button and an open color panel show its color.</summary>
    private void OnSelectedMarkChanged()
    {
        SyncToolButtons();
        if (OptionsCard.Visibility == Visibility.Visible && _tool?.Kind == EditorTool.Select)
        {
            OptionsHost.Child = _flyouts.BuildColor();
        }
    }

    // ---- option panel (color, size, style) ----

    private void ToggleOptions(FrameworkElement anchor)
    {
        if (OptionsCard.IsVisible && ReferenceEquals(_optionsAnchor, anchor))
        {
            CloseOptions();
            return;
        }

        OpenOptions(anchor);
    }

    /// <summary>The active tool's options; with no tool, one color for all tools (Lightshot's color button).</summary>
    private void OpenOptions(FrameworkElement anchor)
    {
        CommitTextEditing();
        OptionsHost.Child = (_toolInfo is { } info ? _flyouts.Build(info.Tool) : null) ?? _flyouts.BuildColor();
        OptionsCard.Visibility = Visibility.Visible;
        _optionsAnchor = anchor;
        LayoutChrome();
    }

    private void CloseOptions()
    {
        if (OptionsCard.Visibility != Visibility.Visible)
        {
            return;
        }

        OptionsCard.Visibility = Visibility.Collapsed;
        OptionsHost.Child = null;
        _optionsAnchor = null;
    }

    /// <summary>Rebuilds the open panel after a choice that changes other options (or a Ctrl + wheel size change).</summary>
    private void RefreshOptions(EditorTool kind) => Dispatcher.InvokeAsync(() =>
    {
        if (OptionsCard.Visibility == Visibility.Visible && _toolInfo?.Tool == kind && _flyouts.Build(kind) is { } content)
        {
            OptionsHost.Child = content;
        }
    });

    private void OnOptionsChanged()
    {
        if (_toolInfo is { Shape: not null } && OverlayToolCatalog.For(EditorTool.Shape, _options.Shape) is { } shape)
        {
            _toolInfo = shape; // the shape picked in the panel (rectangle, ellipse, line) lights up on the bar
        }

        SyncToolButtons();
    }

    // ---- drawing ----

    private void BeginGesture(MouseButtonEventArgs e)
    {
        if (_tool is null)
        {
            return;
        }

        _mode = OverlayMode.Annotating;
        Root.CaptureMouse();
        _tool.OnPointerDown(ImagePoint(e), e);
        LayoutChrome();
    }

    private PointD ImagePoint(MouseEventArgs e)
    {
        var position = e.GetPosition(Surface);
        return new PointD(position.X, position.Y);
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

    private void OnDocumentChanged()
    {
        Surface.Document = Document;
        if (IsLiveSuspended)
        {
            ShowPreviewWithMarks(); // an edit made while locked shows in the long screenshot's preview at once
        }
        if (_selectedId is { } id && Document.Find(id) is null)
        {
            SelectedId = null;
        }

        if (_undoButton is not null)
        {
            _undoButton.IsEnabled = _history.CanUndo;
        }
    }

    // ---- typing ----

    private void OnTextEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            CommitTextEditing();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelTextEditing();
            e.Handled = true;
        }
    }

    private void CommitTextEditing()
    {
        if (_textEditor is null || _textTemplate is null)
        {
            return;
        }

        var box = _textEditor;
        var template = _textTemplate;
        _textEditor = null;
        _textTemplate = null;
        EditLayer.Children.Remove(box);
        ShowPreview(null);
        Commit(CanvasTextEditor.Apply(Document, template, _textIsNew, box.Text));
        ReturnKeysToOverlay();
    }

    private void CancelTextEditing()
    {
        if (_textEditor is null)
        {
            return;
        }

        EditLayer.Children.Remove(_textEditor);
        _textEditor = null;
        _textTemplate = null;
        ShowPreview(null);
        ReturnKeysToOverlay();
    }

    /// <summary>After typing, Esc, Enter and the shortcuts work on the overlay again.</summary>
    private void ReturnKeysToOverlay()
    {
        if (IsActive)
        {
            Keyboard.Focus(this);
        }
    }
}
