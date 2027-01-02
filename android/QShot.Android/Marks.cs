using Android.Content;
using Android.Graphics;
using Android.Util;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;
using Path = Android.Graphics.Path;

namespace QShot.Android;

/// <summary>The drawing tools, as on Windows.</summary>
internal enum MarkTool
{
    Arrow,
    Text,
    Box,
    Circle,
    Pen,
    Line,
    Marker,
    Steps,
    Blur,
    Redact,
}

/// <summary>
/// One mark on a picture, in the picture's pixels: a pen or marker stroke, a line, an arrow, a box, a circle, a text,
/// a numbered step, or a blurred or blacked-out box. Drawn like the Windows editor's, with its colours and sizes.
/// </summary>
internal sealed class Mark
{
    private Paint? _paint;
    private Paint? _solid;
    private Path? _path;

    public required MarkTool Tool { get; init; }

    public int Color { get; init; }

    /// <summary>The line's width; the text's size; the step's size.</summary>
    public float Size { get; init; }

    public List<PointF> Points { get; init; } = [];

    public string? Text { get; init; }

    public int Number { get; init; }

    /// <summary>Blur: the blurred pixels and where they go, once they're made (from the picture under it).</summary>
    public Bitmap? Patch { get; set; }

    public PixelRect PatchArea { get; set; }

    public Task? Making { get; set; }

    public PointF First => Points[0];

    public PointF Last => Points[^1];

    /// <summary>The same mark elsewhere (a blur is made again from the picture it lands on).</summary>
    public Mark Moved(float dx, float dy) => new()
    {
        Tool = Tool,
        Color = Color,
        Size = Size,
        Points = Points.Select(p => new PointF(p.X + dx, p.Y + dy)).ToList(),
        Text = Text,
        Number = Number,
    };

    /// <summary>The same blur or blacked-out box over another box (a blur is made again from the picture it lands on).</summary>
    public Mark Over(RectF box) => new()
    {
        Tool = Tool,
        Color = Color,
        Size = Size,
        Points = [new PointF(box.Left, box.Top), new PointF(box.Right, box.Bottom)],
    };

    /// <summary>The box between the first and the last point (boxes, circles, blur, redact).</summary>
    public RectF Box() => new(Math.Min(First.X, Last.X), Math.Min(First.Y, Last.Y), Math.Max(First.X, Last.X), Math.Max(First.Y, Last.Y));

    /// <summary>Forget what was worked out from the points (they changed while the finger moved).</summary>
    public void Touched() => _path = null;

    /// <param name="saving">For the saved picture: a blur that isn't made is a solid box there, so nothing under it shows.</param>
    public void Draw(Canvas canvas, bool saving = false)
    {
        switch (Tool)
        {
            case MarkTool.Pen:
            case MarkTool.Marker:
                if (Points.Count == 1)
                {
                    canvas.DrawPoint(First.X, First.Y, StrokePaint());
                }
                else
                {
                    canvas.DrawPath(_path ??= Stroke(), StrokePaint());
                }

                break;
            case MarkTool.Line:
                canvas.DrawLine(First.X, First.Y, Last.X, Last.Y, StrokePaint());
                break;
            case MarkTool.Arrow:
                DrawArrow(canvas);
                break;
            case MarkTool.Box:
                canvas.DrawRect(Box(), StrokePaint());
                break;
            case MarkTool.Circle:
                canvas.DrawOval(Box(), StrokePaint());
                break;
            case MarkTool.Text:
                DrawText(canvas);
                break;
            case MarkTool.Steps:
                DrawStep(canvas);
                break;
            case MarkTool.Blur:
                if (Patch is not null)
                {
                    var a = PatchArea;
                    canvas.DrawBitmap(Patch, null, new RectF(a.X, a.Y, a.Right, a.Bottom), null);
                }
                else if (saving || Making is { IsCompleted: true })
                {
                    canvas.DrawRect(Box(), _solid ??= QShotUi.Fill(unchecked((int)0xFFA3A9B7))); // the blur couldn't be made: solid, never see-through
                }
                else
                {
                    canvas.DrawRect(Box(), _paint ??= QShotUi.Fill(unchecked((int)0x66A3A9B7))); // until the blur is made
                }

                break;
            case MarkTool.Redact:
                canvas.DrawRect(Box(), _paint ??= QShotUi.Fill(Color));
                break;
        }
    }

