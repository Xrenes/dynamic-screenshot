using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;
using DynamicScreenshot.App.Services;

namespace DynamicScreenshot.App.Controls;

/// <summary>
/// App-style icons for the share targets: each brand's logo on a rounded tile in its own colors, as on a phone's
/// share sheet. Used under Share on the capture overlay and in Settings. A target without artwork gets a lettered badge.
/// </summary>
internal static class ShareIcon
{
    private static readonly Dictionary<string, Art?> Cache = [];

    /// <param name="size">The tile's width and height, in WPF units.</param>
    public static FrameworkElement Create(ShareTarget target, double size)
    {
        var tile = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.24),
            BorderBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x48, 0x80, 0x80, 0x88))), // shows on dark and light
            BorderThickness = new Thickness(size >= 32 ? 1 : 0.75),
            SnapsToDevicePixels = true,
        };

        if (ArtFor(target.Id) is not { } art)
        {
            tile.Background = Frozen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(target.Color)));
            tile.Child = new TextBlock
            {
                Text = target.Mark,
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                FontSize = size * (target.Mark.Length > 1 ? 0.32 : 0.42),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            return tile;
        }

        tile.Background = art.Tile;
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(new Path { Data = art.Glyph, Fill = art.GlyphFill });
        if (art.Detail is { } detail)
        {
            canvas.Children.Add(new Path
            {
                Data = detail,
                Stroke = art.DetailStroke,
                StrokeThickness = 1.7,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            });
        }

        tile.Child = new Viewbox
        {
            Width = size * art.Scale,
            Height = size * art.Scale,
            Stretch = Stretch.Uniform,
            Child = canvas,
        };
        return tile;
    }

    private static Art? ArtFor(string id)
    {
        if (!Cache.TryGetValue(id, out var art))
        {
            art = Build(id);
            Cache[id] = art;
        }

        return art;
    }

    /// <summary>
    /// The logo (white on the brand color, or in the brand color on white, as each brand's own app icon is), its
    /// size on the tile, and for Email a stroked flap. Null when there is no artwork or a shape doesn't parse.
    /// </summary>
    private static Art? Build(string id)
    {
        try
        {
            return id switch
            {
                "whatsapp" => new Art(Vertical("#5FFC7B", "#28D146"), Parse(ShareIconPaths.WhatsApp), Brushes.White, 0.64),
                "messenger" => new Art(Brushes.White, Parse(ShareIconPaths.Messenger), Diagonal(("#0099FF", 0), ("#A033FF", 0.6), ("#FF5280", 0.9), ("#FF7061", 1)), 0.72),
                "facebook" => new Art(Brushes.White, Parse(ShareIconPaths.Facebook), Solid("#0866FF"), 0.76),
                "telegram" => new Art(Brushes.White, Parse(ShareIconPaths.Telegram), Vertical("#2AABEE", "#229ED9"), 0.76),
                "discord" => new Art(Solid("#5865F2"), Parse(ShareIconPaths.Discord), Brushes.White, 0.64),
                "teams" => new Art(Vertical("#6A72D6", "#4B53BC"), Parse(ShareIconPaths.Teams), Brushes.White, 0.62),
                "x" => new Art(Solid("#000000"), Parse(ShareIconPaths.X), Brushes.White, 0.52),
                "mail" => new Art(Vertical("#3AA0FF", "#1A6FE0"), Parse(Envelope), Brushes.White, 0.64, Parse(EnvelopeFlap), Solid("#1A6FE0")),
                _ => null,
            };
        }
        catch (FormatException ex)
        {
            Log.Warn($"The {id} share icon couldn't be drawn; a lettered badge is used instead.", ex);
            return null;
        }
    }

    // Email: our own envelope (a rounded card, with its flap stroked in the tile's blue).
    private const string Envelope = "F1 M 4 5 H 20 A 2.2 2.2 0 0 1 22.2 7.2 V 16.8 A 2.2 2.2 0 0 1 20 19 H 4 A 2.2 2.2 0 0 1 1.8 16.8 V 7.2 A 2.2 2.2 0 0 1 4 5 Z";
    private const string EnvelopeFlap = "M 3 7 L 12 13.4 L 21 7";

    private static Geometry Parse(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    private static Brush Solid(string color) => Frozen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)));

    private static Brush Vertical(string top, string bottom) =>
        Frozen(new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), 90));

    private static Brush Diagonal(params (string Color, double Offset)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0.1, 1), EndPoint = new Point(0.9, 0) };
        foreach (var (color, offset) in stops)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(color), offset));
        }

        return Frozen(brush);
    }

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    private sealed record Art(Brush Tile, Geometry Glyph, Brush GlyphFill, double Scale, Geometry? Detail = null, Brush? DetailStroke = null);
}
