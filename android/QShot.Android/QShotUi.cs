using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Widget;
using DynamicScreenshot.Core.Imaging;

namespace QShot.Android;

/// <summary>
/// The Windows capture overlay's look, for Android: its colours, the dark rounded bars with icon buttons, the red
/// (accent) button, the small pill for the size, and the frame around the area: a white line on a dark halo.
/// </summary>
internal static class QShotUi
{
    public const int Overlay = unchecked((int)0xF01B1D24);
    public const int BorderStrong = unchecked((int)0xFF3A3F4C);
    public const int Text = unchecked((int)0xFFECEEF3);
    public const int Accent = unchecked((int)0xFFB3242B);
    public const int AccentPressed = unchecked((int)0xFF951C22);
    public const int Pressed = unchecked((int)0xFF343A47);
    public const int Canvas = unchecked((int)0xFF0D0E12);
    public const int Dim = 0x59000000;                     // a light dim (35 %) around the area
    public const int Halo = unchecked((int)0x99000000);    // keeps the white line visible on light pages
    public const int TextSecondary = unchecked((int)0xFFA3A9B7);

    // The phone bar's design: a slate bar, Start green, Stop red, Locked orange, grey when a button can't be used.
    public const int BarFill = unchecked((int)0xFF2A2E3B);
    public const int BarBorder = unchecked((int)0xFF3A3F4F);
    public const int Green = unchecked((int)0xFF4FD1A1);
    public const int Salmon = unchecked((int)0xFFF2716A);
    public const int Orange = unchecked((int)0xFFF5A73B);
    public const int Grey = unchecked((int)0xFF6B7080);

    // The Windows editor's colours for marks (Editor/ToolOptions.cs, Palette.Markup), red first, as there.
    public const int MarkRed = unchecked((int)0xFFFF453A);
    public const int MarkYellow = unchecked((int)0xFFFFD60A);
    public const int MarkBlack = unchecked((int)0xFF141416);
    public static readonly int[] MarkColors =
    [
        MarkRed, unchecked((int)0xFFFF9F0A), MarkYellow, unchecked((int)0xFF30D158),
        unchecked((int)0xFF0A84FF), unchecked((int)0xFFBF5AF2), unchecked((int)0xFFFFFFFF), MarkBlack,
    ];

    public static Typeface SemiBold { get; } = Typeface.Create(Typeface.Default, 600, false)!;

    public static int Dp(Context context, float dp) => (int)Math.Round(dp * context.Resources!.DisplayMetrics!.Density);

    /// <summary>A bar like the overlay's: dark, rounded, with a thin border and a shadow.</summary>
    public static LinearLayout Bar(Context context)
    {
        var bar = new LinearLayout(context) { Orientation = global::Android.Widget.Orientation.Horizontal, Elevation = Dp(context, 6) };
        bar.SetGravity(GravityFlags.CenterVertical);
        bar.Background = Rounded(context, Overlay, 12, BorderStrong);
        int pad = Dp(context, 4);
        bar.SetPadding(pad, pad, pad, pad);
        return bar;
    }