    private Paint StrokePaint()
    {
        if (_paint is null)
        {
            int color = Tool == MarkTool.Marker ? (Color & 0x00FFFFFF) | 0x73000000 : Color; // the marker is see-through (45 %)
            _paint = QShotUi.Stroke(color, Size);
            _paint.StrokeCap = Paint.Cap.Round;
            _paint.StrokeJoin = Tool == MarkTool.Box ? Paint.Join.Miter : Paint.Join.Round;
        }

        return _paint;
    }

    /// <summary>The stroke through the finger's points, smoothed with curves between their middles.</summary>
    private Path Stroke()
    {
        var path = new Path();
        path.MoveTo(First.X, First.Y);
        for (int i = 1; i < Points.Count - 1; i++)
        {
            var p = Points[i];
            var next = Points[i + 1];
            path.QuadTo(p.X, p.Y, (p.X + next.X) / 2f, (p.Y + next.Y) / 2f);
        }

        path.LineTo(Last.X, Last.Y);
        return path;
    }

    /// <summary>A line with a solid head at its end, the head's size following the line's width.</summary>
    private void DrawArrow(Canvas canvas)
    {
        float dx = Last.X - First.X, dy = Last.Y - First.Y, length = MathF.Sqrt((dx * dx) + (dy * dy));
        if (length < 1f)
        {
            return;
        }

        float ux = dx / length, uy = dy / length;
        float head = Math.Min(length, Math.Max(14f, Size * 3.6f)), half = head * 0.55f;
        float baseX = Last.X - (ux * head), baseY = Last.Y - (uy * head);
        var paint = StrokePaint();
        canvas.DrawLine(First.X, First.Y, Last.X - (ux * head * 0.7f), Last.Y - (uy * head * 0.7f), paint);
        _path ??= ArrowHead(baseX, baseY, ux, uy, half);
        var fill = QShotUi.Fill(Color);
        fill.SetStyle(Paint.Style.FillAndStroke);
        fill.StrokeJoin = Paint.Join.Round;
        fill.StrokeWidth = Size * 0.5f;
        canvas.DrawPath(_path, fill);
    }

    private Path ArrowHead(float baseX, float baseY, float ux, float uy, float half)
    {
        var path = new Path();
        path.MoveTo(Last.X, Last.Y);
        path.LineTo(baseX - (uy * half), baseY + (ux * half));
        path.LineTo(baseX + (uy * half), baseY - (ux * half));
        path.Close();
        return path;
    }

    private void DrawText(Canvas canvas)
    {
        var paint = _paint ??= TextPaint(Color, Size, Paint.Align.Left!);
        var metrics = paint.GetFontMetrics()!;
        float y = First.Y - metrics.Ascent, step = metrics.Descent - metrics.Ascent + metrics.Leading;
        foreach (var line in (Text ?? "").Split('\n'))
        {
            canvas.DrawText(line, First.X, y, paint);
            y += step;
        }
    }

    /// <summary>A numbered circle; the number is dark on the light colours.</summary>
    private void DrawStep(Canvas canvas)
    {
        float radius = Size / 2f;
        canvas.DrawCircle(First.X, First.Y, radius, QShotUi.Fill(Color));
        bool light = Color == unchecked((int)0xFFFFFFFF) || Color == QShotUi.MarkYellow;
        var paint = _paint ??= TextPaint(light ? QShotUi.MarkBlack : unchecked((int)0xFFFFFFFF), radius * 1.15f, Paint.Align.Center!);
        var metrics = paint.GetFontMetrics()!;
        canvas.DrawText(Number.ToString(System.Globalization.CultureInfo.InvariantCulture), First.X, First.Y - ((metrics.Ascent + metrics.Descent) / 2f), paint);
    }

    private static Paint TextPaint(int color, float size, Paint.Align align)
    {
        var paint = new Paint(PaintFlags.AntiAlias) { Color = new Color(color), TextSize = size, TextAlign = align };
        paint.SetTypeface(Typeface.Create(Typeface.Default, TypefaceStyle.Bold));
        return paint;
    }
}

/// <summary>Marks drawn on the frozen screen before a long screenshot started, and the area they were drawn on.</summary>
internal sealed record CarriedMarks(List<Mark> Marks, PixelRect Area);

