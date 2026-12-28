using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DynamicScreenshot.App.Controls;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// Builds the compact option panel that opens beside a tool icon (colors, size, style, font, sticker).
/// Changes apply to the next annotation drawn with that tool. <paramref name="refresh"/> rebuilds the open
/// panel when one choice changes others (picking a sticker also picks its color).
/// </summary>
internal sealed class FlyoutBuilder(Func<ToolOptions> read, Action<ToolOptions> write, Action<EditorTool> refresh)
{
    private const double StampPreviewSize = 26;

    /// <summary>Colors picked earlier with the color picker, shown after the standard ones.</summary>
    public Func<IReadOnlyList<ArgbColor>> CustomColors { get; init; } = () => [];

    /// <summary>Keeps a color picked with the color picker for next time.</summary>
    public Action<ArgbColor>? AddCustomColor { get; init; }

    /// <summary>Any color picked in a panel (for recoloring the mark picked with Select).</summary>
    public Action<ArgbColor>? ColorPicked { get; init; }

    /// <summary>The color of the mark picked with Select, if any: the panel shows it as the current color.</summary>
    public Func<ArgbColor?>? SelectedColor { get; init; }

    public FrameworkElement? Build(EditorTool tool) => tool switch
    {
        EditorTool.Pen => Panel(
            "Pen",
            Colors(Palette.Markup, o => o.PenColor, (o, c) => o with { PenColor = c }),
            Slider("Thickness", ToolSizes.Pen, o => o.PenThickness, (o, v) => o with { PenThickness = v })),
        EditorTool.Highlighter => Panel(
            "Highlighter",
            Colors(Palette.Highlight, o => o.HighlighterColor, (o, c) => o with { HighlighterColor = c }),
            Slider("Thickness", ToolSizes.Highlighter, o => o.HighlighterThickness, (o, v) => o with { HighlighterThickness = v }),
            Note("Hold Shift for a straight line.")),
        EditorTool.Arrow => Panel(
            "Arrow",
            Colors(Palette.Markup, o => o.ArrowColor, (o, c) => o with { ArrowColor = c }),
            Slider("Thickness", ToolSizes.Arrow, o => o.ArrowThickness, (o, v) => o with { ArrowThickness = v }),
            Segments([("One head", false), ("Both ends", true)], o => o.ArrowDoubleHeaded, (o, v) => o with { ArrowDoubleHeaded = v }),
            Toggle("Dashed", o => o.ArrowDashed, (o, v) => o with { ArrowDashed = v })),
        EditorTool.Shape => Panel(
            "Shape",
            Segments([("Rectangle", ShapeChoice.Rectangle), ("Ellipse", ShapeChoice.Ellipse), ("Line", ShapeChoice.Line)], o => o.Shape, (o, v) => o with { Shape = v }),
            Colors(Palette.Markup, o => o.ShapeColor, (o, c) => o with { ShapeColor = c }),
            Slider("Thickness", ToolSizes.Shape, o => o.ShapeThickness, (o, v) => o with { ShapeThickness = v }),
            Toggle("Fill", o => o.ShapeFilled, (o, v) => o with { ShapeFilled = v }),
            Toggle("Dashed", o => o.ShapeDashed, (o, v) => o with { ShapeDashed = v })),
        EditorTool.Text => Panel(
            "Text",
            Colors(Palette.Markup, o => o.TextColor, (o, c) => o with { TextColor = c }),
            Labeled("Font", FontCatalog.CreatePicker(read().TextFont, font => write(read() with { TextFont = font }))),
            Slider("Size", ToolSizes.Text, o => o.FontSize, (o, v) => o with { FontSize = v }),
            Segments([("Plain", TextStyle.Plain), ("Label", TextStyle.Label), ("Outline", TextStyle.Outline), ("Shadow", TextStyle.Shadow)], o => o.TextStyle, (o, v) => o with { TextStyle = v }),
            Toggle("Bold", o => o.TextBold, (o, v) => o with { TextBold = v }),
            Toggle("Italic", o => o.TextItalic, (o, v) => o with { TextItalic = v })),
        EditorTool.Step => Panel(
            "Numbered step",
            Colors(Palette.Markup, o => o.StepColor, (o, c) => o with { StepColor = c }),
            Slider("Size", ToolSizes.Step, o => o.StepSize, (o, v) => o with { StepSize = v })),
        EditorTool.Stamp => Panel(
            "Stickers",
            Stamps(),
            Colors(Palette.Stickers, o => o.StampColor, (o, c) => o with { StampColor = c }),
            Slider("Size", ToolSizes.Stamp, o => o.StampSize, (o, v) => o with { StampSize = v }),
            Note("Click on the screenshot to place the sticker.")),
        EditorTool.Spotlight => Panel(
            "Spotlight",
            Segments([("Rectangle", ShapeKind.Rectangle), ("Ellipse", ShapeKind.Ellipse)], o => o.SpotlightShape, (o, v) => o with { SpotlightShape = v }),
            Slider("Dim the rest", 15, 90, o => Math.Round(o.SpotlightDim * 100), (o, v) => o with { SpotlightDim = v / 100 }, "%"),
            Note("Drag over what matters: it stays bright and everything else is dimmed. Hold Shift for a square or circle.")),
        EditorTool.Blur => Panel(
            "Blur",
            Segments([("Blur", ObscureMode.Blur), ("Pixelate", ObscureMode.Pixelate)], o => o.BlurMode, (o, v) => o with { BlurMode = v }),
            Slider("Strength", ToolSizes.Blur, o => o.BlurStrength, (o, v) => o with { BlurStrength = (int)Math.Round(v) }),
            Note("Blur and pixelation can sometimes be undone. Use Redact for passwords and personal data.")),
        EditorTool.Redact => Panel(
            "Redact",
            Colors(Palette.Redaction, o => o.RedactColor, (o, c) => o with { RedactColor = c }),
            Note("Covers the area with a solid color. The original pixels are removed from saved files.")),
        _ => null,
    };

