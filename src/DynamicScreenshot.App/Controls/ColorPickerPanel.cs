using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Controls;

/// <summary>
/// Any color: drag in the square for how strong and how bright, along the bar for the hue, or type a hex code.
/// Add (or Enter in the hex box) raises <see cref="Picked"/>.
/// </summary>
internal sealed class ColorPickerPanel : StackPanel
{
    private const double SquareWidth = 218;
    private const double SquareHeight = 120;
    private const double BarHeight = 14;

    private readonly Rectangle _hueFill = new() { Width = SquareWidth, Height = SquareHeight };
    private readonly Ellipse _squareThumb = new() { Width = 12, Height = 12, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Border _barThumb = new() { Width = 6, Height = BarHeight + 4, BorderBrush = Brushes.White, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(2), IsHitTestVisible = false };
    private readonly Ellipse _preview = new() { Width = 26, Height = 26, Stroke = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x40, 255, 255, 255)), StrokeThickness = 1 };
    private readonly TextBox _hex = new() { Width = 96, VerticalContentAlignment = VerticalAlignment.Center, CharacterCasing = CharacterCasing.Upper, MaxLength = 7 };
    private double _hue;
    private double _saturation = 1;
    private double _value = 1;
    private bool _syncing;

    public ColorPickerPanel(ArgbColor start)
    {
        Children.Add(BuildSquare());
        Children.Add(BuildBar());
        Children.Add(BuildRow());
        (_hue, _saturation, _value) = ToHsv(start);
        Sync(updateHex: true);
    }

    public event EventHandler<ArgbColor>? Picked;

    /// <summary>The hex box (for the UI tests).</summary>
    internal TextBox HexBox => _hex;

    public ArgbColor Color => FromHsv(_hue, _saturation, _value);

    private FrameworkElement BuildSquare()
    {
        var canvas = new Canvas { Width = SquareWidth, Height = SquareHeight, ClipToBounds = true, Cursor = Cursors.Cross, Background = Brushes.Transparent };
        canvas.Children.Add(_hueFill);
        canvas.Children.Add(new Rectangle
        {
            Width = SquareWidth,
            Height = SquareHeight,
            Fill = new LinearGradientBrush(Colors.White, System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 0),
        });
        canvas.Children.Add(new Rectangle
        {
            Width = SquareWidth,
            Height = SquareHeight,
            Fill = new LinearGradientBrush(System.Windows.Media.Color.FromArgb(0, 0, 0, 0), Colors.Black, 90),
        });
        canvas.Children.Add(_squareThumb);
        Track(canvas, p =>
        {
            _saturation = Math.Clamp(p.X / SquareWidth, 0, 1);
            _value = 1 - Math.Clamp(p.Y / SquareHeight, 0, 1);
            Sync(updateHex: true);
        });
        return new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = canvas, HorizontalAlignment = HorizontalAlignment.Left };
    }

    private FrameworkElement BuildBar()
    {
        var hues = new GradientStopCollection();
        for (int i = 0; i <= 6; i++)
        {
            hues.Add(new GradientStop(ToMedia(FromHsv(i * 60 % 360 + (i == 6 ? 359.9 : 0), 1, 1)), i / 6.0));
        }

        var canvas = new Canvas { Width = SquareWidth, Height = BarHeight + 4, Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(0, 10, 0, 0) };
        canvas.Children.Add(new Border
        {
            Width = SquareWidth,
            Height = BarHeight,
            CornerRadius = new CornerRadius(BarHeight / 2),
            Background = new LinearGradientBrush(hues, 0),
            Margin = new Thickness(0, 2, 0, 0),
        });
        canvas.Children.Add(_barThumb);
        Track(canvas, p =>
        {
            _hue = Math.Clamp(p.X / SquareWidth, 0, 0.9999) * 360;
            Sync(updateHex: true);
        });
        return canvas;
    }

    private FrameworkElement BuildRow()
    {
        var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = false };
        _preview.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(_preview);
        _hex.Margin = new Thickness(8, 0, 0, 0);
        _hex.Height = 28;
        if (Application.Current?.TryFindResource(typeof(TextBox)) is Style boxStyle)
        {
            _hex.Style = boxStyle;
        }

        _hex.Padding = new Thickness(8, 0, 8, 0); // the theme's padding is for taller boxes: here it would hide the text
        _hex.FontFamily = new FontFamily("Consolas, Segoe UI");
        _hex.FontSize = 13;

        AutomationName(_hex, "Hex color");
        _hex.TextChanged += (_, _) =>
        {
            if (!_syncing && ArgbColor.TryParse(_hex.Text, out var typed) && _hex.Text.TrimStart('#').Length == 6)
            {
                (_hue, _saturation, _value) = ToHsv(typed);
                Sync(updateHex: false);
            }
        };
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Picked?.Invoke(this, Color);
                e.Handled = true;
            }
        };
        row.Children.Add(_hex);

        var add = new Button { Content = "Add", Height = 28, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(8, 0, 0, 0) };
        if (Application.Current?.TryFindResource("AccentButton") is Style accent)
        {
            add.Style = accent;
        }

        AutomationName(add, "Add color");
        add.Click += (_, _) => Picked?.Invoke(this, Color);
        DockPanel.SetDock(add, Dock.Right);
        row.Children.Add(add);
        return row;
    }

    private static void AutomationName(UIElement element, string name) => System.Windows.Automation.AutomationProperties.SetName(element, name);

    /// <summary>Press and drag on <paramref name="target"/> calls <paramref name="moved"/> with the pointer position.</summary>
    private static void Track(FrameworkElement target, Action<Point> moved)
    {
        target.MouseLeftButtonDown += (_, e) =>
        {
            target.CaptureMouse();
            moved(e.GetPosition(target));
            e.Handled = true;
        };
        target.MouseMove += (_, e) =>
        {
            if (target.IsMouseCaptured)
            {
                moved(e.GetPosition(target));
            }
        };
        target.MouseLeftButtonUp += (_, e) =>
        {
            target.ReleaseMouseCapture();
            e.Handled = true;
        };
    }

    private void Sync(bool updateHex)
    {
        var color = Color;
        _hueFill.Fill = new SolidColorBrush(ToMedia(FromHsv(_hue, 1, 1)));
        _preview.Fill = new SolidColorBrush(ToMedia(color));
        Canvas.SetLeft(_squareThumb, (_saturation * SquareWidth) - 6);
        Canvas.SetTop(_squareThumb, ((1 - _value) * SquareHeight) - 6);
        _squareThumb.Stroke = _value > 0.55 && _saturation < 0.45 ? Brushes.Black : Brushes.White;
        Canvas.SetLeft(_barThumb, (_hue / 360 * SquareWidth) - 3);
        if (updateHex)
        {
            _syncing = true;
            _hex.Text = string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}");
            _syncing = false;
        }
    }

    private static System.Windows.Media.Color ToMedia(ArgbColor c) => System.Windows.Media.Color.FromArgb(c.A, c.R, c.G, c.B);

    internal static ArgbColor FromHsv(double hue, double saturation, double value)
    {
        double c = value * saturation;
        double h = (hue % 360) / 60;
        double x = c * (1 - Math.Abs((h % 2) - 1));
        var (r, g, b) = (int)h switch
        {
            0 => (c, x, 0d),
            1 => (x, c, 0d),
            2 => (0d, c, x),
            3 => (0d, x, c),
            4 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        double m = value - c;
        return ArgbColor.FromRgb(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    internal static (double Hue, double Saturation, double Value) ToHsv(ArgbColor color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;
        double hue = delta == 0 ? 0
            : max == r ? 60 * (((g - b) / delta % 6 + 6) % 6)
            : max == g ? 60 * (((b - r) / delta) + 2)
            : 60 * (((r - g) / delta) + 4);
        return (hue, max == 0 ? 0 : delta / max, max);
    }

    private static byte ToByte(double unit) => (byte)Math.Clamp(Math.Round(unit * 255), 0, 255);
}
