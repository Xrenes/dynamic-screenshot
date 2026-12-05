using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicScreenshot.App.Editor.Tools;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor;

/// <summary>Tool switching, option flyouts, canvas input routing, in-place text editing and the crop bar.</summary>
internal partial class EditorWindow
{
    private TextBox? _textEditor;
    private TextAnnotation? _textTemplate;
    private bool _textIsNew;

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
        box.LostKeyboardFocus += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            if (ReferenceEquals(_textEditor, box))
            {
                CommitTextEditing(); // only this box: a newer one opened meanwhile must not be finished (or emptied) by it
            }
        });
        EditLayer.Children.Add(box);
        _textEditor = box;
    }

    public void SetCropRect(RectD? rect)
    {
        Surface.CropRect = rect;
        CropBar.Visibility = rect is null ? Visibility.Collapsed : Visibility.Visible;
        if (rect is { } area)
        {
            CropSize.Text = $"{Math.Round(area.Width):N0} × {Math.Round(area.Height):N0}";
        }
    }

    private void HookCanvasEvents()
    {
        Surface.MouseLeftButtonDown += OnSurfaceMouseDown;
        Surface.MouseMove += (_, e) =>
        {
            if (!TryMoveTextGrab(e))
            {
                _tool.OnPointerMove(ImagePoint(e), e);
            }
        };
        Surface.MouseLeftButtonUp += (_, e) =>
        {
            if (TryEndTextGrab())
            {
                e.Handled = true;
                return;
            }

            Surface.ReleaseMouseCapture();
            _tool.OnPointerUp(ImagePoint(e), e);
            e.Handled = true;
        };
        HookViewEvents();
    }

    private void OnSurfaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (TryBeginTextGrab(e))
        {
            return;
        }

        if (_textEditor is not null)
        {
            CommitTextEditing();
            if (_tool.Kind == EditorTool.Text)
            {
                e.Handled = true; // first click just finishes the text being typed
                return;
            }
        }

        Surface.CaptureMouse();
        _tool.OnPointerDown(ImagePoint(e), e);
        e.Handled = true;
    }

    private PointD ImagePoint(MouseEventArgs e)
    {
        var position = e.GetPosition(Surface);
        return new PointD(position.X, position.Y);
    }

    private void OnToolButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag } button || !Enum.TryParse<EditorTool>(tag, out var kind))
        {
            return;
        }

        if (_tool.Kind != kind)
        {
            ActivateTool(kind, showFlyout: true);
        }
        else if (Flyout.IsOpen)
        {
            CloseFlyout();
        }
        else
        {
            OpenFlyout(kind, button);
        }
    }

    private void ActivateTool(EditorTool kind, bool showFlyout)
    {
        if (_textGrab)
        {
            SetTextGrab(false); // picking a drawing tool turns Grab text off
        }

        CommitTextEditing();
        if (_tool.Kind != kind)
        {
            _tool.OnDeactivated();
            ShowPreview(null);
            _tool = _tools[kind];
            _tool.OnActivated();
            Surface.Cursor = _tool.Cursor;
        }

        var button = ToolButton(kind);
        if (button is not null)
        {
            button.IsChecked = true;
        }

        if (showFlyout && button is not null)
        {
            OpenFlyout(kind, button);
        }
        else
        {
            CloseFlyout();
        }
    }

    private RadioButton? ToolButton(EditorTool kind) =>
        ToolStrip.Children.OfType<RadioButton>().FirstOrDefault(b => b.Tag is string tag && tag == kind.ToString());

    /// <summary>Builds the tool strip from the catalog, leaving out the tools hidden in Settings.</summary>
    private void BuildToolStrip()
    {
        ToolStrip.Children.Clear();
        var hidden = _appliedSettings.HiddenTools;
        int? group = null;
        foreach (var info in ToolCatalog.All.Where(info => !hidden.Contains(info.Tool)))
        {
            if (group is { } previous && previous != info.Group)
            {
                ToolStrip.Children.Add(new System.Windows.Shapes.Rectangle { Style = (Style)FindResource("ToolDivider") });
            }

            group = info.Group;
            var button = new RadioButton
            {
                Style = (Style)FindResource("ToolButton"),
                Tag = info.Tool.ToString(),
                ToolTip = info.ToolTip,
                IsChecked = info.Tool == _tool.Kind,
                Content = new Controls.IconGlyph { Data = (Geometry)FindResource(info.IconKey) },
            };
            System.Windows.Automation.AutomationProperties.SetName(button, info.Name);
            button.Click += OnToolButtonClick;
            ToolStrip.Children.Add(button);
        }
    }

    /// <summary>Rebuilds the open flyout after a choice that changes other options (e.g. a sticker's color).</summary>
    private void RefreshFlyout(EditorTool kind) => Dispatcher.InvokeAsync(() =>
    {
        if (Flyout.IsOpen && _tool.Kind == kind && _flyouts.Build(kind) is { } content)
        {
            FlyoutHost.Child = content;
        }
    });

    private void OpenFlyout(EditorTool kind, UIElement anchor)
    {
        var content = _flyouts.Build(kind);
        if (content is null)
        {
            CloseFlyout();
            return;
        }

        Flyout.IsOpen = false;
        FlyoutHost.Child = content;
        Flyout.PlacementTarget = anchor;
        Flyout.IsOpen = true;
    }

    private void CloseFlyout() => Flyout.IsOpen = false;

    /// <summary>
    /// Clicking anywhere in the window outside the tool strip closes the flyout but keeps the tool. Clicks inside
    /// popups (the flyout itself, or a font drop-down opened from it) also arrive here and must keep it open.
    /// </summary>
    private void OnWindowPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!Flyout.IsOpen || e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        bool inThisWindow = PresentationSource.FromDependencyObject(source)?.RootVisual is Window;
        if (inThisWindow && !IsWithin(source, ToolStrip))
        {
            CloseFlyout();
        }
    }

    private static bool IsWithin(DependencyObject node, DependencyObject ancestor)
    {
        for (DependencyObject? current = node; current is not null;)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }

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
    }

    private void OnCropApply(object sender, RoutedEventArgs e) => ((CropTool)_tools[EditorTool.Crop]).Apply();

    private void OnCropCancel(object sender, RoutedEventArgs e) => ActivateTool(EditorTool.Select, showFlyout: false);
}
