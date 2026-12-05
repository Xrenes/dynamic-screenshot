using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// Grab text in the editor: while it is on, dragging a box over the screenshot reads only the text in that box and
/// copies it. The drawing tool is left alone and works again once Grab text is turned off (button or Esc).
/// </summary>
internal partial class EditorWindow
{
    private const double MinGrabSize = 6;

    private bool _textGrab;
    private Point? _grabStart;
    private Rect _grabRect;
    private Rectangle? _grabBox;
    private bool _grabBusy;

    private void OnGrabText(object sender, RoutedEventArgs e) => SetTextGrab(!_textGrab);

    private void SetTextGrab(bool on)
    {
        if (on)
        {
            CommitTextEditing();
        }

        _textGrab = on;
        if (on)
        {
            GrabTextButton.Foreground = (Brush)FindResource("Brush.Accent");
            ShowToast("Grab text: drag a box over the text to copy it");
        }
        else
        {
            GrabTextButton.ClearValue(ForegroundProperty);
            EndGrabBox();
        }

        Surface.Cursor = on ? Cursors.Cross : _tool.Cursor;
    }

    /// <summary>Starts a grab box; true when the press was taken by Grab text.</summary>
    private bool TryBeginTextGrab(MouseButtonEventArgs e)
    {
        if (!_textGrab)
        {
            return false;
        }

        e.Handled = true;
        if (_grabBusy)
        {
            return true;
        }

        _grabStart = e.GetPosition(Surface);
        _grabRect = new Rect(_grabStart.Value, _grabStart.Value);
        _grabBox ??= new Rectangle
        {
            Stroke = (Brush)FindResource("Brush.Accent"),
            StrokeThickness = 1.5,
            StrokeDashArray = [4, 3],
            Fill = new SolidColorBrush(Color.FromArgb(0x2E, 0x3B, 0x82, 0xF6)),
            IsHitTestVisible = false,
        };
        if (!EditLayer.Children.Contains(_grabBox))
        {
            EditLayer.Children.Add(_grabBox);
        }

        _grabBox.StrokeThickness = 1.5 / Math.Max(0.05, ZoomTransform.ScaleX); // stays thin at any zoom
        PlaceGrabBox();
        Surface.CaptureMouse();
        return true;
    }

    private bool TryMoveTextGrab(MouseEventArgs e)
    {
        if (!_textGrab)
        {
            return false;
        }

        if (_grabStart is { } start)
        {
            var bounds = new Rect(0, 0, Surface.ActualWidth, Surface.ActualHeight);
            var rect = new Rect(start, e.GetPosition(Surface));
            rect.Intersect(bounds);
            _grabRect = rect.IsEmpty ? Rect.Empty : rect;
            PlaceGrabBox();
        }

        return true;
    }

    private bool TryEndTextGrab()
    {
        if (!_textGrab)
        {
            return false;
        }

        Surface.ReleaseMouseCapture();
        if (_grabStart is null)
        {
            return true;
        }

        _grabStart = null;
        var box = _grabRect;
        if (box.IsEmpty || box.Width < MinGrabSize || box.Height < MinGrabSize)
        {
            EndGrabBox();
            return true;
        }

        _ = GrabTextAsync(PixelRect.FromEdges(
            (int)Math.Floor(box.X), (int)Math.Floor(box.Y), (int)Math.Ceiling(box.Right), (int)Math.Ceiling(box.Bottom)));
        return true;
    }

    private void PlaceGrabBox()
    {
        if (_grabBox is null || _grabRect.IsEmpty)
        {
            return;
        }

        Canvas.SetLeft(_grabBox, _grabRect.X);
        Canvas.SetTop(_grabBox, _grabRect.Y);
        _grabBox.Width = _grabRect.Width;
        _grabBox.Height = _grabRect.Height;
    }

    private void EndGrabBox()
    {
        _grabStart = null;
        if (_grabBox is not null)
        {
            EditLayer.Children.Remove(_grabBox);
        }
    }

    /// <summary>Reads the text in the box (with the marks burned in, so redacted text stays unreadable) and copies it.</summary>
    private async Task GrabTextAsync(PixelRect box)
    {
        if (!TextRecognizer.IsAvailable)
        {
            ShowToast("Text recognition isn't installed for your Windows language", warning: true);
            EndGrabBox();
            return;
        }

        _grabBusy = true;
        try
        {
            var image = await DocumentFlattener.FlattenAsync(Document, Surface.Effects);
            var area = box.Intersect(new PixelRect(0, 0, image.Width, image.Height));
            if (area.IsEmpty)
            {
                return;
            }

            var text = await TextRecognizer.RecognizeAsync(image.Crop(area));
            if (text is null || text.IsEmpty)
            {
                ShowToast("No text found in that box", warning: true);
                return;
            }

            string plain = text.ToPlainText();
            ClipboardService.CopyText(plain);
            string preview = plain.ReplaceLineEndings(" ");
            ShowToast($"Copied: {(preview.Length > 60 ? preview[..57] + "…" : preview)}");
        }
        catch (ExternalException ex)
        {
            Log.Warn("Copying the grabbed text failed.", ex);
            ShowToast("The clipboard is busy — try again", warning: true);
        }
        catch (Exception ex) when (IsRecognitionFailure(ex))
        {
            Log.Error("Reading the grabbed text failed.", ex);
            ShowToast("The text couldn't be read", warning: true);
        }
        finally
        {
            _grabBusy = false;
            EndGrabBox();
        }
    }
}
