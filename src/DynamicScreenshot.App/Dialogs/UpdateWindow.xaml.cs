using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using DynamicScreenshot.App.Controls;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Updates;

namespace DynamicScreenshot.App.Dialogs;

/// <summary>
/// The update window, in two modes. Offering an update: the versions, release date and download size, the new
/// features as a tidy list, and Update now / Remind me later / Skip this version; Update now shows each step (download
/// with its size and speed, install, reopen) and hands over to the installer. After an update: the same feature list
/// under "Updated", with a single Got it.
/// </summary>
internal partial class UpdateWindow : Window
{
    private const double MinNotesHeight = 120;
    private static readonly TimeSpan InstallPause = TimeSpan.FromMilliseconds(900);
    private static readonly Brush BottomFade = CreateBottomFade();

    private readonly ReleaseInfo _release;
    private readonly Action? _exitApp;
    private readonly Step _downloadStep;
    private readonly Step _installStep;
    private readonly Step _reopenStep;
    private CancellationTokenSource? _download;
    private bool _busy;

    private UpdateWindow(ReleaseInfo release, bool isWhatsNew, Action? exitApp, Version? from)
    {
        _release = release;
        _exitApp = exitApp;
        IsWhatsNew = isWhatsNew;
        InitializeComponent();
        Topmost = true; // seen even over a full-screen app; it lets go once the user moves on (Deactivated)

        TitleText.Text = DisplayTitle(release);
        ToText.Text = Short(release.Version);
        ReleaseNotesView.Fill(NotesPanel, ReleaseNotes.Parse(release.Notes), this, OpenLink);
        _downloadStep = new Step("Download", this);
        _installStep = new Step("Install", this);
        _reopenStep = new Step("Reopen", this);
        StepsPanel.Children.Add(_downloadStep.View);
        StepsPanel.Children.Add(_installStep.View);
        StepsPanel.Children.Add(_reopenStep.View);

        if (isWhatsNew)
        {
            ShowAsWhatsNew(from);
        }
        else
        {
            ShowAsOffer();
        }

        Header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        };
        PreviewKeyDown += OnKey;
        NotesScroll.ScrollChanged += (_, _) => UpdateScrollFade();
        Loaded += (_, _) =>
        {
            FitToScreen();
            UpdateScrollFade();
            AnimateIn();
        };
        Deactivated += (_, _) => Topmost = false;
        Closed += (_, _) => _download?.Cancel();
    }

    /// <summary>Shown after an update rather than to offer one.</summary>
    public bool IsWhatsNew { get; }

    public static UpdateWindow ForUpdate(ReleaseInfo release, Action exitApp) => new(release, isWhatsNew: false, exitApp, from: null);

    public static UpdateWindow ForWhatsNew(ReleaseInfo release, Version? from) => new(release, isWhatsNew: true, exitApp: null, from);

    private void ShowAsOffer()
    {
        FromText.Text = Short(Updater.CurrentVersion);
        var asset = Updater.AssetFor(_release);
        MetaText.Text = Join(Released(_release.PublishedAt), asset is { Size: > 0 } ? $"{Megabytes(asset.Size)} download" : null);
        if (asset is null)
        {
            UpdateLabel.Text = "Open download page";
            UpdateIcon.Data = (Geometry)FindResource("Icon.External");
            HintText.Text = "This copy can't update itself. The download page opens in your browser.";
        }
    }

    private void ShowAsWhatsNew(Version? from)
    {
        Eyebrow.Text = "UPDATED";
        Eyebrow.Foreground = (Brush)FindResource("Brush.Success");
        NotesLabel.Text = "WHAT'S NEW IN THIS VERSION";
        if (from is null)
        {
            FromChip.Visibility = Visibility.Collapsed;
            VersionArrow.Visibility = Visibility.Collapsed;
        }
        else
        {
            FromText.Text = Short(from);
        }

        MetaText.Text = Join("Installed and ready", Released(_release.PublishedAt));
        HintRow.Visibility = Visibility.Collapsed;
        SkipButton.Visibility = Visibility.Collapsed;
        LaterButton.Visibility = Visibility.Collapsed;
        CloseButton.ToolTip = "Close";
        UpdateLabel.Text = "Got it";
        UpdateIcon.Data = (Geometry)FindResource("Icon.Check");
    }

    private async void OnUpdate(object sender, RoutedEventArgs e)
    {
        if (IsWhatsNew)
        {
            Close();
            return;
        }

        var asset = Updater.AssetFor(_release);
        if (asset is null)
        {
            OpenLink(_release.PageUrl);
            Close();
            return;
        }

        if (_busy)
        {
            return;
        }

        _busy = true;
        _download = new CancellationTokenSource();
        ShowWorking();
        var clock = Stopwatch.StartNew();
        var progress = new Progress<DownloadProgress>(p => ShowProgress(p, clock.Elapsed));
        var current = _downloadStep;
        try
        {
            string file = await Updater.DownloadAsync(asset, progress, _download.Token);
            SetProgress(1);
            _downloadStep.Set(StepState.Done);
            current = _installStep;
            _installStep.Set(StepState.Active);
            ProgressTitle.Text = "Installing";
            ProgressDetail.Text = "Dynamic Screenshot closes now and opens again by itself";
            await Task.Delay(InstallPause, _download.Token); // so the step can be seen before the app closes

            Log.Info($"Applying update {_release.Tag} from {asset.Name}.");
            Updater.Apply(file, _release);
            _installStep.Set(StepState.Done);
            _reopenStep.Set(StepState.Active);
            _exitApp?.Invoke();
        }
        catch (OperationCanceledException) when (_download.IsCancellationRequested)
        {
            // Cancelled: the window is closing.
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException
                                       or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Warn("The update could not be installed.", ex);
            current.Set(StepState.Failed);
            ShowFailure(current == _downloadStep
                ? "The download didn't finish. Check your internet connection and try again."
                : $"The update couldn't be installed ({ex.Message}). Try again, or get it from the release page.");
        }
    }

    private void OnLater(object sender, RoutedEventArgs e) => Close(); // closing also cancels a running download

    private void OnSkip(object sender, RoutedEventArgs e)
    {
        Updater.Skip(_release);
        Close();
    }

    private void OnOpenPage(object sender, RoutedEventArgs e) => OpenLink(_release.PageUrl);

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && UpdateButton.IsEnabled)
        {
            OnUpdate(this, e);
            e.Handled = true;
        }
    }

    /// <summary>Downloading: the choices give way to the steps; Cancel stays.</summary>
    private void ShowWorking()
    {
        HintRow.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        SkipButton.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        UpdateButton.IsEnabled = false;
        UpdateLabel.Text = "Updating…";
        LaterButton.Content = "Cancel";
        ProgressTitle.Text = "Downloading the update";
        ProgressDetail.Text = "Connecting…";
        SetProgress(0);
        _downloadStep.Set(StepState.Active);
        _installStep.Set(StepState.Pending);
        _reopenStep.Set(StepState.Pending);
    }

    private void ShowFailure(string message)
    {
        _busy = false;
        ErrorText.Text = message;
        ErrorPanel.Visibility = Visibility.Visible;
        SkipButton.Visibility = Visibility.Visible;
        UpdateButton.IsEnabled = true;
        UpdateLabel.Text = "Try again";
        LaterButton.Content = "Remind me later";
    }

    private void ShowProgress(DownloadProgress progress, TimeSpan elapsed)
    {
        if (!_busy)
        {
            return;
        }

        SetProgress(progress.Fraction);
        double seconds = elapsed.TotalSeconds;
        string amount = progress.Total > 0
            ? $"{Megabytes(progress.Received)} of {Megabytes(progress.Total)}"
            : Megabytes(progress.Received);
        string? speed = seconds > 0.5 ? $"{Megabytes(progress.Received / seconds)}/s" : null;
        string? left = null;
        if (progress.Total > 0 && progress.Received > 0 && seconds > 1)
        {
            double remaining = (progress.Total - progress.Received) / (progress.Received / seconds);
            left = remaining < 60 ? $"{Math.Max(1, Math.Ceiling(remaining)):0} s left" : $"{Math.Ceiling(remaining / 60):0} min left";
        }

        ProgressTitle.Text = progress.Total > 0 ? $"Downloading the update · {progress.Fraction:P0}" : "Downloading the update";
        ProgressDetail.Text = Join(amount, speed, left);
    }

    private void SetProgress(double fraction)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        DoneColumn.Width = new GridLength(fraction, GridUnitType.Star);
        RestColumn.Width = new GridLength(1 - fraction, GridUnitType.Star);
    }

    /// <summary>
    /// On a small screen (a 1366x768 laptop) the notes area gives up height so the whole window, buttons included,
    /// stays on screen; it scrolls instead.
    /// </summary>
    private void FitToScreen()
    {
        var area = SystemParameters.WorkArea;
        double overflow = ActualHeight - area.Height;
        if (overflow <= 0)
        {
            return;
        }

        NotesScroll.MaxHeight = Math.Max(MinNotesHeight, NotesScroll.MaxHeight - overflow);
        UpdateLayout();
        Top = Math.Max(area.Top, area.Top + ((area.Height - ActualHeight) / 2));
    }

    /// <summary>The list fades out at the bottom while there is more to scroll to, so nothing looks cut off.</summary>
    private void UpdateScrollFade() =>
        NotesScroll.OpacityMask = NotesScroll.VerticalOffset < NotesScroll.ScrollableHeight - 1 ? BottomFade : null;

    /// <summary>A gentle fade and rise when the window appears.</summary>
    private void AnimateIn()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        CardShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
    }

    private static Brush CreateBottomFade()
    {
        var fade = new LinearGradientBrush(
            [new GradientStop(Colors.Black, 0), new GradientStop(Colors.Black, 0.84), new GradientStop(Colors.Transparent, 1)],
            new Point(0, 0),
            new Point(0, 1));
        fade.Freeze();
        return fade;
    }

    private static void OpenLink(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            url = Updater.ReleasesPage;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Warn($"Could not open {url}.", ex);
        }
    }

    /// <summary>The release's title, or "Dynamic Screenshot 1.2.0" when the title is only the tag.</summary>
    private static string DisplayTitle(ReleaseInfo release)
    {
        string title = release.Title.Trim();
        return title.Length == 0 || ReleaseInfo.TryParseVersion(title, out _)
            ? $"{AppPaths.ProductName} {Short(release.Version)}"
            : title;
    }

    private static string? Released(DateTimeOffset? date) =>
        date is { } when ? $"Released {when.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : null;

    private static string Megabytes(double bytes) =>
        (bytes / (1024 * 1024)).ToString(bytes >= 10 * 1024 * 1024 ? "0" : "0.0", CultureInfo.CurrentCulture) + " MB";

    private static string Join(params string?[] parts) => string.Join("  ·  ", parts.Where(part => !string.IsNullOrEmpty(part)));

    private static string Short(Version version) => version.Revision > 0 ? version.ToString(4) : version.ToString(3);

    private enum StepState
    {
        Pending,
        Active,
        Done,
        Failed,
    }

    /// <summary>One of Download, Install, Reopen: a dot while waiting, a spinner while running, then a check (or a cross).</summary>
    private sealed class Step
    {
        private readonly Ellipse _dot;
        private readonly Spinner _spinner;
        private readonly IconGlyph _mark;
        private readonly TextBlock _label;
        private readonly FrameworkElement _theme;

        public Step(string label, FrameworkElement theme)
        {
            _theme = theme;
            _dot = new Ellipse { Width = 7, Height = 7, Fill = Brush("Brush.TextMuted") };
            _spinner = new Spinner { Width = 14, Height = 14, Visibility = Visibility.Collapsed };
            _mark = new IconGlyph { IconSize = 14, StrokeWidth = 2.8, Visibility = Visibility.Collapsed };
            var slot = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            slot.Children.Add(_dot);
            slot.Children.Add(_spinner);
            slot.Children.Add(_mark);
            _label = new TextBlock { Text = label, FontSize = 12, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var view = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 0) };
            view.Children.Add(slot);
            view.Children.Add(_label);
            View = view;
            Set(StepState.Pending);
        }

        public FrameworkElement View { get; }

        public void Set(StepState state)
        {
            _dot.Visibility = state == StepState.Pending ? Visibility.Visible : Visibility.Collapsed;
            _spinner.Visibility = state == StepState.Active ? Visibility.Visible : Visibility.Collapsed;
            _mark.Visibility = state is StepState.Done or StepState.Failed ? Visibility.Visible : Visibility.Collapsed;
            if (state is StepState.Done or StepState.Failed)
            {
                bool done = state == StepState.Done;
                _mark.Data = (Geometry)_theme.FindResource(done ? "Icon.Check" : "Icon.Close");
                _mark.Foreground = Brush(done ? "Brush.Success" : "Brush.Danger");
            }

            _label.Foreground = Brush(state switch
            {
                StepState.Active => "Brush.Text",
                StepState.Failed => "Brush.Danger",
                StepState.Done => "Brush.TextSecondary",
                _ => "Brush.TextMuted",
            });
            _label.FontWeight = state == StepState.Active ? FontWeights.SemiBold : FontWeights.Normal;
        }

        private Brush Brush(string key) => (Brush)_theme.FindResource(key);
    }
}
