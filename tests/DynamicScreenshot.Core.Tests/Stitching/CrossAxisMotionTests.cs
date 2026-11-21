using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.Core.Tests.Stitching;

public sealed class CrossAxisMotionTests
{
    private static readonly PixelBuffer Page = TestImages.Document(900, 3000);

    [Fact]
    public void Moved_IsTrue_WhenASidewaysCaptureScrolledDown()
    {
        // Shift + wheel makes many apps (and Chromium, for posted messages) scroll down instead of sideways.
        var before = Page.Crop(new PixelRect(100, 200, 600, 500));
        var after = Page.Crop(new PixelRect(100, 320, 600, 500));

        Assert.True(CrossAxisMotion.Moved(before, after, StitchAxis.Horizontal));
    }

    [Fact]
    public void Moved_IsFalse_WhenASidewaysCaptureScrolledSideways()
    {
        var before = Page.Crop(new PixelRect(100, 200, 600, 500));
        var after = Page.Crop(new PixelRect(180, 200, 600, 500));

        Assert.False(CrossAxisMotion.Moved(before, after, StitchAxis.Horizontal));
    }

    [Fact]
    public void Moved_IsTrue_WhenAnUpAndDownCaptureScrolledSideways()
    {
        var before = Page.Crop(new PixelRect(100, 200, 600, 500));
        var after = Page.Crop(new PixelRect(180, 200, 600, 500));

        Assert.True(CrossAxisMotion.Moved(before, after, StitchAxis.Vertical));
    }

    [Fact]
    public void Moved_IsFalse_WhenAnUpAndDownCaptureScrolledDown()
    {
        var before = Page.Crop(new PixelRect(100, 200, 600, 500));
        var after = Page.Crop(new PixelRect(100, 320, 600, 500));

        Assert.False(CrossAxisMotion.Moved(before, after, StitchAxis.Vertical));
    }

    [Theory]
    [InlineData(StitchAxis.Horizontal)]
    [InlineData(StitchAxis.Vertical)]
    public void Moved_IsFalse_WhenTheContentJumpedTooFarToMatch(StitchAxis axis)
    {
        // A big jump shows unrelated content: no evidence that it scrolled the other way.
        var before = Page.Crop(new PixelRect(100, 200, 600, 500));
        var after = Page.Crop(new PixelRect(100, 1800, 600, 500));

        Assert.False(CrossAxisMotion.Moved(before, after, axis));
    }

    [Fact]
    public void Moved_IsFalse_WhenNothingMoved()
    {
        var frame = Page.Crop(new PixelRect(100, 200, 600, 500));

        Assert.False(CrossAxisMotion.Moved(frame, PixelBuffer.Copy(frame.Width, frame.Height, frame.Pixels), StitchAxis.Horizontal));
    }
}
