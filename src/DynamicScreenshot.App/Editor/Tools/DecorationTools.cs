using System.Windows.Input;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor.Tools;

/// <summary>Click to place a sticker (the symbol, color and size come from the flyout).</summary>
internal sealed class StampTool(IEditorContext context) : IEditorTool
{
    public EditorTool Kind => EditorTool.Stamp;

    public Cursor Cursor => Cursors.Hand;

    public void OnPointerDown(PointD point, MouseButtonEventArgs e)
    {
        var options = context.Options;
        context.Commit(context.Document.Add(new StampAnnotation(point, options.StampSymbol, options.StampColor, options.StampSize)));
    }

    public void OnPointerMove(PointD point, MouseEventArgs e)
    {
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e)
    {
    }
}

/// <summary>Drag a box (or, with Shift, a square or circle) to keep that area bright and dim the rest.</summary>
internal sealed class SpotlightTool(IEditorContext context) : IEditorTool
{
    private PointD? _start;
    private SpotlightAnnotation? _current;
    private Guid _id;

    public EditorTool Kind => EditorTool.Spotlight;

    public Cursor Cursor => Cursors.Cross;

    public void OnPointerDown(PointD point, MouseButtonEventArgs e)
    {
        _start = point;
        _current = null;
        _id = Guid.NewGuid();
    }

    public void OnPointerMove(PointD point, MouseEventArgs e)
    {
        if (_start is not { } start || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var options = context.Options;
        var corner = ToolMath.ShiftDown ? ToolMath.Square(start, point) : point;
        _current = new SpotlightAnnotation(RectD.FromPoints(start, corner), options.SpotlightShape, options.SpotlightDim) { Id = _id };
        context.ShowPreview(_current);
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e)
    {
        var spotlight = _current;
        _start = null;
        _current = null;
        context.ShowPreview(null);
        if (spotlight is not null && spotlight.Bounds.Width >= ToolMath.MinDragSize && spotlight.Bounds.Height >= ToolMath.MinDragSize)
        {
            context.Commit(context.Document.Add(spotlight));
        }
    }
}