    /// <summary>A square icon button on a bar; its name is what TalkBack says.</summary>
    public static ImageButton IconButton(Context context, int icon, string name, Action click)
    {
        var button = new ImageButton(context) { ContentDescription = name };
        button.SetImageResource(icon);
        button.ImageTintList = ColorStateList.ValueOf(new Color(Text));
        button.SetScaleType(ImageView.ScaleType.Center);
        button.Background = Pressable(context, null);
        button.SetPadding(0, 0, 0, 0);
        button.LayoutParameters = new LinearLayout.LayoutParams(Dp(context, 44), Dp(context, 44)) { MarginStart = Dp(context, 1), MarginEnd = Dp(context, 1) };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A button with an icon and a word (Locked, Done); the accent one is red.</summary>
    public static TextView TextButton(Context context, int icon, string text, bool accent, Action click)
    {
        var button = new TextView(context) { Text = text, Clickable = true, Focusable = true, Gravity = GravityFlags.Center, Typeface = SemiBold };
        button.SetTextColor(accent ? Color.White : new Color(Text));
        button.SetTextSize(ComplexUnitType.Sp, 13);
        var glyph = context.GetDrawable(icon)!.Mutate()!;
        glyph.SetTint(accent ? unchecked((int)0xFFFFFFFF) : Text);
        glyph.SetBounds(0, 0, Dp(context, 18), Dp(context, 18));
        button.SetCompoundDrawablesRelative(glyph, null, null, null);
        button.CompoundDrawablePadding = Dp(context, 6);
        button.SetPadding(Dp(context, 11), 0, Dp(context, 13), 0);
        button.Background = Pressable(context, accent ? Accent : null);
        button.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(context, 44)) { MarginStart = Dp(context, 1), MarginEnd = Dp(context, 1) };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>The thin upright line between groups of buttons.</summary>
    public static View Divider(Context context)
    {
        var line = new View(context);
        line.SetBackgroundColor(new Color(BorderStrong));
        line.LayoutParameters = new LinearLayout.LayoutParams(Math.Max(1, Dp(context, 1)), Dp(context, 22)) { MarginStart = Dp(context, 5), MarginEnd = Dp(context, 5) };
        return line;
    }

    /// <summary>The small dark pill the overlay shows the size in.</summary>
    public static TextView Pill(Context context, string text)
    {
        var pill = new TextView(context) { Text = text, Typeface = SemiBold, Elevation = Dp(context, 4) };
        pill.SetTextColor(new Color(Text));
        pill.SetTextSize(ComplexUnitType.Sp, 12);
        pill.Background = Rounded(context, Overlay, 7, BorderStrong);
        pill.SetPadding(Dp(context, 9), Dp(context, 4), Dp(context, 9), Dp(context, 4));
        return pill;
    }

    public static GradientDrawable Rounded(Context context, int color, float radiusDp, int? border = null)
    {
        var shape = new GradientDrawable();
        shape.SetColor(color);
        shape.SetCornerRadius(Dp(context, radiusDp));
        if (border is int stroke)
        {
            shape.SetStroke(Math.Max(1, Dp(context, 1)), new Color(stroke));
        }

        return shape;
    }

    /// <summary>A round swatch of a colour, with a light ring so black and white show on the dark bar.</summary>
    public static GradientDrawable Swatch(Context context, int color, int sizeDp, bool chosen = false)
    {
        var swatch = new GradientDrawable();
        swatch.SetShape(ShapeType.Oval);
        swatch.SetColor(color);
        swatch.SetStroke(Dp(context, chosen ? 3 : 1.5f), new Color(chosen ? unchecked((int)0xFFFFFFFF) : Text));
        swatch.SetSize(Dp(context, sizeDp), Dp(context, sizeDp));
        return swatch;
    }

    /// <summary>A button's background: its colour (none for the plain ones), with a ripple when it is touched.</summary>
    private static Drawable Pressable(Context context, int? color)
    {
        var pressed = color is null ? Pressed : AccentPressed;
        var content = color is int fill ? Rounded(context, fill, 8) : null;
        return new RippleDrawable(ColorStateList.ValueOf(new Color(pressed)), content, Rounded(context, unchecked((int)0xFFFFFFFF), 8));
    }

    /// <summary>The paint for the frame's dark halo and for its white line.</summary>
    public static (Paint Halo, Paint Line) FramePaints(Context context) => (Stroke(Halo, Dp(context, 5)), Stroke(unchecked((int)0xFFFFFFFF), Dp(context, 2)));

    /// <summary>
    /// Where the frame is drawn: just outside the area, so the line never covers what is kept. The halo (the paint's
    /// width) starts right at the area's edge and the white line runs along its middle.
    /// </summary>
    public static RectF FrameAround(Context context, PixelRect area)
    {
        float half = Dp(context, 5) / 2f;
        return new RectF(area.X - half, area.Y - half, area.Right + half, area.Bottom + half);
    }

    public static Paint Stroke(int color, float width)
    {
        var paint = new Paint(PaintFlags.AntiAlias) { Color = new Color(color), StrokeWidth = width, StrokeJoin = Paint.Join.Miter };
        paint.SetStyle(Paint.Style.Stroke);
        return paint;
    }

    public static Paint Fill(int color) => new(PaintFlags.AntiAlias) { Color = new Color(color) };

    /// <summary>
    /// Copies QShot's pixels (0xAARRGGBB, as Android's ARGB_8888 takes them) into a bitmap, a few rows at a time so a
    /// long screenshot doesn't need two more copies of itself in memory.
    /// </summary>
    public static Bitmap ToBitmap(PixelBuffer picture, int fromRow = 0, int rows = -1)
    {
        if (rows < 0)
        {
            rows = picture.Height - fromRow;
        }

        var bitmap = Bitmap.CreateBitmap(picture.Width, rows, Bitmap.Config.Argb8888!)!;
        const int Chunk = 128;
        var buffer = new int[picture.Width * Math.Min(Chunk, rows)];
        for (int y = 0; y < rows; y += Chunk)
        {
            int count = Math.Min(Chunk, rows - y);
            for (int r = 0; r < count; r++)
            {
                picture.GetRow(fromRow + y + r).CopyTo(buffer.AsSpan(r * picture.Width, picture.Width));
            }

            bitmap.SetPixels(buffer, 0, picture.Width, 0, y, picture.Width, count);
        }

        return bitmap;
    }

    /// <summary>Clamps without throwing when the range is empty (it then gives the low end).</summary>
    public static int Clamp(int value, int low, int high) => high < low ? low : Math.Min(Math.Max(value, low), high);

    public static void Toast(Context context, string text) =>
        global::Android.Widget.Toast.MakeText(context, text, ToastLength.Short)!.Show();
}
