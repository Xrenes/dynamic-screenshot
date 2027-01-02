using Android.Content;
using Android.Graphics;
using Android.Util;

namespace QShot.Android;

/// <summary>The two stamps of a long screenshot, as on Windows: where it begins and where it ends.</summary>
internal enum StampKind
{
    Start,
    Stop,
}

/// <summary>
/// How a stamp looks, as on Windows (StampLayer): a line across the area, green for Start and red for Stop, with its
/// badge on the side that is kept. Only what lies between the two lines goes into the long screenshot.
/// </summary>
internal sealed class StampPainter
{
    /// <summary>The Windows app's stamp colours.</summary>
    public const int StartColor = unchecked((int)0xFF16A34A);
    public const int StopColor = unchecked((int)0xFFDC2626);

    private static readonly Typeface Bold = Typeface.Create(Typeface.Default, 700, false)!;

    private readonly Paint _fill = new(PaintFlags.AntiAlias);
    private readonly Paint _edge;
    private readonly Paint _text;
    private readonly float _fontSize;
    private readonly float _thickness;

    public StampPainter(Context context)
    {
        _fontSize = TypedValue.ApplyDimension(ComplexUnitType.Sp, 11.5f, context.Resources!.DisplayMetrics);
        _thickness = Math.Max(QShotUi.Dp(context, 2), _fontSize / 6);
        _edge = QShotUi.Stroke(unchecked((int)0xFFFFFFFF), Math.Max(1f, _fontSize / 12));
        _text = new Paint(PaintFlags.AntiAlias) { Color = Color.White, TextSize = _fontSize };
        _text.SetTypeface(Bold);
    }

    /// <summary>The bar button of a stamp.</summary>
    public static string Id(StampKind kind) => kind == StampKind.Start ? "start" : "stop";

    /// <summary>A stamp across <paramref name="area"/> at <paramref name="y"/> (both in the canvas's pixels).</summary>
    public void Draw(Canvas canvas, StampKind kind, float y, RectF area)
    {
        _fill.Color = new Color(kind == StampKind.Start ? StartColor : StopColor);
        canvas.DrawRect(area.Left, y - (_thickness / 2), area.Right, y + (_thickness / 2), _fill);

        string word = kind == StampKind.Start ? "START" : "STOP";
        var metrics = _text.GetFontMetrics()!;
        float textWidth = _text.MeasureText(word), textHeight = metrics.Descent - metrics.Ascent;
        float width = textWidth + _fontSize, height = textHeight + (_fontSize / 3);
        float along = kind == StampKind.Start ? y - area.Top : y - area.Top - height; // the badge on the side that is kept
        float top = area.Top + Math.Clamp(along, 0, Math.Max(0, area.Height() - height));
        float left = Math.Max(area.Left, area.Right - width - _fontSize);
        var box = new RectF(left, top, left + width, top + height);
        float radius = _fontSize / 4;
        canvas.DrawRoundRect(box, radius, radius, _fill);
        canvas.DrawRoundRect(box, radius, radius, _edge);
        canvas.DrawText(word, left + ((width - textWidth) / 2), top + ((height - textHeight) / 2) - metrics.Ascent, _text);
    }
}
