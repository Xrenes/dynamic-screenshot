using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// A long scrollable test page for the self-test. Every row (or column) carries a 40×40 marker whose color
/// encodes its index, so a stitched capture can be checked for missing, duplicated or misplaced content.
/// It scrolls 100 px per wheel notch, like a browser, for both real and posted wheel input.
/// </summary>
internal sealed class ScrollFixtureWindow : Window
{
    public const int Rows = 150;
    public const int RowHeight = 48;
    public const int MarkerSize = 40;
    public const int MarkerInset = 12;
    public const int HeaderHeight = 56;
    private const int NotchPixels = 100;
    private const int HeaderColor = 0x225599;
    private static readonly string[] Words = ["alpha", "bravo", "charlie", "delta", "echo", "foxtrot", "golf", "hotel", "india", "juliet"];

    private readonly bool _horizontal;
    private readonly ScrollViewer _scroller;
    private readonly FrameworkElement _captureRoot;

    public ScrollFixtureWindow(bool horizontal)
    {
        _horizontal = horizontal;
        Title = horizontal ? "Self-test fixture — horizontal" : "Self-test fixture — vertical";
        Width = 760;
        Height = 620;
        Left = 80;
        Top = 60;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = Brushes.White;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        var root = new DockPanel { Background = Brushes.White };
        var header = new Border
        {
            Height = HeaderHeight,
            Background = new SolidColorBrush(ToColor(HeaderColor)),
            Child = new TextBlock
            {
                Text = "Sticky header — Dynamic Screenshot self-test",
                Foreground = Brushes.White,
                FontSize = 18,
                Margin = new Thickness(16, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        _scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = horizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Visible,
            CanContentScroll = false,
            Focusable = false,
            Content = horizontal ? BuildColumns() : BuildRows(),
        };
        root.Children.Add(_scroller);
        Content = root;
        _captureRoot = horizontal ? _scroller : root;
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
    }

    public double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>The area to capture, in physical screen pixels.</summary>
    public PixelRect CaptureArea()
    {
        var topLeft = _captureRoot.PointToScreen(new Point(0, 0));
        var bottomRight = _captureRoot.PointToScreen(new Point(_captureRoot.ActualWidth, _captureRoot.ActualHeight));
        return PixelRect.FromEdges((int)Math.Round(topLeft.X), (int)Math.Round(topLeft.Y), (int)Math.Round(bottomRight.X), (int)Math.Round(bottomRight.Y));
    }

    public static (bool Passed, string Details) VerifyVertical(PixelBuffer image, double scale, bool checkHeader = true)
    {
        int x = (int)Math.Round((MarkerInset + (MarkerSize / 2.0)) * scale);
        var line = Enumerable.Range(0, image.Height).Select(y => image.GetPixel(x, y)).ToArray();
        var (passed, details) = VerifyMarkerLine(line, scale);
        if (!checkHeader)
        {
            return (passed, details);
        }

        int headerRows = Enumerable.Range(0, image.Height).Count(y => (image.GetPixel(4, y) & 0xFFFFFF) == HeaderColor);
        int expected = (int)Math.Round(HeaderHeight * scale);
        bool headerOk = Math.Abs(headerRows - expected) <= 1 && (image.GetPixel(4, 0) & 0xFFFFFF) == HeaderColor;
        return headerOk
            ? (passed, details + " Sticky header appears exactly once, at the top.")
            : (false, details + $" Sticky header rows: {headerRows} (expected {expected}, once at the top).");
    }

    public static (bool Passed, string Details) VerifyHorizontal(PixelBuffer image, double scale)
    {
        int y = (int)Math.Round((MarkerInset + (MarkerSize / 2.0)) * scale);
        var line = Enumerable.Range(0, image.Width).Select(x => image.GetPixel(x, y)).ToArray();
        return VerifyMarkerLine(line, scale);
    }

    /// <summary>
    /// For a capture that stopped part-way: the rows found must be 0, 1, 2… in order, each once, with exact spacing.
    /// With <paramref name="fromTop"/> false (a page that may not have been exactly at its top) the rows may start
    /// anywhere, and a first row cut by the edge is skipped. Returns how many rows were captured.
    /// </summary>
    public static (bool Passed, int Rows, string Details) VerifyPartial(PixelBuffer image, double scale, bool horizontal, bool fromTop = true)
    {
        int offset = (int)Math.Round((MarkerInset + (MarkerSize / 2.0)) * scale);
        int[] line = horizontal
            ? Enumerable.Range(0, image.Width).Select(x => image.GetPixel(x, offset)).ToArray()
            : Enumerable.Range(0, image.Height).Select(y => image.GetPixel(offset, y)).ToArray();
        var runs = MarkerRuns(line);
        if (!fromTop && runs.Count > 0 && runs[0].Length < (int)Math.Round(MarkerSize * scale) - 1)
        {
            runs.RemoveAt(0);
        }

        int first = fromTop || runs.Count == 0 ? 0 : runs[0].Index;
        int pitch = (int)Math.Round(RowHeight * scale);
        for (int i = 0; i < runs.Count; i++)
        {
            if (runs[i].Index != first + i)
            {
                return (false, runs.Count, $"marker #{i} is row {runs[i].Index} (expected {first + i}).");
            }

            if (i > 0 && Math.Abs(runs[i].Start - runs[i - 1].Start - pitch) > 1)
            {
                return (false, runs.Count, $"spacing before row {first + i} is {runs[i].Start - runs[i - 1].Start} px (expected {pitch}).");
            }
        }

        return (runs.Count > 0, runs.Count, $"Rows {first}–{first + runs.Count - 1} captured once each, in order, with pixel-exact spacing.");
    }

    /// <summary>Checks that markers 0..Rows-1 appear once each, in order, with exact size and spacing.</summary>
    public static (bool Passed, string Details) VerifyMarkerLine(int[] line, double scale)
    {
        var runs = MarkerRuns(line);
        var problems = new List<string>();
        if (runs.Count != Rows)
        {
            problems.Add($"found {runs.Count} markers, expected {Rows}");
        }

        var misplaced = runs.Select((run, position) => (run, position)).FirstOrDefault(p => p.run.Index != p.position);
        if (misplaced.run.Length > 0)
        {
            problems.Add($"marker #{misplaced.position} is row {misplaced.run.Index}");
        }

        int markerLength = (int)Math.Round(MarkerSize * scale);
        int pitch = (int)Math.Round(RowHeight * scale);
        var wrongSize = runs.FirstOrDefault(r => Math.Abs(r.Length - markerLength) > 1);
        if (wrongSize.Length > 0)
        {
            problems.Add($"row {wrongSize.Index} is {wrongSize.Length} px (expected {markerLength})");
        }

        for (int i = 1; i < runs.Count; i++)
        {
            int gap = runs[i].Start - runs[i - 1].Start;
            if (Math.Abs(gap - pitch) > 1)
            {
                problems.Add($"spacing before row {runs[i].Index} is {gap} px (expected {pitch})");
                break;
            }
        }

        return problems.Count == 0
            ? (true, $"All {Rows} rows captured exactly once, in order, with pixel-exact spacing.")
            : (false, string.Join("; ", problems) + ".");
    }

    /// <summary>Consecutive stretches of one marker color along a line of pixels.</summary>
    private static List<(int Index, int Start, int Length)> MarkerRuns(int[] line)
    {
        var runs = new List<(int Index, int Start, int Length)>();
        int current = -1;
        int start = 0;
        for (int i = 0; i <= line.Length; i++)
        {
            int value = i < line.Length && TryDecodeMarker(line[i], out int index) ? index : -1;
            if (value == current)
            {
                continue;
            }

            if (current >= 0)
            {
                runs.Add((current, start, i - start));
            }

            current = value;
            start = i;
        }

        return runs;
    }

    public static bool TryDecodeMarker(int pixel, out int index)
    {
        int r = (pixel >> 16) & 0xFF, g = (pixel >> 8) & 0xFF, b = pixel & 0xFF;
        index = g;
        return r == 0x30 && b == 0xC0;
    }

    private static Color MarkerColor(int index) => Color.FromRgb(0x30, (byte)index, 0xC0);

    private static Color ToColor(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static string Sentence(int index) => string.Join(' ', Enumerable.Range(0, 6).Select(k => Words[((index * 7) + (k * 3)) % Words.Length]));

    private static Rectangle Bar(int index, bool vertical) => new()
    {
        Width = vertical ? 6 : 40 + (index * 37 % 300),
        Height = vertical ? 40 + (index * 37 % 300) : 6,
        Fill = new SolidColorBrush(Color.FromRgb((byte)(index * 53 % 256), (byte)(120 + (index * 7 % 100)), 200)),
    };

    private static StackPanel BuildRows()
    {
        var panel = new StackPanel();
        for (int i = 0; i < Rows; i++)
        {
            var row = new Grid { Height = RowHeight, Background = Brushes.White };
            row.Children.Add(new Rectangle
            {
                Width = MarkerSize,
                Height = MarkerSize,
                Fill = new SolidColorBrush(MarkerColor(i)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(MarkerInset, 0, 0, 0),
            });
            row.Children.Add(new TextBlock { Text = $"Row {i:000} — {Sentence(i)}", FontSize = 15, Foreground = Brushes.Black, Margin = new Thickness(64, 6, 12, 0) });
            var bar = Bar(i, vertical: false);
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            bar.VerticalAlignment = VerticalAlignment.Bottom;
            bar.Margin = new Thickness(64, 0, 0, 10);
            row.Children.Add(bar);
            panel.Children.Add(row);
        }

        return panel;
    }

    private static StackPanel BuildColumns()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < Rows; i++)
        {
            var column = new Grid { Width = RowHeight, Background = Brushes.White };
            column.Children.Add(new Rectangle
            {
                Width = MarkerSize,
                Height = MarkerSize,
                Fill = new SolidColorBrush(MarkerColor(i)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, MarkerInset, 0, 0),
            });
            column.Children.Add(new TextBlock
            {
                Text = $"Column {i:000} — {Sentence(i)}",
                FontSize = 14,
                Foreground = Brushes.Black,
                Margin = new Thickness(8, 64, 0, 0),
                LayoutTransform = new RotateTransform(90),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
            });
            var bar = Bar(i, vertical: true);
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            bar.VerticalAlignment = VerticalAlignment.Top;
            bar.Margin = new Thickness(34, 64, 0, 0);
            column.Children.Add(bar);
            panel.Children.Add(column);
        }

        return panel;
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message is not (NativeMethods.WM_MOUSEWHEEL or NativeMethods.WM_MOUSEHWHEEL))
        {
            return IntPtr.Zero;
        }

        int delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
        double pixels = delta / 120.0 * NotchPixels;
        if (_horizontal)
        {
            double offset = message == NativeMethods.WM_MOUSEHWHEEL ? pixels : -pixels;
            _scroller.ScrollToHorizontalOffset(_scroller.HorizontalOffset + offset);
        }
        else if (message == NativeMethods.WM_MOUSEWHEEL)
        {
            _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset - pixels);
        }

        handled = true;
        return IntPtr.Zero;
    }
}
