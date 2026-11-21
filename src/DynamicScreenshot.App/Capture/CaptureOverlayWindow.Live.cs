using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Live scrolling capture. The selection becomes a real hole in the overlay so the actual app shows through
/// and still receives the user's own mouse wheel. The engine scrolls (auto, drag or step), watches for
/// changes and stitches; the overlay shows progress and a live preview. Only "Done" opens the editor.
/// </summary>
public partial class CaptureOverlayWindow
{
    private const int MinLiveSize = 32;
    private static readonly TimeSpan ClickMaxDuration = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan EscapeConfirmWindow = TimeSpan.FromSeconds(2.5);

    private ScrollCaptureEngine? _engine;
    private StitchAxis _liveAxis = StitchAxis.Vertical;
    private ScrollDirection _liveDirection = ScrollDirection.Down;
    private bool _livePaused;
    private bool _liveAuto;
    private DateTime _escapeArmedUntil;
    private Border? _dragTab;
    private ScrollDirection _dragDirection;
    private Point _dragStart;
    private DateTime _dragStartedAt;
    private bool _dragMoved;

    private void HookLiveEvents()
    {
        foreach (var tab in new[] { TabUp, TabDown, TabLeft, TabRight })
        {
            tab.MouseLeftButtonDown += OnTabMouseDown;
            tab.MouseMove += OnTabMouseMove;
            tab.MouseLeftButtonUp += OnTabMouseUp;
            tab.LostMouseCapture += (_, _) => EndTabDrag();
        }
    }

