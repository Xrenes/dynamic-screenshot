using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.Core.Tests.Stitching;

public sealed class WheelNotchesTests
{
    [Theory]
    [InlineData(120, 1)]
    [InlineData(-120, -1)]
    public void Add_GivesOneNotch_ForEachClickOfAStandardWheel(int delta, int expected)
    {
        var (notch, next) = new WheelNotches().Add(delta);

        Assert.Equal(expected, notch);
        Assert.Equal(0, next.Remainder);
    }

    [Fact]
    public void Add_CollectsSmallSteps_UntilAWholeNotchHasTurned()
    {
        // Touchpads and high-resolution wheels send many small steps for one notch.
        var wheel = new WheelNotches();
        var notches = new List<int>();
        for (int i = 0; i < 4; i++)
        {
            (int notch, wheel) = wheel.Add(30);
            notches.Add(notch);
        }

        Assert.Equal([0, 0, 0, 1], notches);
        Assert.Equal(0, wheel.Remainder);
    }

    [Fact]
    public void Add_StartsAgain_WhenTheWheelTurnsTheOtherWay()
    {
        var (_, half) = new WheelNotches().Add(60);

        var (notch, next) = half.Add(-120);

        Assert.Equal(-1, notch); // the half notch the other way doesn't swallow this one
        Assert.Equal(0, next.Remainder);
    }

    [Theory]
    [InlineData(300, 1, 60)]
    [InlineData(-300, -1, -60)]
    public void Add_GivesOneNotch_ForAFastSpin_AndKeepsThePartialNotch(int delta, int expectedNotch, int expectedRemainder)
    {
        var (notch, next) = new WheelNotches().Add(delta);

        Assert.Equal(expectedNotch, notch); // one step per wheel message, so a free-spinning wheel can't queue a burst
        Assert.Equal(expectedRemainder, next.Remainder);
        Assert.Equal(expectedNotch, next.Add(expectedRemainder).Notch);
    }

    [Fact]
    public void Add_IgnoresAnEmptyMessage()
    {
        var (notch, next) = new WheelNotches().Add(0);

        Assert.Equal(0, notch);
        Assert.Equal(0, next.Remainder);
    }
}
