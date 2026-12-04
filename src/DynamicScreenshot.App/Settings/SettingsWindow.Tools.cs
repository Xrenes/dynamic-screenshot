using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicScreenshot.App.Controls;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Settings;

/// <summary>The Editor &amp; tools page: which tools the toolbar shows, and the style new annotations start with.</summary>
internal partial class SettingsWindow
{
    private const double PreviewMaxFontSize = 40;
    private const string PreviewText = "Sample text";

    private readonly Dictionary<EditorTool, CheckBox> _toolToggles = [];
    private readonly Dictionary<string, CheckBox> _shareToggles = [];
    private ArgbColor _color = AppSettings.DefaultAnnotationColor;
    private string _font = TextAnnotation.DefaultFont;

    /// <summary>The toggle that shows or hides a tool (Select has none: it is always shown).</summary>
    internal CheckBox? ToolToggle(EditorTool tool) => _toolToggles.GetValueOrDefault(tool);

    private void PopulateEditorDefaults(AppSettings settings)
    {
        BuildToolList(settings.HiddenTools);
        BuildShareList(settings.ShareTargets);
        _color = settings.AnnotationColor;
        BuildColorSwatches();
        _font = settings.TextFont;
        FontHost.Content = FontCatalog.CreatePicker(_font, font =>
        {
            _font = font;
            UpdateTextPreview();
        });
        TextSizeSlider.Value = settings.TextSize;
        StylePlain.IsChecked = settings.TextStyle == TextStyle.Plain;
        StyleLabel.IsChecked = settings.TextStyle == TextStyle.Label;
        StyleOutline.IsChecked = settings.TextStyle == TextStyle.Outline;
        StyleShadow.IsChecked = settings.TextStyle == TextStyle.Shadow;
        UpdateTextPreview();
    }

    private AppSettings WithEditorDefaults(AppSettings settings) => settings with
    {
        HiddenTools = EditorToolSet.Of(_toolToggles.Where(pair => pair.Value.IsChecked != true).Select(pair => pair.Key)),
        AnnotationColor = _color,
        TextFont = _font,
        TextSize = Math.Round(TextSizeSlider.Value),
        TextStyle = SelectedTextStyle(),
        ShareTargets = string.Join(",", _shareToggles.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key)),
    };

    /// <summary>One row per place to share to: its badge, name and a show/hide switch.</summary>
    private void BuildShareList(string shown)
    {
        ShareList.Children.Clear();
        _shareToggles.Clear();
        var on = Services.ShareTargets.Shown(shown).Select(t => t.Id).ToHashSet();
        foreach (var target in Services.ShareTargets.All)
        {
            var row = new Grid { Margin = new Thickness(8, 5, 12, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = ShareIcon.Create(target, 26);
            icon.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(icon);
            row.Children.Add(Cell(new TextBlock { Text = target.Name, Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }, 1));
            var toggle = new CheckBox { Style = (Style)FindResource("ToggleSwitch"), IsChecked = on.Contains(target.Id), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(toggle, $"Show {target.Name} under Share");
            _shareToggles[target.Id] = toggle;
            row.Children.Add(Cell(toggle, 2));
            ShareList.Children.Add(row);
        }
    }

    /// <summary>One row per tool: icon, name, shortcut key and a show/hide switch.</summary>
    private void BuildToolList(EditorToolSet hidden)
    {
        ToolList.Children.Clear();
        _toolToggles.Clear();
        foreach (var info in ToolCatalog.All)
        {
            var row = new Grid { Margin = new Thickness(8, 5, 12, 5), ToolTip = info.Description };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(new IconGlyph
            {
                Data = (Geometry)FindResource(info.IconKey),
                IconSize = 18,
                Foreground = (Brush)FindResource("Brush.TextSecondary"),
                VerticalAlignment = VerticalAlignment.Center,
            });
            row.Children.Add(Cell(new TextBlock { Text = info.Name, Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }, 1));
            row.Children.Add(Cell(new Border
            {
                Style = (Style)FindResource("KeyBadge"),
                Margin = new Thickness(0, 0, 10, 0),
                Child = new TextBlock { Text = info.ShortcutText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            }, 2));

            if (info.Tool == EditorTool.Select)
            {
                row.Children.Add(Cell(new TextBlock { Text = "Always", Foreground = (Brush)FindResource("Brush.TextMuted"), VerticalAlignment = VerticalAlignment.Center }, 3));
            }
            else
            {
                var toggle = new CheckBox
                {
                    Style = (Style)FindResource("ToggleSwitch"),
                    IsChecked = !hidden.Contains(info.Tool),
                    Tag = info.Tool.ToString(),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                AutomationProperties.SetName(toggle, $"Show {info.Name}");
                _toolToggles[info.Tool] = toggle;
                row.Children.Add(Cell(toggle, 3));
            }

            ToolList.Children.Add(row);
        }
    }

    private static UIElement Cell(UIElement element, int column)
    {
        Grid.SetColumn(element, column);
        return element;
    }

    private void OnShowAllTools(object sender, RoutedEventArgs e)
    {
        foreach (var toggle in _toolToggles.Values)
        {
            toggle.IsChecked = true;
        }
    }

    private void BuildColorSwatches()
    {
        ColorSwatches.Children.Clear();
        foreach (var color in Palette.Markup)
        {
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("Swatch"),
                Background = AnnotationPainter.BrushFor(color),
                IsChecked = color == _color,
                ToolTip = color.ToString(),
                GroupName = "DefaultColor",
            };
            swatch.Checked += (_, _) =>
            {
                _color = color;
                UpdateTextPreview();
            };
            ColorSwatches.Children.Add(swatch);
        }
    }

    private TextStyle SelectedTextStyle() =>
        StyleLabel.IsChecked == true ? TextStyle.Label
        : StyleOutline.IsChecked == true ? TextStyle.Outline
        : StyleShadow.IsChecked == true ? TextStyle.Shadow
        : TextStyle.Plain;

    private void OnTextStyleChanged(object sender, RoutedEventArgs e) => UpdateTextPreview();

    /// <summary>Draws a sample with the chosen color, font and style, exactly as the editor will.</summary>
    private void UpdateTextPreview()
    {
        if (TextPreview is null || TextSizeValue is null || StyleLabel is null)
        {
            return; // raised while the window is still being built
        }

        double size = Math.Round(TextSizeSlider.Value);
        TextSizeValue.Text = $"{size} px";
        TextPreview.Annotation = new TextAnnotation(new PointD(0, 0), PreviewText, _color, Math.Min(size, PreviewMaxFontSize), Bold: true, SelectedTextStyle())
        {
            FontFamily = _font,
        };
    }
}
