using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.Core.Tests.Stitching;

public sealed class ScrollPacerTests
{
    [Fact]
    public void Learn_PicksWholeNotchesThatKeepOverlap()
    {
        var pacer = new ScrollPacer().Learn(deltaSent: 120, displacement: 100, movingLength: 600);

        Assert.Equal(100, pacer.PixelsPerNotch);
        Assert.Equal(360, pacer.Delta); // 3 notches = 300 px of a 600 px view
    }

    [Fact]
    public void Learn_UsesPartialNotches_ForSmallAreas()
    {
        var pacer = new ScrollPacer().Learn(deltaSent: 120, displacement: 100, movingLength: 150);

        Assert.Equal(90, pacer.Delta); // ideal 99 rounded down to 30-unit steps = 75 px of a 150 px view
    }

    [Fact]
    public void Learn_IgnoresMeaninglessSamples()
    {
        var pacer = new ScrollPacer();

        Assert.Same(pacer, pacer.Learn(0, 100, 600));
        Assert.Same(pacer, pacer.Learn(120, 0, 600));
    }

    [Fact]
    public void AfterOvershoot_HalvesTheStepDownToTheMinimum()
    {
        var pacer = new ScrollPacer { Delta = 90 };

        Assert.Equal(45, pacer.AfterOvershoot().Delta);
        Assert.Equal(ScrollPacer.MinDelta, pacer.AfterOvershoot().AfterOvershoot().Delta);
    }

    [Fact]
    public void AfterStall_RestoresAFullNotch()
    {
        Assert.Equal(ScrollPacer.NotchDelta, new ScrollPacer { Delta = 60 }.AfterStall().Delta);
        Assert.Equal(480, new ScrollPacer { Delta = 480 }.AfterStall().Delta);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(6, 0)]
    [InlineData(500, 1)]
    public void SpeedFromDrag_MapsDistanceToSpeed(double distance, double expected)
    {
        Assert.Equal(expected, ScrollPacer.SpeedFromDrag(distance), 3);
    }

    [Fact]
    public void DeltaForSpeed_ScalesWithSpeed()
    {
        var pacer = new ScrollPacer { Delta = 360 };

        Assert.Equal(0, pacer.DeltaForSpeed(0));
        Assert.Equal(360, pacer.DeltaForSpeed(1));
        Assert.InRange(pacer.DeltaForSpeed(0.2), ScrollPacer.MinDelta, 240);
    }
}
