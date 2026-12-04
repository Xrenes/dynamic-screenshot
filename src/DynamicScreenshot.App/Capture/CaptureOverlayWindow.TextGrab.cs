using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Grab text: a separate tool in the action bar. While it is on, dragging a box inside the area reads only the text
/// in that box and copies it; the overlay stays open so more pieces can be grabbed. Esc or the button turns it off.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private const int MinGrabPixels = 6;

    private bool _textGrab;
    private (int X, int Y)? _grabAnchor;
    private PixelRect _grabRect;
    private bool _grabBusy;

    private bool IsGrabbingText => _textGrab && _mode == OverlayMode.Selected;

    private void OnGrabTextClick(object sender, RoutedEventArgs e) => SetTextGrab(!_textGrab);

    private void SetTextGrab(bool on)
    {
        if (on)
        {
            DropTool(); // grabbing text and drawing don't mix: the drawing tool is put down
        }

        _textGrab = on;
        GrabTextButton.IsChecked = on;
        if (on)
        {
            ShowNote("Grab text: drag a box over the text to copy it", TimeSpan.FromSeconds(2.5));
        }
        else
        {
            EndGrabBox();
        }

        Cursor = on ? Cursors.Cross : Cursors.Arrow;
        FocusOverlay();
    }

    /// <summary>Starts a grab box on a press inside the area; true when the press was taken.</summary>
    private bool TryBeginTextGrab(MouseButtonEventArgs e)
    {
        if (!IsGrabbingText || _grabBusy)
        {
            return false;
        }

        var position = e.GetPosition(this);
        var pixel = ToPixel(position);
        if (!_selection.Contains(pixel.X, pixel.Y))
        {
            return false; // outside the area: the usual handling (reselect, move) applies
        }

        CloseOptions();
        _grabAnchor = pixel;
        _grabRect = PixelRect.FromCorners(pixel.X, pixel.Y, pixel.X, pixel.Y);
        Root.CaptureMouse();
        e.Handled = true;
        return true;
    }

    private bool TryMoveTextGrab(MouseEventArgs e)
    {
        if (_grabAnchor is not { } anchor)
        {
            if (IsGrabbingText)
            {
                var p = ToPixel(e.GetPosition(this));
                Cursor = _selection.Contains(p.X, p.Y) ? Cursors.Cross : Cursors.Arrow;
                return true;
            }

            return false;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndGrabBox();
            return true;
        }

        var pixel = ToPixel(e.GetPosition(this));
        _grabRect = PixelRect.FromCorners(anchor.X, anchor.Y, pixel.X, pixel.Y).Intersect(_selection);
        GrabBox.Visibility = Visibility.Visible;
        PlaceRect(GrabBox, ToDip(_grabRect));
        return true;
    }

    private bool TryEndTextGrab()
    {
        if (_grabAnchor is null)
        {
            return false;
        }

        var box = _grabRect;
        _grabAnchor = null;
        ReleaseRootCapture();
        if (box.Width < MinGrabPixels || box.Height < MinGrabPixels)
        {
            EndGrabBox();
            return true;
        }

        _ = GrabTextAsync(box);
        return true;
    }

    private void EndGrabBox()
    {
        _grabAnchor = null;
        GrabBox.Visibility = Visibility.Collapsed;
        ReleaseRootCapture();
    }

    /// <summary>Reads the text in the box (what's on screen, with the marks drawn on it) and copies it.</summary>
    private async Task GrabTextAsync(PixelRect box)
    {
        if (!TextRecognizer.IsAvailable)
        {
            ShowNote("Text recognition isn't available for your Windows language", TimeSpan.FromSeconds(3));
            EndGrabBox();
            return;
        }

        _grabBusy = true;
        ShowNote("Reading the text…", TimeSpan.FromSeconds(10));
        try
        {
            var region = Document.Crop(box); // with the marks burned in, so redacted text stays unreadable
            var image = region.Annotations.IsEmpty ? region.Image : await DocumentFlattener.FlattenAsync(region);
            var text = await TextRecognizer.RecognizeAsync(image);
            if (text is null || text.IsEmpty)
            {
                ShowNote("No text found in that box", TimeSpan.FromSeconds(2.5));
                return;
            }

            string plain = text.ToPlainText();
            ClipboardService.CopyText(plain);
            string preview = plain.ReplaceLineEndings(" ");
            ShowNote($"Copied: {(preview.Length > 60 ? preview[..57] + "…" : preview)}", TimeSpan.FromSeconds(3));
        }
        catch (ExternalException ex)
        {
            Log.Warn("Copying the grabbed text failed.", ex);
            ShowNote("The clipboard is busy. Try again.", TimeSpan.FromSeconds(3));
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException or OutOfMemoryException)
        {
            Log.Error("Reading the grabbed text failed.", ex);
            ShowNote("The text couldn't be read", TimeSpan.FromSeconds(3));
        }
        finally
        {
            _grabBusy = false;
            EndGrabBox();
        }
    }
}
