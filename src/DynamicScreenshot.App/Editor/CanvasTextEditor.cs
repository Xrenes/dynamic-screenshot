using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// The in-place text box for typing or changing a text mark, shared by the editor and the capture overlay. It sits
/// on the drawing layer (image pixels) right where the mark will be, styled like the finished mark.
/// </summary>
internal static class CanvasTextEditor
{
    private const double TextBoxInset = 2; // TextBox draws its text 2px in from its edge

    /// <summary>The new text mark the text tool starts from, in the current text options.</summary>
    public static TextAnnotation NewMark(ToolOptions options, PointD position)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new TextAnnotation(position, string.Empty, options.TextColor, options.FontSize, options.TextBold, options.TextStyle)
        {
            FontFamily = options.TextFont,
            Italic = options.TextItalic,
        };
    }

    /// <summary>A text box styled like <paramref name="template"/>, placed over its origin; it takes the focus once shown.</summary>
    public static TextBox Create(TextAnnotation template, Style style)
    {
        ArgumentNullException.ThrowIfNull(template);
        var textBrush = AnnotationPainter.TextBrush(template);
        var box = new TextBox
        {
            Style = style,
            Text = template.Text,
            FontFamily = AnnotationPainter.FontFamilyFor(template.FontFamily),
            FontWeight = template.Bold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = template.Italic ? FontStyles.Italic : FontStyles.Normal,
            Foreground = textBrush,
            CaretBrush = textBrush,
            Background = template.HasBackground ? AnnotationPainter.BrushFor(template.Color) : new SolidColorBrush(Color.FromArgb(48, 0, 0, 0)),
        };
        Resize(box, template);

        // Focus only once the box is in the visual tree; focusing earlier silently fails and typed
        // letters would be taken as tool shortcuts instead.
        box.Loaded += (_, _) =>
        {
            box.Focus();
            Keyboard.Focus(box);
            box.CaretIndex = box.Text.Length;
        };
        return box;
    }

    /// <summary>
    /// Sizes and places an open box for its mark's font size (set when the box opens, and again when the mouse wheel
    /// changes the size while typing). The label style's padding grows with the size.
    /// </summary>
    public static void Resize(TextBox box, TextAnnotation template)
    {
        ArgumentNullException.ThrowIfNull(box);
        ArgumentNullException.ThrowIfNull(template);
        double pad = AnnotationPainter.TextPadding(template);
        box.FontSize = template.FontSize;
        box.Padding = new Thickness(pad);
        Canvas.SetLeft(box, template.Origin.X - pad - TextBoxInset);
        Canvas.SetTop(box, template.Origin.Y - pad);
    }

    /// <summary>
    /// What finishing the box does to the document: adds, changes or removes the mark, or nothing. A changed mark may
    /// differ in its words or in its size (the mouse wheel sizes the text while typing).
    /// </summary>
    public static EditorDocument Apply(EditorDocument document, TextAnnotation template, bool isNew, string typed)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(template);
        string text = (typed ?? string.Empty).TrimEnd();
        if (isNew)
        {
            return text.Length > 0 ? document.Add(template with { Text = text }) : document;
        }

        if (text.Length == 0)
        {
            return document.Remove(template.Id);
        }

        var changed = template with { Text = text };
        return document.Find(template.Id) is { } existing && !existing.Equals(changed) ? document.Replace(changed) : document;
    }
}
