using System.Windows.Input;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor.Tools;

/// <summary>Crop: drag the handles or draw a new box, then Apply (Enter) or Cancel (Esc). Undo restores.</summary>
internal sealed class CropTool(IEditorContext context) : IEditorTool
{
    private RectD _rect;
    private RectD _startRect;
    private PointD _start;
    private CropDrag _drag;
    private HandleKind _handle;

    private enum CropDrag
    {
        None,
        New,
        Move,
        Resize,
    }

    public EditorTool Kind => EditorTool.Crop;

    public Cursor Cursor => Cursors.Cross;

    public void OnActivated()
    {
        var document = context.Document;
        _rect = new RectD(0, 0, document.Width, document.Height);
        context.SetCropRect(_rect);
    }

    public void OnDeactivated()
    {
        _drag = CropDrag.None;
        context.SetCropRect(null);
    }

    public void OnPointerDown(PointD point, MouseButtonEventArgs e)
    {
        _start = point;
        _startRect = _rect;
        var probe = new ShapeAnnotation(_rect, default, 0, ShapeKind.Rectangle, Filled: false);
        _handle = AnnotationGeometry.HitHandle(probe, ToolMath.ToPoint(point), context.HandleRadius);
        _drag = _handle != HandleKind.None ? CropDrag.Resize : _rect.Contains(point) ? CropDrag.Move : CropDrag.New;
    }

    public void OnPointerMove(PointD point, MouseEventArgs e)
    {
        if (_drag == CropDrag.None || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        double dx = point.X - _start.X;
        double dy = point.Y - _start.Y;
        var document = context.Document;
        _rect = _drag switch
        {
            CropDrag.New => Clamp(RectD.FromPoints(_start, point), document),
            CropDrag.Move => _startRect with
            {
                X = Math.Clamp(_startRect.X + dx, 0, document.Width - _startRect.Width),
                Y = Math.Clamp(_startRect.Y + dy, 0, document.Height - _startRect.Height),
            },
            _ => Clamp(AnnotationGeometry.Resize(_startRect, _handle, dx, dy), document),
        };
        context.SetCropRect(_rect);
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e) => _drag = CropDrag.None;

    public bool OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                Apply();
                return true;
            case Key.Escape:
                context.SwitchTool(EditorTool.Select);
                return true;
            default:
                return false;
        }
    }

    public void Apply()
    {
        var area = Clamp(_rect, context.Document).ToPixelRect();
        if (area.Width < 2 || area.Height < 2)
        {
            return;
        }

        context.Commit(context.Document.Crop(area));
        context.SwitchTool(EditorTool.Select);
    }

    private static RectD Clamp(RectD rect, EditorDocument document)
    {
        double left = Math.Clamp(rect.X, 0, document.Width);
        double top = Math.Clamp(rect.Y, 0, document.Height);
        double right = Math.Clamp(rect.Right, 0, document.Width);
        double bottom = Math.Clamp(rect.Bottom, 0, document.Height);
        return RectD.FromPoints(new PointD(Math.Round(left), Math.Round(top)), new PointD(Math.Round(right), Math.Round(bottom)));
    }
}
