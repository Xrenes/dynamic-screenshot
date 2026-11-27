using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;

namespace DynamicScreenshot.Core.Tests.Export;

/// <summary>A printed screenshot is centered within the margins, scaled down to fit the page, and never enlarged.</summary>
public sealed class PrintLayoutTests
{
    private const double PageWidth = 800;
    private const double PageHeight = 1000;
    private const double Margin = 24;

    [Fact]
    public void SmallScreenshot_IsCenteredAtItsOwnSize() =>
        Assert.Equal(new RectD(300, 450, 200, 100), PrintLayout.Fit(200, 100, PageWidth, PageHeight, Margin));

    [Fact]
    public void WideScreenshot_IsScaledToTheWidth() =>
        Assert.Equal(new RectD(24, 406, 752, 188), PrintLayout.Fit(2000, 500, PageWidth, PageHeight, Margin));

    [Fact]
    public void TallScreenshot_IsScaledToTheHeight() =>
        Assert.Equal(new RectD(340.5, 24, 119, 952), PrintLayout.Fit(500, 4000, PageWidth, PageHeight, Margin));

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, -1)]
    public void EmptyScreenshot_IsRejected(double width, double height) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PrintLayout.Fit(width, height, PageWidth, PageHeight, Margin));
}