    private void StartLive(ScrollDirection direction, bool autoStart)
    {
        if (_mode is OverlayMode.Live or OverlayMode.Finishing)
        {
            return;
        }

        if (_selection.Width < MinLiveSize || _selection.Height < MinLiveSize)
        {
            SizeText.Text = "Select a larger area to scroll-capture";
            return;
        }

        _mode = OverlayMode.Live;
        _liveAxis = direction.Axis();
        _liveDirection = direction;
        Cursor = Cursors.Arrow;
        SelectionActions.Visibility = Visibility.Collapsed;
        LiveActions.Visibility = Visibility.Visible;
        LiveStatus.Text = "Starting…";
        UpdateLiveButtons();
        LayoutChrome();
        if (!_visibleToScreenshots)
        {
            WindowRegion.ExcludeFromCapture(_hwnd, true);
        }

        var area = ToScreen(_selection);
        var (target, root) = WindowLocator.FindScrollTarget(area.X + (area.Width / 2), area.Y + (area.Height / 2));
        var engine = new ScrollCaptureEngine(area, _liveAxis, target, root);
        engine.Updated += snapshot => Dispatcher.InvokeAsync(() =>
        {
            if (ReferenceEquals(engine, _engine))
            {
                OnEngineUpdated(snapshot); // an engine replaced by a change of direction may still report once
            }
        });
        _engine = engine;
        engine.Start();
        // Chromium ignores wheel messages unless the window under the scroll point is its own, so make sure
        // the live hole really exposes the app there.
        var probe = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = area.X + (area.Width / 2), Y = area.Y + (area.Height / 2) });
        NativeMethods.GetWindowThreadProcessId(probe, out uint probeProcess);
        string under = probe == _hwnd
            ? "the overlay itself (hole missing)"
            : probeProcess == (uint)Environment.ProcessId ? "another Dynamic Screenshot window" : WindowLocator.GetClassName(probe);
        Log.Info($"Scrolling capture started: {area}, {_liveAxis}, target {WindowLocator.GetClassName(target)} (0x{target:X}), window under scroll point: {under}.");
        if (autoStart)
        {
            SetAuto(true);
        }
    }

    private void OnEngineUpdated(EngineSnapshot snapshot)
    {
        if (_mode is not (OverlayMode.Live or OverlayMode.Finishing))
        {
            return;
        }

        LiveSize.Text = $"{snapshot.Width:N0} × {snapshot.Height:N0} px";
        if (DateTime.UtcNow >= _escapeArmedUntil && DateTime.UtcNow >= _statusHeldUntil)
        {
            LiveStatus.Text = snapshot.Message;
        }

        _liveAuto = snapshot.IsAuto;
        _livePaused = snapshot.IsPaused;
        LiveDot.Fill = (Brush)FindResource(snapshot.Status switch
        {
            EngineStatus.Scrolling => "Brush.Danger",
            EngineStatus.Paused or EngineStatus.NeedsAttention => "Brush.Warning",
            EngineStatus.EndReached => "Brush.Success",
            EngineStatus.Failed => "Brush.Danger",
            _ => "Brush.Accent",
        });

        if (snapshot.Preview is not null)
        {
            PreviewImage.Source = snapshot.Preview;
            if (_liveAxis == StitchAxis.Vertical)
            {
                PreviewImage.VerticalAlignment = snapshot.GrowingAtStart ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                PreviewImage.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else
            {
                PreviewImage.HorizontalAlignment = snapshot.GrowingAtStart ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                PreviewImage.VerticalAlignment = VerticalAlignment.Center;
            }
        }

        UpdateLiveButtons();
        LayoutChrome();
    }

    private void UpdateLiveButtons()
    {
        AutoButton.Tag = _liveAuto ? "active" : null;
        AutoIcon.Data = (Geometry)FindResource(_liveDirection switch
        {
            ScrollDirection.Up => "Icon.AutoUp",
            ScrollDirection.Left => "Icon.AutoLeft",
            ScrollDirection.Right => "Icon.AutoRight",
            _ => "Icon.AutoDown",
        });
        PauseIcon.Data = (Geometry)FindResource(_livePaused ? "Icon.Play" : "Icon.Pause");
        PauseButton.ToolTip = _livePaused ? "Resume (P)" : "Pause (P)";
    }

    private void SetAuto(bool on)
    {
        _liveAuto = on;
        if (on && _livePaused)
        {
            _livePaused = false;
            _engine?.SetPaused(false);
        }

        _engine?.SetAuto(on ? _liveDirection : null);
        UpdateLiveButtons();
    }

    private void OnAutoToggleClick(object sender, RoutedEventArgs e) => SetAuto(!_liveAuto);

    private void OnPauseClick(object sender, RoutedEventArgs e) => TogglePause();

    private void TogglePause()
    {
        _livePaused = !_livePaused;
        _engine?.SetPaused(_livePaused);
        UpdateLiveButtons();
    }

    private async void OnFinishClick(object sender, RoutedEventArgs e) => await FinishLiveAsync();

    private bool HandleLiveKey(Key key, bool isRepeat)
    {
        switch (key)
        {
            case Key.Escape when _panAnchor is not null:
                EndPan(); // Esc first stops middle-click scrolling
                return true;
            case Key.Escape:
                if (DateTime.UtcNow < _escapeArmedUntil || _engine?.HasScrolled != true)
                {
                    _coordinator.Cancel();
                }
                else
                {
                    _escapeArmedUntil = DateTime.UtcNow + EscapeConfirmWindow;
                    LiveStatus.Text = "Press Esc again to discard, or Enter to keep it.";
                }

                return true;
            case Key.Enter:
                _ = FinishLiveAsync();
                return true;
            case Key.Space:
                SetAuto(!_liveAuto);
                return true;
            case Key.P:
                TogglePause();
                return true;
            case Key.Up or Key.Down or Key.Left or Key.Right:
                return HandleLiveArrow(key, isRepeat);
            default:
                return false;
        }
    }

    private async Task FinishLiveAsync()
    {
        if (_engine is null || _mode == OverlayMode.Finishing)
        {
            return;
        }

        StopDirectInput();
        _mode = OverlayMode.Finishing;
        LiveStatus.Text = "Finishing — putting the screenshot together…";
        LiveDot.Visibility = Visibility.Collapsed;
        FinishSpinner.Visibility = Visibility.Visible;
        PixelBuffer? image;
        try
        {
            image = await _engine.FinishAsync();
        }
        catch (Exception ex) when (ex is OutOfMemoryException or InvalidOperationException or ArgumentException or ObjectDisposedException)
        {
            Log.Error("The scrolling capture could not be put together.", ex);
            _coordinator.Fail("The scrolling capture couldn't be put together. Details were written to the log."); // never leave the overlay stuck on top
            return;
        }

        if (image is null)
        {
            _coordinator.Fail("Nothing was captured yet, so there was no screenshot to open.");
            return;
        }

        _coordinator.Complete(new CaptureResult(image, CopyOnly: false, ToScreen(_selection)));
    }

    private void OnTabMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border tab || !Enum.TryParse<ScrollDirection>(tab.Tag as string, out var direction))
        {
            return;
        }

        e.Handled = true;
        if (_mode == OverlayMode.Selected)
        {
            StartLive(direction, autoStart: false);
        }

        if (_mode != OverlayMode.Live || direction.Axis() != _liveAxis || _engine is null)
        {
            return;
        }

        _liveDirection = direction;
        if (_liveAuto)
        {
            SetAuto(false);
        }

        UpdateLiveButtons();
        _dragTab = tab;
        _dragDirection = direction;
        _dragStart = e.GetPosition(this);
        _dragStartedAt = DateTime.UtcNow;
        _dragMoved = false;
        tab.CaptureMouse();
    }

    private void OnTabMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragTab is null || !ReferenceEquals(sender, _dragTab) || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var position = e.GetPosition(this);
        double distance = _dragDirection switch
        {
            ScrollDirection.Down => position.Y - _dragStart.Y,
            ScrollDirection.Up => _dragStart.Y - position.Y,
            ScrollDirection.Right => position.X - _dragStart.X,
            _ => _dragStart.X - position.X,
        };
        if (distance > DragThreshold)
        {
            _dragMoved = true;
        }

        // The handle stretches outward with the drag; further = faster scrolling.
        double offset = Math.Clamp(distance, 0, 80);
        _dragTab.RenderTransform = _dragDirection switch
        {
            ScrollDirection.Down => new TranslateTransform(0, offset),
            ScrollDirection.Up => new TranslateTransform(0, -offset),
            ScrollDirection.Right => new TranslateTransform(offset, 0),
            _ => new TranslateTransform(-offset, 0),
        };
        _engine?.SetDrive(_dragDirection, ScrollPacer.SpeedFromDrag(distance));
    }

    private void OnTabMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragTab is null)
        {
            return;
        }

        bool wasClick = !_dragMoved && DateTime.UtcNow - _dragStartedAt < ClickMaxDuration;
        var direction = _dragDirection;
        _dragTab.ReleaseMouseCapture(); // raises LostMouseCapture → EndTabDrag
        EndTabDrag();
        if (wasClick)
        {
            _engine?.RequestStep(direction);
        }

        e.Handled = true;
    }

    private void EndTabDrag()
    {
        if (_dragTab is null)
        {
            return;
        }

        _dragTab.RenderTransform = Transform.Identity;
        _dragTab = null;
        _engine?.SetDrive(_dragDirection, 0);
    }

    private void DisposeEngine()
    {
        var engine = _engine;
        _engine = null;
        if (engine is null)
        {
            return;
        }

        engine.Cancel();
        engine.Dispose();
    }
}