/// <summary>
/// The marks on one picture, with the tool in use: a finger draws the mark (a tap for a text or a step), Undo takes the
/// last one off. Blur is made with the Windows app's own blur, from the picture's pixels under it.
/// </summary>
internal sealed class MarkBoard
{
    private const string Tag = "QShot";
    private readonly Context _context;
    private readonly PixelBuffer _picture;
    private Mark? _drawing;
    private PointF _down = new();

    public MarkBoard(Context context, PixelBuffer picture)
    {
        _context = context;
        _picture = picture;
    }

    public List<Mark> Items { get; } = [];

    /// <summary>The tool in use; none: the finger draws nothing.</summary>
    public MarkTool? Tool { get; set; }

    /// <summary>The colour of the lines, shapes, texts and steps (the marker has its own, as on Windows).</summary>
    public int Color { get; set; } = QShotUi.MarkRed;

    public int MarkerColor { get; set; } = QShotUi.MarkYellow;

    /// <summary>The colour the Color button shows for the tool in use.</summary>
    public int ColorForTool => Tool == MarkTool.Marker ? MarkerColor : Color;

    /// <summary>Something to draw again.</summary>
    public event Action? Changed;

    /// <summary>Asks for a text's words, where it was tapped; the answer adds the text.</summary>
    public Action<PointF, Action<string>>? AskForText { get; set; }

    public bool Drawing => _drawing is not null;

    public void SetColorForTool(int color)
    {
        if (Tool == MarkTool.Marker)
        {
            MarkerColor = color;
        }
        else
        {
            Color = color;
        }
    }

    /// <summary>A finger came down: with a tool in use, a mark starts.</summary>
    public bool Down(float x, float y)
    {
        if (Tool is not MarkTool tool)
        {
            return false;
        }

        _down = new PointF(x, y);
        if (tool is MarkTool.Text or MarkTool.Steps)
        {
            return true; // placed where the finger lifts
        }

        _drawing = new Mark
        {
            Tool = tool,
            Color = tool switch
            {
                MarkTool.Marker => MarkerColor,
                MarkTool.Redact => QShotUi.MarkBlack,
                _ => Color,
            },
            Size = SizeFor(tool),
            Points = [new PointF(x, y), new PointF(x, y)],
        };
        Changed?.Invoke();
        return true;
    }

    public void Move(float x, float y)
    {
        if (_drawing is null)
        {
            return;
        }

        if (_drawing.Tool is MarkTool.Pen or MarkTool.Marker)
        {
            var last = _drawing.Last;
            if (Math.Abs(last.X - x) + Math.Abs(last.Y - y) >= 2f)
            {
                _drawing.Points.Add(new PointF(x, y));
            }
        }
        else
        {
            _drawing.Points[^1] = new PointF(x, y);
        }

        _drawing.Touched();
        Changed?.Invoke();
    }

    public void Up(float x, float y)
    {
        if (Tool is MarkTool.Text or MarkTool.Steps)
        {
            if (Math.Abs(x - _down.X) + Math.Abs(y - _down.Y) <= Dp(24))
            {
                Place(Tool.Value, _down);
            }

            return;
        }

        if (_drawing is not { } mark)
        {
            return;
        }

        Move(x, y);
        _drawing = null;
        var box = mark.Box();
        bool kept = mark.Tool is MarkTool.Pen or MarkTool.Marker || Math.Max(box.Width(), box.Height()) >= Dp(6); // a pen dot stays
        if (kept)
        {
            Add(mark);
        }
        else
        {
            Changed?.Invoke();
        }
    }

    public void Cancel()
    {
        _drawing = null;
        Changed?.Invoke();
    }

    public void Add(Mark mark)
    {
        Items.Add(mark);
        if (mark.Tool == MarkTool.Blur && mark.Patch is null)
        {
            MakeBlur(mark);
        }

        Changed?.Invoke();
    }

    /// <summary>Takes the last mark off; false if there was none.</summary>
    public bool Undo()
    {
        if (Items.Count == 0)
        {
            return false;
        }

        Items.RemoveAt(Items.Count - 1);
        Changed?.Invoke();
        return true;
    }

    public List<Mark> Snapshot() => [.. Items];

    public void Restore(List<Mark> marks)
    {
        Items.Clear();
        Items.AddRange(marks);
        Changed?.Invoke();
    }

    public void Draw(Canvas canvas, bool saving = false)
    {
        foreach (var mark in Items)
        {
            mark.Draw(canvas, saving);
        }

        _drawing?.Draw(canvas, saving);
    }