    /// <summary>One color for every drawing tool at once (Lightshot's color button, when no tool is picked).</summary>
    public FrameworkElement BuildColor() => Panel(
        "Color",
        Colors(Palette.Markup, o => o.PenColor, (o, c) => o.WithColor(c)),
        Note("Used by the pen, line, arrow, shapes, text and steps."));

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

    private static StackPanel Labeled(string label, UIElement content)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = label, Foreground = Brush("Brush.TextSecondary"), Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(content);
        return stack;
    }

    private UIElement Colors(IReadOnlyList<ArgbColor> colors, Func<ToolOptions, ArgbColor> get, Func<ToolOptions, ArgbColor, ToolOptions> set)
    {
        var stack = new StackPanel();
        var row = new WrapPanel();
        stack.Children.Add(row);
        var current = SelectedColor?.Invoke() ?? get(read());

        RadioButton Swatch(ArgbColor color)
        {
            var swatch = new RadioButton
            {
                Style = Style("Swatch"),
                Background = AnnotationPainter.BrushFor(color),
                IsChecked = color == current,
                ToolTip = color.ToString(),
                Tag = color,
            };
            System.Windows.Automation.AutomationProperties.SetName(swatch, color.ToString());

            // Click, not Checked: picking the color that is already lit still recolors a newly selected mark.
            swatch.Click += (_, _) => Pick(color);
            return swatch;
        }

        void Pick(ArgbColor color)
        {
            write(set(read(), color));
            ColorPicked?.Invoke(color);
        }

        foreach (var color in colors)
        {
            row.Children.Add(Swatch(color));
        }

        foreach (var color in CustomColors().Where(c => !colors.Contains(c)))
        {
            row.Children.Add(Swatch(color));
        }

        // The picker's button stays last; each color picked with it joins the row just before it.
        var add = new Button { Style = Style("SwatchAdd"), ToolTip = "Pick any color" };
        System.Windows.Automation.AutomationProperties.SetName(add, "Pick any color");
        row.Children.Add(add);
        ColorPickerPanel? picker = null;
        add.Click += (_, _) =>
        {
            if (picker is not null)
            {
                stack.Children.Remove(picker);
                picker = null;
                return;
            }

            picker = new ColorPickerPanel(SelectedColor?.Invoke() ?? get(read())) { Margin = new Thickness(0, 10, 0, 0) };
            picker.Picked += (_, color) =>
            {
                AddCustomColor?.Invoke(color);
                var existing = row.Children.OfType<RadioButton>().FirstOrDefault(b => b.Tag is ArgbColor kept && kept == color);
                if (existing is null)
                {
                    existing = Swatch(color);
                    row.Children.Insert(row.Children.Count - 1, existing);
                }

                existing.IsChecked = true;
                Pick(color);
                stack.Children.Remove(picker);
                picker = null;
            };
            stack.Children.Add(picker);
            picker.HexBox.Focus();
            picker.HexBox.SelectAll();
        };

        return stack;
    }

    /// <summary>The sticker symbols, each shown as it will look; picking one also picks its color.</summary>
    private UIElement Stamps()
    {
        var grid = new WrapPanel();
        var current = read().StampSymbol;
        foreach (var info in StampCatalog.All)
        {
            var choice = new RadioButton
            {
                Style = Style("StampChoice"),
                Content = new AnnotationPreview { Annotation = new StampAnnotation(new PointD(0, 0), info.Symbol, info.Color, StampPreviewSize) },
                ToolTip = info.Name,
                Tag = info.Symbol.ToString(),
                IsChecked = info.Symbol == current,
            };
            choice.Checked += (_, _) =>
            {
                write(read() with { StampSymbol = info.Symbol, StampColor = info.Color });
                refresh(EditorTool.Stamp);
            };
            grid.Children.Add(choice);
        }

        return grid;
    }

    private UIElement Slider(string label, SizeRange range, Func<ToolOptions, double> get, Func<ToolOptions, double, ToolOptions> set) =>
        Slider(label, range.Minimum, range.Maximum, get, set);

    private UIElement Slider(string label, double minimum, double maximum, Func<ToolOptions, double> get, Func<ToolOptions, double, ToolOptions> set, string unit = "")
    {
        var value = new TextBlock { Foreground = Brush("Brush.TextSecondary"), HorizontalAlignment = HorizontalAlignment.Right };
        var header = new Grid();
        header.Children.Add(new TextBlock { Text = label, Foreground = Brush("Brush.TextSecondary") });
        header.Children.Add(value);

        var slider = new Slider { Minimum = minimum, Maximum = maximum, Value = get(read()), Margin = new Thickness(0, 4, 0, 0) };
        value.Text = Format(slider.Value) + unit;
        slider.ValueChanged += (_, e) =>
        {
            value.Text = Format(e.NewValue) + unit;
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
                Padding = new Thickness(8, 4, 8, 4),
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
