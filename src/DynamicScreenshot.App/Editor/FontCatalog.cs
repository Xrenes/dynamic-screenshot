using System.Windows.Controls;
using System.Windows.Media;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor;

/// <summary>Fonts offered for text annotations: a curated list, limited to the fonts installed on this PC.</summary>
internal static class FontCatalog
{
    private const double PreviewFontSize = 14;

    private static readonly string[] Preferred =
    [
        "Segoe UI", "Arial", "Arial Black", "Bahnschrift", "Calibri", "Cambria", "Candara", "Cascadia Code",
        "Comic Sans MS", "Consolas", "Courier New", "Franklin Gothic Medium", "Gabriola", "Georgia", "Impact",
        "Ink Free", "Lucida Console", "Palatino Linotype", "Segoe Print", "Segoe Script", "Tahoma",
        "Times New Roman", "Trebuchet MS", "Verdana",
    ];

    private static readonly Lazy<IReadOnlyList<string>> Installed = new(LoadInstalled);

    /// <summary>The installed fonts from the list, plus <paramref name="current"/> when it is a different font.</summary>
    public static IReadOnlyList<string> Choices(string current)
    {
        var installed = Installed.Value;
        return string.IsNullOrWhiteSpace(current) || installed.Contains(current, StringComparer.OrdinalIgnoreCase)
            ? installed
            : [current, .. installed];
    }

    /// <summary>A dark drop-down of fonts, each name shown in its own typeface.</summary>
    public static ComboBox CreatePicker(string current, Action<string> picked)
    {
        ArgumentNullException.ThrowIfNull(picked);
        var box = new ComboBox { MaxDropDownHeight = 300, FontFamily = new FontFamily(current) };
        foreach (string name in Choices(current))
        {
            var item = new ComboBoxItem { Content = name, Tag = name, FontFamily = new FontFamily(name), FontSize = PreviewFontSize };
            box.Items.Add(item);
            if (string.Equals(name, current, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedItem = item;
            }
        }

        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is ComboBoxItem { Tag: string name })
            {
                box.FontFamily = new FontFamily(name);
                picked(name);
            }
        };
        return box;
    }

    private static IReadOnlyList<string> LoadInstalled()
    {
        var installed = Fonts.SystemFontFamilies.Select(family => family.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fonts = Preferred.Where(installed.Contains).ToList();
        if (!fonts.Contains(TextAnnotation.DefaultFont, StringComparer.OrdinalIgnoreCase))
        {
            fonts.Insert(0, TextAnnotation.DefaultFont);
        }

        return fonts;
    }
}
