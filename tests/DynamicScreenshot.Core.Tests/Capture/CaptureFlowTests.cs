using DynamicScreenshot.Core.Capture;

namespace DynamicScreenshot.Core.Tests.Capture;

public sealed class CaptureFlowTests
{
    [Fact]
    public void ScrollingCapture_FollowsTheExpectedPath()
    {
        var state = CaptureState.Idle;
        CaptureTrigger[] triggers =
        [
            CaptureTrigger.Open, CaptureTrigger.Select, CaptureTrigger.StartLive,
            CaptureTrigger.Pause, CaptureTrigger.Resume, CaptureTrigger.Finish,
        ];

        foreach (var trigger in triggers)
        {
            state = CaptureFlow.Next(state, trigger);
        }

        Assert.Equal(CaptureState.Completed, state);
    }

    [Theory]
    [InlineData(CaptureState.Idle, CaptureTrigger.Finish)]
    [InlineData(CaptureState.Selecting, CaptureTrigger.StartLive)]
    [InlineData(CaptureState.Live, CaptureTrigger.Select)]
    [InlineData(CaptureState.Completed, CaptureTrigger.Cancel)]
    public void Next_RejectsInvalidTransitions(CaptureState state, CaptureTrigger trigger)
    {
        Assert.False(CaptureFlow.TryNext(state, trigger, out _));
        Assert.Throws<InvalidOperationException>(() => CaptureFlow.Next(state, trigger));
    }

    [Fact]
    public void EditorTools_AppearOnlyAfterCompletion()
    {
        foreach (var state in Enum.GetValues<CaptureState>())
        {
            Assert.Equal(state == CaptureState.Completed, CaptureFlow.ShowsEditorTools(state));
        }
    }

    [Fact]
    public void Selection_CanOnlyChangeBeforeCapturing()
    {
        Assert.True(CaptureFlow.AllowsSelectionChanges(CaptureState.RegionSelected));
        Assert.False(CaptureFlow.AllowsSelectionChanges(CaptureState.Live));
        Assert.True(CaptureFlow.IsLive(CaptureState.Paused));
        Assert.True(CaptureFlow.IsFinal(CaptureState.Cancelled));
    }
}
