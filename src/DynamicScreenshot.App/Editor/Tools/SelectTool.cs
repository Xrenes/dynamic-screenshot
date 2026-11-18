using System.Windows.Input;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor.Tools;

/// <summary>
/// Select, move and resize annotations. Double-click text to edit it; Delete removes; arrow keys nudge.
/// </summary>
internal sealed class SelectTool(IEditorContext context) : IEditorTool
{
    private Annotation? _original;
    private Annotation? _current;
    private HandleKind _handle;
    private PointD _start;

    public EditorTool Kind => EditorTool.Select;

    public Cursor Cursor => Cursors.Arrow;

    public void OnPointerDown(PointD point, MouseButtonEventArgs e)
    {
        var document = context.Document;
        var position = ToolMath.ToPoint(point);
        if (context.SelectedId is { } id && document.Find(id) is { } selected)
        {
            var handle = AnnotationGeometry.HitHandle(selected, position, context.HandleRadius);
            if (handle != HandleKind.None)
            {
                Begin(selected, handle, point);
                return;
            }
        }

        var hit = AnnotationGeometry.HitTopmost(document, position, context.HitTolerance);
        context.SelectedId = hit?.Id;
        if (hit is null)
        {
            return;
        }

        if (e.ClickCount == 2 && hit is TextAnnotation text)
        {
            context.BeginTextEditing(text, text.Origin);
            return;
        }

        Begin(hit, HandleKind.Move, point);
    }

    public void OnPointerMove(PointD point, MouseEventArgs e)
    {
        if (_original is null)
        {
            context.SetCursor(HoverCursor(point));
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        double dx = point.X - _start.X;
        double dy = point.Y - _start.Y;
        if (_current is null && Math.Abs(dx) < 1 && Math.Abs(dy) < 1)
        {
            return;
        }

        _current = AnnotationGeometry.Apply(_original, _handle, dx, dy);
        context.ShowPreview(_current, new HashSet<Guid> { _original.Id });
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e)
    {
        var moved = _current;
        _original = null;
        _current = null;
        if (moved is null)
        {
            return;
        }

        context.ShowPreview(null);
        context.Commit(context.Document.Replace(moved));
        context.SelectedId = moved.Id;
    }

    public bool OnKeyDown(KeyEventArgs e)
    {
        if (context.SelectedId is not { } id || context.Document.Find(id) is not { } selected)
        {
            return false;
        }

        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Delete or Key.Back:
                context.Commit(context.Document.Remove(id));
                context.SelectedId = null;
                return true;
            case Key.Escape:
                context.SelectedId = null;
                return true;
            case Key.Left:
                context.Commit(context.Document.Replace(selected.Offset(-step, 0)));
                return true;
            case Key.Right:
                context.Commit(context.Document.Replace(selected.Offset(step, 0)));
                return true;
            case Key.Up:
                context.Commit(context.Document.Replace(selected.Offset(0, -step)));
                return true;
            case Key.Down:
                context.Commit(context.Document.Replace(selected.Offset(0, step)));
                return true;
            default:
                return false;
        }
    }

    public void OnDeactivated()
    {
        _original = null;
        _current = null;
        context.SelectedId = null;
    }

    private void Begin(Annotation annotation, HandleKind handle, PointD point)
    {
        _original = annotation;
        _handle = handle;
        _start = point;
        _current = null;
    }

    private Cursor HoverCursor(PointD point)
    {
        var position = ToolMath.ToPoint(point);
        if (context.SelectedId is { } id && context.Document.Find(id) is { } selected)
        {
            var handle = AnnotationGeometry.HitHandle(selected, position, context.HandleRadius);
            if (handle != HandleKind.None)
            {
                return handle switch
                {
                    HandleKind.TopLeft or HandleKind.BottomRight => Cursors.SizeNWSE,
                    HandleKind.TopRight or HandleKind.BottomLeft => Cursors.SizeNESW,
                    HandleKind.Top or HandleKind.Bottom => Cursors.SizeNS,
                    HandleKind.Left or HandleKind.Right => Cursors.SizeWE,
                    _ => Cursors.Cross,
                };
            }
        }

        return AnnotationGeometry.HitTopmost(context.Document, position, context.HitTolerance) is null ? Cursors.Arrow : Cursors.SizeAll;
    }
}
