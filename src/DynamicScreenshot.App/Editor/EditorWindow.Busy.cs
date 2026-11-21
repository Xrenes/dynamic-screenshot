using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Animation;

namespace DynamicScreenshot.App.Editor;

/// <summary>What a long job is doing right now; <paramref name="Fraction"/> (0..1) shows a progress bar.</summary>
internal sealed record BusyStatus(string Detail, double? Fraction = null);

/// <summary>The loading card shown over the editor while a long job runs (saving, copying, reading text, opening).</summary>
internal partial class EditorWindow
{
    private static readonly TimeSpan BusyFadeDelay = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan BusyFadeIn = TimeSpan.FromMilliseconds(160);
    private static readonly TimeSpan BusyMinimumVisible = TimeSpan.FromMilliseconds(700);

    private int _busyJobs;

    /// <summary>True while a long job runs; editing is blocked meanwhile.</summary>
    internal bool IsBusy => _busyJobs > 0;

    /// <summary>
    /// Runs <paramref name="work"/> behind the loading card. The card fades in only after a short moment (quick jobs
    /// never flash it), and once it has appeared it stays at least <see cref="BusyMinimumVisible"/> so it never blinks.
    /// </summary>
    private async Task<T> RunBusyAsync<T>(string title, Func<IProgress<BusyStatus>, Task<T>> work)
    {
        _busyJobs++;
        ShowBusy(title);
        var clock = Stopwatch.StartNew();
        try
        {
            return await work(new Progress<BusyStatus>(UpdateBusy));
        }
        finally
        {
            var shownFor = clock.Elapsed - BusyFadeDelay;
            if (shownFor > TimeSpan.Zero && shownFor < BusyMinimumVisible)
            {
                await Task.Delay(BusyMinimumVisible - shownFor);
            }

            if (--_busyJobs == 0)
            {
                HideBusy();
            }
        }
    }

    private void ShowBusy(string title)
    {
        CommitTextEditing();
        CloseFlyout();
        BusyTitle.Text = title;
        BusyDetail.Text = string.Empty;
        BusyBar.Visibility = Visibility.Collapsed;
        BusyOverlay.Visibility = Visibility.Visible;
        BusyOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, BusyFadeIn) { BeginTime = BusyFadeDelay });
    }

    private void UpdateBusy(BusyStatus status)
    {
        if (!IsBusy)
        {
            return;
        }

        BusyDetail.Text = status.Detail;
        if (status.Fraction is { } fraction)
        {
            BusyBar.Visibility = Visibility.Visible;
            BusyFill.Width = Math.Clamp(fraction, 0, 1) * (BusyBar.ActualWidth > 0 ? BusyBar.ActualWidth : 230);
        }
    }

    private void HideBusy()
    {
        BusyOverlay.BeginAnimation(OpacityProperty, null);
        BusyOverlay.Opacity = 0;
        BusyOverlay.Visibility = Visibility.Collapsed;
    }

    /// <summary>Progress from 0 to 1 for one stage of a job, shown with its own description.</summary>
    private static IProgress<double> Stage(IProgress<BusyStatus> busy, string detail) =>
        new Progress<double>(fraction => busy.Report(new BusyStatus(detail, fraction)));
}