    /// <summary>Waits for the blurs still being made.</summary>
    public Task Ready() => Task.WhenAll(Items.Select(mark => mark.Making ?? Task.CompletedTask).ToArray());

    /// <summary>The picture with the marks drawn in (the marks are placed from <paramref name="x"/>, <paramref name="y"/>), for Save, Copy, Share and Print.</summary>
    public async Task<Bitmap> FlattenAsync(PixelBuffer picture, int x, int y)
    {
        await Ready();
        var bitmap = await Task.Run(() => QShotUi.ToBitmap(picture));
        if (Items.Count > 0)
        {
            using var canvas = new Canvas(bitmap);
            canvas.Translate(-x, -y);
            Draw(canvas, saving: true);
        }

        return bitmap;
    }

    /// <summary>
    /// Marks drawn on the area before a long screenshot started, moved to where their content ended up in it: as on
    /// Windows, with the first frame's placement (a sticky header stays at the top, the rest moves with the page). A blur
    /// or a blacked-out box is cut where a sticky header or footer begins or ends, and each piece goes with its own rows,
    /// so everything it covered stays covered.
    /// </summary>
    public static IEnumerable<Mark> Place(CarriedMarks carried, FramePlacement placement)
    {
        var area = carried.Area;
        foreach (var mark in carried.Marks)
        {
            if (mark.Tool is MarkTool.Blur or MarkTool.Redact)
            {
                var box = mark.Box();
                foreach (var piece in placement.Split(box.Top - area.Y, box.Bottom - area.Y))
                {
                    float left = box.Left - area.X + piece.Dx;
                    yield return mark.Over(new RectF(left, (float)piece.Start + piece.Dy, left + box.Width(), (float)piece.End + piece.Dy));
                }

                continue;
            }

            var (dx, dy) = placement.OffsetAt(mark.First.Y - area.Y);
            yield return mark.Moved(dx - area.X, dy - area.Y);
        }
    }

    private void Place(MarkTool tool, PointF at)
    {
        if (tool == MarkTool.Steps)
        {
            int number = Items.Count(mark => mark.Tool == MarkTool.Steps) + 1;
            Add(new Mark { Tool = MarkTool.Steps, Color = Color, Size = SizeFor(tool), Points = [at], Number = number });
            return;
        }

        int color = Color;
        AskForText?.Invoke(at, words =>
        {
            if (!string.IsNullOrWhiteSpace(words))
            {
                Add(new Mark { Tool = MarkTool.Text, Color = color, Size = SizeFor(MarkTool.Text), Points = [at], Text = words.TrimEnd() });
            }
        });
    }

    /// <summary>The Windows editor's sizes (pen 6 px, marker 20, shapes 5, text 22, steps 30) on the phone's pixels.</summary>
    private float SizeFor(MarkTool tool) => tool switch
    {
        MarkTool.Pen or MarkTool.Arrow or MarkTool.Line => Dp(3),
        MarkTool.Marker => Dp(10),
        MarkTool.Box or MarkTool.Circle => Dp(2.5f),
        MarkTool.Text => Dp(20),
        MarkTool.Steps => Dp(28),
        _ => 0,
    };

    /// <summary>Makes the blur off the main thread, with the Windows app's blur (at its strength, for the phone's pixels).</summary>
    private async void MakeBlur(Mark mark)
    {
        var done = new TaskCompletionSource();
        mark.Making = done.Task;
        var box = mark.Box();
        var picture = _picture;
        int strength = Math.Max(6, (int)Dp(6));
        try
        {
            var (patch, area) = await Task.Run(() =>
            {
                var blur = new ObscureAnnotation(new RectD(box.Left, box.Top, box.Width(), box.Height()), ObscureMode.Blur, strength, ArgbColor.Black);
                var pixels = ObscureRenderer.RenderPatch(blur, picture);
                return (pixels is null ? null : QShotUi.ToBitmap(pixels), ObscureRenderer.TargetArea(blur, picture));
            });
            mark.Patch = patch;
            mark.PatchArea = area;
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Error(Tag, ex.ToString());
            Changed?.Invoke(); // drawn as a solid box now
        }
        finally
        {
            done.TrySetResult();
        }
    }

    private float Dp(float dp) => dp * _context.Resources!.DisplayMetrics!.Density;
}
