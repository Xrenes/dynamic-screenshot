using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.Core.Tests.Stitching;

public sealed class FrameAlignerTests
{
    private static readonly PixelBuffer Page = TestImages.Document(900, 3000);

    [Theory]
    [InlineData(1)]
    [InlineData(37)]
    [InlineData(250)]
    [InlineData(480)]
    public void Align_ReturnsPositiveDisplacement_WhenViewScrollsDown(int distance)
    {
        var previous = Page.CropRows(100, 600);
        var current = Page.CropRows(100 + distance, 600);

        var result = FrameAligner.Align(previous, current);

        Assert.Equal(AlignmentOutcome.Moved, result.Outcome);
        Assert.Equal(distance, result.Displacement);
        Assert.True(result.Confidence > 0.9, $"confidence {result.Confidence:0.00}");
    }

    [Fact]
    public void Align_ReturnsNegativeDisplacement_WhenViewScrollsUp()
    {
        var result = FrameAligner.Align(Page.CropRows(1000, 600), Page.CropRows(700, 600));

        Assert.Equal(AlignmentOutcome.Moved, result.Outcome);
        Assert.Equal(-300, result.Displacement);
    }

    [Fact]
    public void Align_ReturnsStill_ForIdenticalFrames()
    {
        var frame = Page.CropRows(0, 600);

        var result = FrameAligner.Align(frame, PixelBuffer.Copy(frame.Width, frame.Height, frame.Pixels));

        Assert.Equal(AlignmentOutcome.Still, result.Outcome);
    }

    [Fact]
    public void Align_Fails_ForUnrelatedContent()
    {
        var other = TestImages.Document(900, 600, seed: 99);

        var result = FrameAligner.Align(Page.CropRows(0, 600), other);

        Assert.Equal(AlignmentOutcome.Failed, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public void Align_Fails_WhenFramesDoNotOverlap()
    {
        var result = FrameAligner.Align(Page.CropRows(0, 600), Page.CropRows(700, 600));

        Assert.Equal(AlignmentOutcome.Failed, result.Outcome);
    }

    [Fact]
    public void Align_Fails_WhenFrameSizeChanges()
    {
        var result = FrameAligner.Align(Page.CropRows(0, 600), Page.CropRows(0, 500));

        Assert.Equal(AlignmentOutcome.Failed, result.Outcome);
    }

    [Fact]
    public void Align_DetectsStickyHeaderAndFooter()
    {
        var header = TestImages.Bar(900, 40);
        var footer = TestImages.Bar(900, 30, color: 0x5F203A);
        var previous = PixelBuffer.StackVertically([header, Page.CropRows(0, 530), footer]);
        var current = PixelBuffer.StackVertically([header, Page.CropRows(200, 530), footer]);

        var result = FrameAligner.Align(previous, current);

        Assert.Equal(AlignmentOutcome.Moved, result.Outcome);
        Assert.Equal(200, result.Displacement);
        Assert.True(result.HeaderLines >= 40, $"header {result.HeaderLines}");
        Assert.True(result.FooterLines >= 30, $"footer {result.FooterLines}");
    }

    [Fact]
    public void Align_ReportsScrollbarAsUnstableTrailingStrip()
    {
        var previous = TestImages.WithScrollbar(Page.CropRows(0, 600), 0, Page.Height);
        var current = TestImages.WithScrollbar(Page.CropRows(300, 600), 300, Page.Height);

        var result = FrameAligner.Align(previous, current);

        Assert.Equal(AlignmentOutcome.Moved, result.Outcome);
        Assert.Equal(300, result.Displacement);
        Assert.Equal(12, result.TrailingUnstableColumns);
        Assert.Equal(0, result.LeadingUnstableColumns);
    }

    [Fact]
    public void Align_Succeeds_WhenTextRepeatsEveryFewRows()
    {
        // Regression: rows whose text repeats every 10 rows (like "Reply · Share" in a feed) made a second
        // offset collect half the votes, and the alignment was wrongly rejected as ambiguous.
        var page = RepeatingRows(744, rows: 60, rowHeight: 48, period: 10);

        var result = FrameAligner.Align(page.CropRows(0, 525), page.CropRows(200, 525));

        Assert.Equal(AlignmentOutcome.Moved, result.Outcome);
        Assert.Equal(200, result.Displacement);
    }

    [Fact]
    public void Align_NeverPicksAWrongOffset_ForTrulyPeriodicContent()
    {
        // Every 3 rows are identical, so offsets 96, -48 and 240 all fit equally well.
        var page = RepeatingRows(744, rows: 60, rowHeight: 48, period: 3, uniqueMarkers: false);

        var result = FrameAligner.Align(page.CropRows(0, 525), page.CropRows(96, 525));

        bool wrongAlignment = result.Outcome == AlignmentOutcome.Moved && result.Displacement != 96;
        Assert.False(wrongAlignment, $"aligned at {result.Displacement} instead of refusing");
    }

    /// <summary>Rows with a unique marker block and text that repeats every <paramref name="period"/> rows.</summary>
    private static PixelBuffer RepeatingRows(int width, int rows, int rowHeight, int period, bool uniqueMarkers = true)
    {
        var text = TestImages.Document(width, rowHeight * period, seed: 21);
        var pixels = new int[width * rows * rowHeight];
        for (int row = 0; row < rows; row++)
        {
            int source = (row % period) * rowHeight;
            for (int y = 0; y < rowHeight; y++)
            {
                text.GetRow(source + y).CopyTo(pixels.AsSpan(((row * rowHeight) + y) * width, width));
                if (uniqueMarkers && y < 40)
                {
                    pixels.AsSpan((((row * rowHeight) + y) * width) + 4, 40).Fill(TestImages.Opaque | (0x30 << 16) | (row << 8) | 0xC0);
                }
            }
        }

        return PixelBuffer.Wrap(width, rows * rowHeight, pixels);
    }

    [Fact]
    public void Align_IgnoresStaticSidebar()
    {
        var sidebar = TestImages.Document(150, 600, seed: 3);
        var previous = TestImages.SideBySide(sidebar, Page.Crop(new PixelRect(0, 0, 750, 600)));
        var current = TestImages.SideBySide(sidebar, Page.Crop(new PixelRect(0, 180, 750, 600)));

        var result = FrameAligner.Align(previous, current);

        Assert.Equal(AlignmentOutcome.Moved, result.Outcome);
        Assert.Equal(180, result.Displacement);
    }
}
