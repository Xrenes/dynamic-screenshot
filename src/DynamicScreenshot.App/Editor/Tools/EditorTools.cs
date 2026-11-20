using System.Collections.Immutable;
using System.Windows;
using System.Windows.Input;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor.Tools;

/// <summary>What a tool may do to the editor.</summary>
internal interface IEditorContext
{
    EditorDocument Document { get; }

    ToolOptions Options { get; }

    /// <summary>Hit-test slack in image pixels (about 6 screen pixels at the current zoom).</summary>
    double HitTolerance { get; }

    double HandleRadius { get; }

    Guid? SelectedId { get; set; }

    void Commit(EditorDocument next);

    void ShowPreview(Annotation? preview, IReadOnlySet<Guid>? hidden = null);

    void BeginTextEditing(TextAnnotation? existing, PointD position);

    void SetCropRect(RectD? rect);

    void SetCursor(Cursor cursor);

    void SwitchTool(EditorTool tool);
}

internal interface IEditorTool
{
    EditorTool Kind { get; }

    Cursor Cursor { get; }

    void OnPointerDown(PointD point, MouseButtonEventArgs e);

    void OnPointerMove(PointD point, MouseEventArgs e);

    void OnPointerUp(PointD point, MouseButtonEventArgs e);

    bool OnKeyDown(KeyEventArgs e) => false;

    void OnActivated()
    {
    }

    void OnDeactivated()
    {
    }
}

internal static class ToolMath
{
    public const double MinDragSize = 4;

    public static bool ShiftDown => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

    /// <summary>Snaps a line to the nearest 45° angle.</summary>
    public static PointD SnapAngle(PointD start, PointD end)
    {
        double dx = end.X - start.X, dy = end.Y - start.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        double angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
        return new PointD(start.X + (length * Math.Cos(angle)), start.Y + (length * Math.Sin(angle)));
    }

    /// <summary>Constrains a drag to a square (or circle).</summary>
    public static PointD Square(PointD start, PointD end)
    {
        double size = Math.Max(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
        return new PointD(start.X + (Math.Sign(end.X - start.X) * size), start.Y + (Math.Sign(end.Y - start.Y) * size));
    }

    public static Point ToPoint(PointD point) => new(point.X, point.Y);
}

/// <summary>Freehand pen and highlighter. Hold Shift for a straight stroke.</summary>
internal sealed class StrokeTool(IEditorContext context, StrokeKind kind) : IEditorTool
{
    private const double MinSpacing = 1.2;
    private List<PointD>? _points;
    private Guid _id;

    public EditorTool Kind => kind == StrokeKind.Pen ? EditorTool.Pen : EditorTool.Highlighter;

    public Cursor Cursor => Cursors.Pen;

    public void OnPointerDown(PointD point, MouseButtonEventArgs e)
    {
        _points = [point];
        _id = Guid.NewGuid();
        context.ShowPreview(Build(_points));
    }

    public void OnPointerMove(PointD point, MouseEventArgs e)
    {
        if (_points is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        if (ToolMath.ShiftDown)
        {
            _points = [_points[0], point];
        }
        else if (point.DistanceTo(_points[^1]) >= MinSpacing)
        {
            _points.Add(point);
        }
        else
        {
            return;
        }

        context.ShowPreview(Build(_points));
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e)
    {
        if (_points is null)
        {
            return;
        }

        var stroke = Build(_points);
        _points = null;
        context.ShowPreview(null);
        context.Commit(context.Document.Add(stroke));
    }

    private StrokeAnnotation Build(List<PointD> points)
    {
        var options = context.Options;
        bool pen = kind == StrokeKind.Pen;
        return new StrokeAnnotation(
            points.ToImmutableArray(),
            pen ? options.PenColor : options.HighlighterColor,
            pen ? options.PenThickness : options.HighlighterThickness,
            kind) { Id = _id };
    }
}

/// <summary>Arrows. Hold Shift to snap to 45°.</summary>
internal sealed class ArrowTool(IEditorContext context) : IEditorTool
{
    private PointD? _start;
    private LineAnnotation? _current;
    private Guid _id;

    public EditorTool Kind => EditorTool.Arrow;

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

        var end = ToolMath.ShiftDown ? ToolMath.SnapAngle(start, point) : point;
        var options = context.Options;
        _current = new LineAnnotation(start, end, options.ArrowColor, options.ArrowThickness, LineKind.Arrow)
        {
            Id = _id,
            Dashed = options.ArrowDashed,
            DoubleHeaded = options.ArrowDoubleHeaded,
        };
        context.ShowPreview(_current);
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e)
    {
        var line = _current;
        _start = null;
        _current = null;
        context.ShowPreview(null);
        if (line is not null && line.Start.DistanceTo(line.End) >= ToolMath.MinDragSize)
        {
            context.Commit(context.Document.Add(line));
        }
    }
}

/// <summary>Rectangle, ellipse or straight line (chosen in the flyout). Shift = square/circle/45°.</summary>
internal sealed class ShapeTool(IEditorContext context) : IEditorTool
{
    private PointD? _start;
    private Annotation? _current;
    private Guid _id;

