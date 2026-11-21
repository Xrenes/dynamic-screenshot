using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.Core.Tests.Stitching;

public sealed class AxisPickerTests
{
    [Theory]
    [InlineData(0, 10)] // too short to tell
    [InlineData(9, 11)] // diagonal and still short
    [InlineData(25, 30)] // diagonal: wait for a clearer move
    public void FromDrag_Waits_UntilTheMoveIsClear(double dx, double dy)
    {
        Assert.Null(AxisPicker.FromDrag(dx, dy));
    }

    [Theory]
    [InlineData(0, 20, StitchAxis.Vertical)]
    [InlineData(6, -24, StitchAxis.Vertical)] // up, drifting a little to the side
    [InlineData(-30, 8, StitchAxis.Horizontal)]
    [InlineData(40, 42, StitchAxis.Vertical)] // still diagonal far out: a tie goes to up and down
    [InlineData(52, 40, StitchAxis.Horizontal)] // still diagonal far out: the larger part wins
    public void FromDrag_PicksTheAxis_OnceTheMoveIsClear(double dx, double dy, StitchAxis expected)
    {
        Assert.Equal(expected, AxisPicker.FromDrag(dx, dy));
    }
}
