using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// Builds the compact option panel that opens beside a tool icon (colors, size, style).
/// Changes apply to the next annotation drawn with that tool.
/// </summary>
internal sealed class FlyoutBuilder(Func<ToolOptions> read, Action<ToolOptions> write)
{
    public FrameworkElement? Build(EditorTool tool) => tool switch
    {
        EditorTool.Pen => Panel(
            "Pen",
            Colors(Palette.Markup, o => o.PenColor, (o, c) => o with { PenColor = c }),
            Slider("Thickness", 1, 24, o => o.PenThickness, (o, v) => o with { PenThickness = v })),
        EditorTool.Highlighter => Panel(
            "Highlighter",
            Colors(Palette.Highlight, o => o.HighlighterColor, (o, c) => o with { HighlighterColor = c }),
            Slider("Thickness", 6, 48, o => o.HighlighterThickness, (o, v) => o with { HighlighterThickness = v }),
            Note("Hold Shift for a straight line.")),
        EditorTool.Arrow => Panel(
            "Arrow",
            Colors(Palette.Markup, o => o.ArrowColor, (o, c) => o with { ArrowColor = c }),
            Slider("Thickness", 1, 16, o => o.ArrowThickness, (o, v) => o with { ArrowThickness = v })),
        EditorTool.Shape => Panel(
            "Shape",
            Segments([("Rectangle", ShapeChoice.Rectangle), ("Ellipse", ShapeChoice.Ellipse), ("Line", ShapeChoice.Line)], o => o.Shape, (o, v) => o with { Shape = v }),
            Colors(Palette.Markup, o => o.ShapeColor, (o, c) => o with { ShapeColor = c }),
            Slider("Thickness", 1, 16, o => o.ShapeThickness, (o, v) => o with { ShapeThickness = v }),
            Toggle("Fill", o => o.ShapeFilled, (o, v) => o with { ShapeFilled = v })),
        EditorTool.Text => Panel(
            "Text",
            Colors(Palette.Markup, o => o.TextColor, (o, c) => o with { TextColor = c }),
            Slider("Size", 10, 96, o => o.FontSize, (o, v) => o with { FontSize = v }),
            Toggle("Bold", o => o.TextBold, (o, v) => o with { TextBold = v }),
            Toggle("Label background", o => o.TextBackground, (o, v) => o with { TextBackground = v })),
        EditorTool.Step => Panel(
            "Numbered step",
            Colors(Palette.Markup, o => o.StepColor, (o, c) => o with { StepColor = c }),
            Slider("Size", 18, 72, o => o.StepSize, (o, v) => o with { StepSize = v })),
        EditorTool.Blur => Panel(
            "Blur",
            Segments([("Blur", ObscureMode.Blur), ("Pixelate", ObscureMode.Pixelate)], o => o.BlurMode, (o, v) => o with { BlurMode = v }),
            Slider("Strength", 2, 40, o => o.BlurStrength, (o, v) => o with { BlurStrength = (int)Math.Round(v) }),
            Note("Blur and pixelation can sometimes be undone. Use Redact for passwords and personal data.")),
        EditorTool.Redact => Panel(
            "Redact",
            Colors(Palette.Redaction, o => o.RedactColor, (o, c) => o with { RedactColor = c }),
            Note("Covers the area with a solid color. The original pixels are removed from saved files.")),
        _ => null,
    };

    private static StackPanel Panel(string title, params UIElement[] parts)
    {
        var panel = new StackPanel { MinWidth = 210, MaxWidth = 250 };
        panel.Children.Add(new TextBlock { Text = title, Style = Style("FlyoutTitle") });
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] is FrameworkElement element && i > 0)
            {
                element.Margin = new Thickness(0, 12, 0, 0);
            }

            panel.Children.Add(parts[i]);
        }

        return panel;
    }

    private UIElement Colors(IReadOnlyList<ArgbColor> colors, Func<ToolOptions, ArgbColor> get, Func<ToolOptions, ArgbColor, ToolOptions> set)
    {
        var row = new WrapPanel();
        var current = get(read());
        foreach (var color in colors)
        {
            var swatch = new RadioButton
            {
                Style = Style("Swatch"),
                Background = AnnotationPainter.BrushFor(color),
                IsChecked = color == current,
                ToolTip = color.ToString(),
            };
            swatch.Checked += (_, _) => write(set(read(), color));
            row.Children.Add(swatch);
        }

        return row;
    }

    private UIElement Slider(string label, double minimum, double maximum, Func<ToolOptions, double> get, Func<ToolOptions, double, ToolOptions> set)
    {
        var value = new TextBlock { Foreground = Brush("Brush.TextSecondary"), HorizontalAlignment = HorizontalAlignment.Right };
        var header = new Grid();
        header.Children.Add(new TextBlock { Text = label, Foreground = Brush("Brush.TextSecondary") });
        header.Children.Add(value);

        var slider = new Slider { Minimum = minimum, Maximum = maximum, Value = get(read()), Margin = new Thickness(0, 4, 0, 0) };
        value.Text = Format(slider.Value);
        slider.ValueChanged += (_, e) =>
        {
            value.Text = Format(e.NewValue);
            write(set(read(), Math.Round(e.NewValue)));
        };

        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(slider);
        return stack;
    }

    private UIElement Toggle(string label, Func<ToolOptions, bool> get, Func<ToolOptions, bool, ToolOptions> set)
    {
        var toggle = new CheckBox { Content = label, Style = Style("ToggleSwitch"), IsChecked = get(read()) };
        toggle.Checked += (_, _) => write(set(read(), true));
        toggle.Unchecked += (_, _) => write(set(read(), false));
        return toggle;
    }

    private UIElement Segments<T>(IReadOnlyList<(string Label, T Value)> items, Func<ToolOptions, T> get, Func<ToolOptions, T, ToolOptions> set)
    {
        var current = get(read());
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (label, value) in items)
        {
            var segment = new RadioButton
            {
                Content = label,
                Style = Style("Segment"),
                MinWidth = 0,
                Padding = new Thickness(10, 4, 10, 4),
                IsChecked = EqualityComparer<T>.Default.Equals(value, current),
            };
            segment.Checked += (_, _) => write(set(read(), value));
            stack.Children.Add(segment);
        }

        return new Border { Style = Style("SegmentHost"), Child = stack };
    }

    private static TextBlock Note(string text) => new() { Text = text, Style = Style("HintText"), FontSize = 11.5 };

    private static string Format(double value) => Math.Round(value).ToString(CultureInfo.CurrentCulture);

    private static Style Style(string key) => (Style)Application.Current.FindResource(key);

    private static System.Windows.Media.Brush Brush(string key) => (System.Windows.Media.Brush)Application.Current.FindResource(key);
}