    public EditorTool Kind => EditorTool.Shape;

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
        if (options.Shape == ShapeChoice.Line)
        {
            var end = ToolMath.ShiftDown ? ToolMath.SnapAngle(start, point) : point;
            _current = new LineAnnotation(start, end, options.ShapeColor, options.ShapeThickness, LineKind.Line) { Id = _id, Dashed = options.ShapeDashed };
        }
        else
        {
            var corner = ToolMath.ShiftDown ? ToolMath.Square(start, point) : point;
            var kind = options.Shape == ShapeChoice.Ellipse ? ShapeKind.Ellipse : ShapeKind.Rectangle;
            _current = new ShapeAnnotation(RectD.FromPoints(start, corner), options.ShapeColor, options.ShapeThickness, kind, options.ShapeFilled)
            {
                Id = _id,
                Dashed = options.ShapeDashed,
            };
        }

        context.ShowPreview(_current);
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e)
    {
        var shape = _current;
        _start = null;
        _current = null;
        context.ShowPreview(null);
        bool bigEnough = shape switch
        {
            LineAnnotation line => line.Start.DistanceTo(line.End) >= ToolMath.MinDragSize,
            ShapeAnnotation box => box.Bounds.Width >= ToolMath.MinDragSize || box.Bounds.Height >= ToolMath.MinDragSize,
            _ => false,
        };
        if (shape is not null && bigEnough)
        {
            context.Commit(context.Document.Add(shape));
        }
    }
}

/// <summary>Click to type new text; click existing text to edit it.</summary>
internal sealed class TextTool(IEditorContext context) : IEditorTool
{
    public EditorTool Kind => EditorTool.Text;

    public Cursor Cursor => Cursors.IBeam;

    public void OnPointerDown(PointD point, MouseButtonEventArgs e)
    {
        var existing = AnnotationGeometry.HitTopmost(context.Document, ToolMath.ToPoint(point), context.HitTolerance) as TextAnnotation;
        context.BeginTextEditing(existing, existing?.Origin ?? point);
    }

    public void OnPointerMove(PointD point, MouseEventArgs e)
    {
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e)
    {
    }
}

/// <summary>Click to drop the next numbered marker (1, 2, 3…).</summary>
internal sealed class StepTool(IEditorContext context) : IEditorTool
{
    public EditorTool Kind => EditorTool.Step;

    public Cursor Cursor => Cursors.Hand;

    public void OnPointerDown(PointD point, MouseButtonEventArgs e)
    {
        var options = context.Options;
        var document = context.Document;
        context.Commit(document.Add(new StepAnnotation(point, document.NextStepNumber, options.StepColor, options.StepSize)));
    }

    public void OnPointerMove(PointD point, MouseEventArgs e)
    {
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e)
    {
    }
}

/// <summary>Drag a box to blur, pixelate or redact it.</summary>
internal sealed class ObscureTool(IEditorContext context, bool redact) : IEditorTool
{
    private PointD? _start;
    private ObscureAnnotation? _current;
    private Guid _id;

    public EditorTool Kind => redact ? EditorTool.Redact : EditorTool.Blur;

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
        var mode = redact ? ObscureMode.Redact : options.BlurMode;
        _current = new ObscureAnnotation(RectD.FromPoints(start, point), mode, options.BlurStrength, options.RedactColor) { Id = _id };
        context.ShowPreview(_current);
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e)
    {
        var area = _current;
        _start = null;
        _current = null;
        context.ShowPreview(null);
        if (area is not null && area.Bounds.Width >= ToolMath.MinDragSize && area.Bounds.Height >= ToolMath.MinDragSize)
        {
            context.Commit(context.Document.Add(area));
        }
    }
}

/// <summary>Click or drag across annotations to remove them (one undo step per gesture).</summary>
internal sealed class EraserTool(IEditorContext context) : IEditorTool
{
    private HashSet<Guid>? _erased;

    public EditorTool Kind => EditorTool.Eraser;

    public Cursor Cursor => Cursors.Hand;

    public void OnPointerDown(PointD point, MouseButtonEventArgs e)
    {
        _erased = [];
        EraseAt(point);
    }

    public void OnPointerMove(PointD point, MouseEventArgs e)
    {
        if (_erased is not null && e.LeftButton == MouseButtonState.Pressed)
        {
            EraseAt(point);
        }
    }

    public void OnPointerUp(PointD point, MouseButtonEventArgs e)
    {
        var erased = _erased;
        _erased = null;
        context.ShowPreview(null);
        if (erased is { Count: > 0 })
        {
            var document = context.Document;
            foreach (var id in erased)
            {
                document = document.Remove(id);
            }

            context.Commit(document);
        }
    }

    private void EraseAt(PointD point)
    {
        var hit = AnnotationGeometry.HitTopmost(context.Document, ToolMath.ToPoint(point), context.HitTolerance, _erased);
        if (hit is not null && _erased!.Add(hit.Id))
        {
            context.ShowPreview(null, _erased.ToHashSet());
        }
    }
}
