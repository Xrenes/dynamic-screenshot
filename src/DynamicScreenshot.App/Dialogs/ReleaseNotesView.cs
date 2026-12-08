using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DynamicScreenshot.App.Controls;
using DynamicScreenshot.Core.Updates;

namespace DynamicScreenshot.App.Dialogs;

/// <summary>
/// Shows parsed release notes as a feature list: each section gets a tinted icon and its own color (new, improved,
/// fixed, heads-up), its points get matching bullets, and bold, code and links are drawn as such.
/// </summary>
internal static class ReleaseNotesView
{
    private const double IconBox = 24;
    private const double IconGap = 10;
    private const double BulletSize = 6;

    public static void Fill(Panel host, IReadOnlyList<NoteSection> sections, FrameworkElement theme, Action<string> openLink)
    {
        host.Children.Clear();
        if (sections.Count == 0)
        {
            host.Children.Add(new TextBlock
            {
                Text = "This update brings improvements and fixes. The release page has the details.",
                Foreground = Res<Brush>(theme, "Brush.TextSecondary"),
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        for (int i = 0; i < sections.Count; i++)
        {
            var section = sections[i];
            var color = Res<SolidColorBrush>(theme, $"Note.{section.Kind}");
            bool titled = section.Title.Length > 0;
            var panel = new StackPanel { Margin = new Thickness(0, i == 0 ? 0 : 18, 0, 0) };
            if (titled)
            {
                panel.Children.Add(SectionHeader(section, color, theme));
            }

            foreach (var item in section.Items)
            {
                panel.Children.Add(item.IsBullet ? Bullet(item, color, titled, theme, openLink) : Paragraph(item, titled, theme, openLink));
            }

            host.Children.Add(panel);
        }
    }

    private static FrameworkElement SectionHeader(NoteSection section, SolidColorBrush color, FrameworkElement theme)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 9) };
        header.Children.Add(new Border
        {
            Width = IconBox,
            Height = IconBox,
            CornerRadius = new CornerRadius(7),
            Background = Tint(color, 0x2E),
            Child = new IconGlyph
            {
                Data = Res<Geometry>(theme, IconKey(section.Kind)),
                IconSize = 14,
                StrokeWidth = 2.2,
                Foreground = color,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        });
        header.Children.Add(new TextBlock
        {
            Text = section.Title,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(IconGap, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });

        int points = section.Items.Count(item => item.IsBullet);
        if (points > 1)
        {
            header.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 0, 7, 1),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = Tint(color, 0x22),
                Child = new TextBlock { Text = points.ToString(System.Globalization.CultureInfo.CurrentCulture), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = color },
            });
        }

        return header;
    }

    /// <summary>A point: a bullet in the section's color, lined up under its icon, and the wrapped text beside it.</summary>
    private static FrameworkElement Bullet(NoteItem item, Brush color, bool titled, FrameworkElement theme, Action<string> openLink)
    {
        double column = titled ? IconBox + IconGap : 18;
        double bulletLeft = titled ? (IconBox - BulletSize) / 2 : 2;
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(column) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Ellipse
        {
            Width = BulletSize,
            Height = BulletSize,
            Fill = color,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(bulletLeft, 7, 0, 0),
        });

        var text = Text(item, theme, openLink);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    private static FrameworkElement Paragraph(NoteItem item, bool titled, FrameworkElement theme, Action<string> openLink)
    {
        var text = Text(item, theme, openLink);
        text.Foreground = Res<Brush>(theme, "Brush.TextSecondary");
        text.FontSize = 12.5;
        text.Margin = new Thickness(titled ? IconBox + IconGap : 0, 0, 0, 9);
        return text;
    }

    private static TextBlock Text(NoteItem item, FrameworkElement theme, Action<string> openLink)
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20, FontSize = 13 };
        foreach (var span in item.Spans)
        {
            block.Inlines.Add(Inline(span, theme, openLink));
        }

        return block;
    }

    private static Inline Inline(NoteSpan span, FrameworkElement theme, Action<string> openLink)
    {
        switch (span.Style)
        {
            case NoteSpanStyle.Bold:
                return new Run(span.Text) { FontWeight = FontWeights.SemiBold };
            case NoteSpanStyle.Italic:
                return new Run(span.Text) { FontStyle = FontStyles.Italic };
            case NoteSpanStyle.Code:
                return new Run(span.Text)
                {
                    FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                    FontSize = 12,
                    Background = Res<Brush>(theme, "Brush.Input"),
                    Foreground = Res<Brush>(theme, "Brush.AccentText"),
                };
            case NoteSpanStyle.Link when span.Url is { } url:
                var link = new Hyperlink(new Run(span.Text))
                {
                    Foreground = Res<Brush>(theme, "Brush.AccentText"),
                    TextDecorations = null,
                    Cursor = Cursors.Hand,
                    ToolTip = url,
                };
                link.MouseEnter += (_, _) => link.TextDecorations = TextDecorations.Underline;
                link.MouseLeave += (_, _) => link.TextDecorations = null;
                link.Click += (_, _) => openLink(url);
                return link;
            default:
                return new Run(span.Text);
        }
    }

    private static string IconKey(NoteKind kind) => kind switch
    {
        NoteKind.New => "Icon.Sparkle",
        NoteKind.Improved => "Icon.ArrowUp",
        NoteKind.Fixed => "Icon.Check",
        NoteKind.Notice => "Icon.Warning",
        _ => "Icon.Info",
    };

    private static SolidColorBrush Tint(SolidColorBrush color, byte alpha)
    {
        var tint = new SolidColorBrush(Color.FromArgb(alpha, color.Color.R, color.Color.G, color.Color.B));
        tint.Freeze();
        return tint;
    }

    private static T Res<T>(FrameworkElement theme, string key) => (T)theme.FindResource(key);
}
