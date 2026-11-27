namespace DynamicScreenshot.Core.Capture;

public enum CaptureState
{
    Idle,
    Selecting,
    RegionSelected,
    Live,
    Paused,
    Completed,
    Cancelled,
}

public enum CaptureTrigger
{
    Open,
    Select,
    ClearSelection,
    StartLive,
    Pause,
    Resume,
    Finish,
    Cancel,

    /// <summary>The scrolling capture stops before anything was captured: back to the selected area.</summary>
    StopLive,
}

/// <summary>
/// The capture state machine. Editing tools appear on the selected area (as in Lightshot) and again after the
/// capture; they pause while a live (scrolling) capture runs, which can always be paused, finished, cancelled, or
/// stopped to go back to the area.
/// </summary>
public static class CaptureFlow
{
    private static readonly Dictionary<(CaptureState, CaptureTrigger), CaptureState> Transitions = new()
    {
        [(CaptureState.Idle, CaptureTrigger.Open)] = CaptureState.Selecting,
        [(CaptureState.Selecting, CaptureTrigger.Select)] = CaptureState.RegionSelected,
        [(CaptureState.Selecting, CaptureTrigger.Cancel)] = CaptureState.Cancelled,
        [(CaptureState.RegionSelected, CaptureTrigger.Select)] = CaptureState.RegionSelected,
        [(CaptureState.RegionSelected, CaptureTrigger.ClearSelection)] = CaptureState.Selecting,
        [(CaptureState.RegionSelected, CaptureTrigger.StartLive)] = CaptureState.Live,
        [(CaptureState.RegionSelected, CaptureTrigger.Finish)] = CaptureState.Completed,
        [(CaptureState.RegionSelected, CaptureTrigger.Cancel)] = CaptureState.Cancelled,
        [(CaptureState.Live, CaptureTrigger.Pause)] = CaptureState.Paused,
        [(CaptureState.Live, CaptureTrigger.Finish)] = CaptureState.Completed,
        [(CaptureState.Live, CaptureTrigger.Cancel)] = CaptureState.Cancelled,
        [(CaptureState.Live, CaptureTrigger.StopLive)] = CaptureState.RegionSelected,
        [(CaptureState.Paused, CaptureTrigger.Resume)] = CaptureState.Live,
        [(CaptureState.Paused, CaptureTrigger.Finish)] = CaptureState.Completed,
        [(CaptureState.Paused, CaptureTrigger.Cancel)] = CaptureState.Cancelled,
        [(CaptureState.Paused, CaptureTrigger.StopLive)] = CaptureState.RegionSelected,
    };

    public static bool TryNext(CaptureState state, CaptureTrigger trigger, out CaptureState next) =>
        Transitions.TryGetValue((state, trigger), out next);

    public static CaptureState Next(CaptureState state, CaptureTrigger trigger) =>
        TryNext(state, trigger, out var next)
            ? next
            : throw new InvalidOperationException($"'{trigger}' is not allowed while the capture is {state}.");

    /// <summary>Editing tools are shown on the selected area (Lightshot style) and once the capture is complete.</summary>
    public static bool ShowsEditorTools(CaptureState state) => state is CaptureState.RegionSelected or CaptureState.Completed;

    /// <summary>The tools pause (and come back afterwards) while the scrolling capture runs.</summary>
    public static bool ToolsPaused(CaptureState state) => IsLive(state);

    /// <summary>The selection rectangle may be drawn, moved or resized only before capturing starts.</summary>
    public static bool AllowsSelectionChanges(CaptureState state) => state is CaptureState.Selecting or CaptureState.RegionSelected;

    public static bool IsLive(CaptureState state) => state is CaptureState.Live or CaptureState.Paused;

    public static bool IsFinal(CaptureState state) => state is CaptureState.Completed or CaptureState.Cancelled;
}
