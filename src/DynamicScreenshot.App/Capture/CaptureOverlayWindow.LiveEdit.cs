using System.Collections.Immutable;
using System.Windows;
using System.Windows.Threading;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Capture;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Editing in the middle of a scrolling capture. While the page moves the tool bar steps aside (the directions stay);
/// once it has been still for a moment the tool bar comes back, with the tool that was in use still lit. Picking a
/// tool, or stopping with the lit direction, pauses the capture and freezes the area as it looks now, so it can be
/// drawn on like a normal area; a direction goes on capturing. What was drawn stays on screen while the page scrolls,
/// moving with its content (<see cref="LiveMarksWindow"/>). Every mark is kept in the coordinates of one scroll
/// position (<see cref="_marksOffset"/>), so at the end the marks land on the same content in the long screenshot.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private static readonly TimeSpan LiveIdleDelay = TimeSpan.FromMilliseconds(650);

    private ScrollCaptureEngine? _suspendedEngine;
    private int _marksOffset;
    private PixelBuffer? _viewFrame;
    private PixelBuffer? _viewFrameOriented;
    private int _viewOffset;
    private DateTime _lastLiveActivity;
    private DispatcherTimer? _liveIdleTimer;
    private bool _liveToolsShown;
    private LiveMarksWindow? _marksWindow;
    private string _marksKey = string.Empty;
    private (System.Windows.Media.Imaging.BitmapSource Picture, PreviewPlacement At)? _lastPreview;

    /// <summary>True while a scrolling capture is paused for drawing on the area.</summary>
    private bool IsLiveSuspended => _suspendedEngine is not null;

    /// <summary>True while a scrolling capture is paused with the tools out (for the UI tests).</summary>
    internal bool IsCapturePausedForDrawing => IsLiveSuspended;

    /// <summary>Whether the marks are shown over the live page right now (for the UI tests).</summary>
    internal bool LiveMarksShown => _marksWindow?.IsShowingMarks == true;

    /// <summary>The tool bar shows during a scrolling capture once the page has been still for a moment.</summary>
    private bool LiveToolsVisible =>
        _mode == OverlayMode.Live && _viewFrame is not null && DateTime.UtcNow - _lastLiveActivity >= LiveIdleDelay;

    private void StartLiveIdleWatch()
    {
        ClearCaptureMarks();
        _marksOffset = 0;
        _viewFrame = null;
        _viewFrameOriented = null;
        _viewOffset = 0;
        _marksKey = string.Empty;
        _liveToolsShown = false;
        MarkLiveActivity();
        if (_liveIdleTimer is null)
        {
            _liveIdleTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
            _liveIdleTimer.Tick += (_, _) =>
            {
                if (_mode == OverlayMode.Live && LiveToolsVisible != _liveToolsShown)
                {
                    LayoutChrome();
                }

                if (_mode == OverlayMode.Live)
                {
                    UpdateStamps();
                }
            };
        }

        _liveIdleTimer.Start();
    }

    /// <summary>The page moved (or is about to): the tool bar steps aside until it is still again.</summary>
    private void MarkLiveActivity()
    {
        _lastLiveActivity = DateTime.UtcNow;
        if (_liveToolsShown)
        {
            LayoutChrome();
        }
    }

    private void OnLiveView(EngineSnapshot snapshot)
    {
        bool first = _viewFrame is null;
        int previous = _viewOffset;
        if (!ReferenceEquals(snapshot.ViewFrame, _viewFrame))
        {
            _viewFrameOriented = null;
        }

        _viewFrame = snapshot.ViewFrame;
        _viewOffset = snapshot.ViewOffset;
        bool moving = snapshot.Status == EngineStatus.Scrolling;
        if (!first && _viewOffset != previous)
        {
            FollowMovement(forward: _viewOffset > previous);
        }

        if (first || moving || _viewOffset != previous)
        {
            MarkLiveActivity();
        }

        UpdateLiveMarks(moving);
    }

    /// <summary>The lit direction follows the way the page actually moved (up or down, left or right).</summary>
    private void FollowMovement(bool forward)
    {
        var direction = _liveAxis == StitchAxis.Vertical
            ? (forward ? ScrollDirection.Down : ScrollDirection.Up)
            : (forward ? ScrollDirection.Right : ScrollDirection.Left);
        _liveDirection = direction;
        if (_armedDirection is not null && _armedDirection != direction)
        {
            _armedDirection = direction;
            SyncDirectionButtons();
        }
    }

    /// <summary>
    /// Shows the marks over the live page at the current scroll position, or hides them while the page is moving
    /// (they jump to the right place as soon as it settles) and whenever the overlay itself shows the area.
    /// </summary>
    private void UpdateLiveMarks(bool moving)
    {
        bool show = _mode == OverlayMode.Live && !moving && _viewFrame is not null && !Document.Annotations.IsEmpty;
        if (!show)
        {
            _marksWindow?.HideMarks();
            return;
        }

        string key = $"{_viewOffset}|{_marksOffset}|{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Document)}|{_selection}";
        if (key == _marksKey && _marksWindow?.IsShowingMarks == true)
        {
            return;
        }

        var frame = ViewFrameOriented();
        if (frame is null || frame.Width != _selection.Width || frame.Height != _selection.Height)
        {
            _marksWindow?.HideMarks();
            return;
        }

        // Marks are kept at the _marksOffset scroll position; at the current one they sit this much further back.
        int shift = _marksOffset - _viewOffset;
        bool vertical = _liveAxis == StitchAxis.Vertical;
        var marks = Document.Annotations
            .Select(a => a.Offset(-_selection.X + (vertical ? 0 : shift), -_selection.Y + (vertical ? shift : 0)))
            .ToImmutableList();
        _marksWindow ??= new LiveMarksWindow();
        _marksWindow.ShowMarks(new EditorDocument(frame, marks), ToScreen(_selection), _scale, _hwnd);
        _marksKey = key;
    }

    /// <summary>
    /// Shows the last preview with the marks painted onto it at their place in the long screenshot (blur and redact
    /// show as shaded boxes there; they are applied for real in the result).
    /// </summary>
    private void ShowPreviewWithMarks()
    {
        if (_lastPreview is not ({ } picture, { } at))
        {
            return;
        }

        if (Document.Annotations.IsEmpty && _captureMarks.IsEmpty)
        {
            PreviewImage.Source = picture;
            return;
        }

        bool vertical = _liveAxis == StitchAxis.Vertical;
        int along = at.BodyShift + _marksOffset;
        double dx = -_selection.X + (vertical ? at.CrossShift : along - at.Start);
        double dy = -_selection.Y + (vertical ? along - at.Start : at.CrossShift);
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(picture, new Rect(0, 0, picture.PixelWidth, picture.PixelHeight));
            dc.PushClip(new System.Windows.Media.RectangleGeometry(new Rect(0, 0, picture.PixelWidth, picture.PixelHeight)));
            dc.PushTransform(new System.Windows.Media.ScaleTransform(at.Scale, at.Scale));
            dc.PushTransform(new System.Windows.Media.TranslateTransform(dx, dy));
            var shade = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(150, 90, 90, 90));
            foreach (var mark in Document.Annotations)
            {
                if (mark is ObscureAnnotation obscure)
                {
                    dc.DrawRectangle(shade, null, Editor.AnnotationGeometry.ToRect(obscure.Bounds));
                }
                else if (mark is not SpotlightAnnotation)
                {
                    Editor.AnnotationPainter.Paint(dc, mark, Surface.Effects, Document.Image, 1);
                }
            }

            dc.Pop();
            dc.Pop();
            DrawMarkedRange(dc, picture, at); // the Start and Stop stamps
        }

        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(picture.PixelWidth, picture.PixelHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        PreviewImage.Source = bitmap;
    }

    private void CloseLiveMarks()
    {
        CloseStamps();
        _marksWindow?.Close();
        _marksWindow = null;
    }

    /// <summary>The latest lined-up view of the area, the right way round (frames are kept transposed sideways).</summary>
    private PixelBuffer? ViewFrameOriented()
    {
        if (_viewFrame is not { } canonical)
        {
            return null;
        }

        return _viewFrameOriented ??= _liveAxis == StitchAxis.Vertical ? canonical : canonical.Transpose();
    }

    /// <summary>
    /// Pauses the capture and freezes the area as it looks now, so it can be drawn on (a tool was picked, or the lit
    /// direction was pressed again). Returns false when there's no view to freeze yet.
    /// </summary>
    private bool SuspendLiveForEditing()
    {
        if (_mode != OverlayMode.Live || _engine is not { } engine || ViewFrameOriented() is not { } frame)
        {
            return false;
        }

        if (frame.Width != _selection.Width || frame.Height != _selection.Height)
        {
            Log.Warn($"The captured view is {frame.Width}×{frame.Height}, the area {_selection.Width}×{_selection.Height}; not editing.");
            return false;
        }

        engine.SetPaused(true);
        _livePaused = false; // paused for drawing, which IsLiveSuspended tells

        // Move what was drawn so far onto this scroll position, and put the area's current look under the marks
        // (so blur and the like use what's there now).
        int shift = _marksOffset - _viewOffset;
        var marks = Document.Annotations
            .Select(a => shift == 0 ? a : _liveAxis == StitchAxis.Vertical ? a.Offset(0, shift) : a.Offset(shift, 0))
            .ToImmutableList();
        _marksOffset = _viewOffset;
        var image = Document.Image.WithPatches([(frame, _selection.X, _selection.Y)]);
        _history = History<EditorDocument>.Start(new EditorDocument(image, marks));
        OnDocumentChanged();

        LiveFrameImage.Source = BitmapInterop.ToBitmapSource(frame, opaque: true);
        PlaceRect(LiveFrameImage, ToDip(_selection));
        LiveFrameImage.Visibility = Visibility.Visible;

        _suspendedEngine = engine;
        _mode = OverlayMode.Selected;
        _armedDirection = null;
        _marksWindow?.HideMarks(); // the overlay shows the marks itself now
        _appliedRegionKey = string.Empty;
        if (_hwnd != IntPtr.Zero)
        {
            WindowRegion.Clear(_hwnd); // the frozen view covers the area, so it can be drawn on
        }

        Log.Info($"Scrolling capture paused for drawing at offset {_viewOffset}.");
        SyncDirectionButtons();
        UpdateLiveButtons();
        LayoutChrome();
        return true;
    }

    /// <summary>
    /// Back to capturing after drawing (a direction, the capture bar's resume, or Esc). Nothing scrolls by itself: the
    /// capture follows your scrolling again. The tool in use waits, lit, until you stop again.
    /// </summary>
    private void ResumeLiveCapture(ScrollDirection? direction)
    {
        if (_suspendedEngine is not { } engine)
        {
            return;
        }

        if (_textGrab)
        {
            SetTextGrab(false);
        }

        PauseTools();
        _suspendedEngine = null;
        LiveFrameImage.Visibility = Visibility.Collapsed;
        LiveFrameImage.Source = null;
        _mode = OverlayMode.Live;
        _appliedRegionKey = string.Empty;
        _livePaused = false;
        var go = direction is { } d && d.Axis() == _liveAxis ? d : _liveDirection;
        _liveDirection = go;
        _armedDirection = go;
        engine.SetPaused(false);

        Log.Info($"Scrolling capture goes on ({go}) after drawing.");
        MarkLiveActivity();
        SyncToolButtons();
        SyncDirectionButtons();
        UpdateLiveButtons();
        LayoutChrome();
        UpdateLiveMarks(moving: false);
    }

    /// <summary>
    /// Save, copy or print while stopped mid-capture: the whole long screenshot, with the marks, goes there.
    /// </summary>
    private void FinishFromSuspended(CaptureAction action, string? savePath = null, CaptureExport? export = null)
    {
        if (_suspendedEngine is null)
        {
            return;
        }

        CommitTextEditing();
        CloseOptions();
        CloseOutputPanel();
        _suspendedEngine = null;
        LiveFrameImage.Visibility = Visibility.Collapsed;
        _mode = OverlayMode.Live; // FinishLiveAsync takes it from a running capture
        _ = FinishLiveAsync($"{action} after stopping", action, savePath, export);
    }

    /// <summary>Where the marks go on the long screenshot: the first frame's placement, moved to their scroll position.</summary>
    /// <remarks>
    /// Once marks have been moved with the page (stopped further along), where they sit now says nothing about the
    /// sticky header or footer: content can have scrolled under the header. They are all placed as page content then.
    /// </remarks>
    private FramePlacement PlacementForMarks(FramePlacement firstFrame) =>
        _marksOffset == 0
            ? firstFrame
            : firstFrame with { BodyShift = firstFrame.BodyShift + _marksOffset, HeaderLines = 0, FooterLines = 0 };
}
