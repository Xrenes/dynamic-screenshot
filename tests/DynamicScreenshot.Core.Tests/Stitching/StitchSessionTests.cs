using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.Core.Tests.Stitching;

public sealed class StitchSessionTests
{
    private const int FrameLength = 500;
    private static readonly PixelBuffer Page = TestImages.Document(700, 2400, seed: 11);

    [Fact]
    public void Compose_ReproducesThePage_WhenScrollingDown()
    {
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical);

        foreach (int offset in Steps(280, Page.Height - FrameLength, 280))
        {
            var update = session.AddFrame(Page.CropRows(offset, FrameLength));
            Assert.Equal(StitchUpdateKind.Appended, update.Kind);
        }

        var result = session.Compose();
        Assert.True(result.ContentEquals(Page), TestImages.Describe(result, Page));
        Assert.True(session.HasScrolled);
    }

    [Fact]
    public void Compose_KeepsContentThatFadesInAfterScrolling()
    {
        // Pages that fade content in as it scrolls into view: in every frame but the last, the rows it has just
        // revealed are still half-faded. Each later frame shows them complete, and those are the rows kept.
        const int step = 100;
        int last = Page.Height - FrameLength;
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical);
        foreach (int offset in Steps(step, last, step))
        {
            var frame = Page.CropRows(offset, FrameLength);
            var update = session.AddFrame(offset == last ? frame : FadeBottom(frame, step));
            Assert.Equal(StitchUpdateKind.Appended, update.Kind);
        }

        var result = session.Compose();
        Assert.True(result.ContentEquals(Page), TestImages.Describe(result, Page));
    }

    private static PixelBuffer FadeBottom(PixelBuffer frame, int rows)
    {
        var pixels = frame.ToArray();
        for (int i = (frame.Height - rows) * frame.Width; i < pixels.Length; i++)
        {
            int p = pixels[i];
            int r = (((p >> 16) & 0xFF) + 255) / 2, g = (((p >> 8) & 0xFF) + 255) / 2, b = ((p & 0xFF) + 255) / 2;
            pixels[i] = TestImages.Opaque | (r << 16) | (g << 8) | b;
        }

        return PixelBuffer.Wrap(frame.Width, frame.Height, pixels);
    }

    [Fact]
    public void Compose_ReproducesThePage_WhenScrollingUp()
    {
        int last = Page.Height - FrameLength;
        var session = new StitchSession(Page.CropRows(last, FrameLength), StitchAxis.Vertical);

        for (int offset = last - 250; offset > -250; offset -= 250)
        {
            var update = session.AddFrame(Page.CropRows(Math.Max(0, offset), FrameLength));
            Assert.Equal(StitchUpdateKind.Prepended, update.Kind);
        }

        var result = session.Compose();
        Assert.True(result.ContentEquals(Page), TestImages.Describe(result, Page));
    }

    [Theory]
    [InlineData(437, 1391)]
    [InlineData(1391, 437)] // marked in the other order
    [InlineData(700, 720)] // less than one view
    [InlineData(-300, 1500)] // a start above the first frame
    public void ComposeBetween_KeepsExactlyTheMarkedPart(int start, int stop)
    {
        const int first = 400;
        var session = new StitchSession(Page.CropRows(first, FrameLength), StitchAxis.Vertical);
        foreach (int offset in new[] { 200, 0, 250, 500, 750, 1000, 1250, 1500, 1750, 1500 })
        {
            session.AddFrame(Page.CropRows(offset, FrameLength));
        }

        var (image, placement) = session.ComposeBetween(new CaptureMarks(start, stop));

        int from = first + Math.Min(start, stop);
        var expected = Page.CropRows(from, Math.Abs(stop - start));
        Assert.True(image.ContentEquals(expected), TestImages.Describe(image, expected));
        Assert.Equal((0, first - from), placement.OffsetAt(10));
    }

    [Fact]
    public void ComposeBetween_LeavesAnUnmarkedEndOpen()
    {
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical);
        foreach (int offset in new[] { 250, 500, 750, 1000 })
        {
            session.AddFrame(Page.CropRows(offset, FrameLength));
        }

        Assert.True(session.ComposeBetween(new CaptureMarks(500, null)).Image.ContentEquals(Page.CropRows(500, 1000)));
        Assert.True(session.ComposeBetween(new CaptureMarks(null, 1000)).Image.ContentEquals(Page.CropRows(0, 1000)));
        Assert.True(session.ComposeBetween(default).Image.ContentEquals(session.Compose()));
    }

    [Fact]
    public void ComposeBetween_LeavesTheStickyHeaderOut_WhenTheStartIsBelowIt()
    {
        var header = TestImages.Bar(700, 48);
        int body = FrameLength - header.Height;
        var session = new StitchSession(WithHeader(header, 0, body), StitchAxis.Vertical);
        foreach (int offset in new[] { 250, 500, 750, 1000 })
        {
            session.AddFrame(WithHeader(header, offset, body));
        }

        var expected = Page.CropRows(300 - header.Height, 700);
        var image = session.ComposeBetween(new CaptureMarks(300, 1000)).Image;
        Assert.True(image.ContentEquals(expected), TestImages.Describe(image, expected));
    }

    [Fact]
    public void ComposeBetween_WorksSideways()
    {
        var wide = Page.Transpose();
        var session = new StitchSession(wide.Crop(new PixelRect(0, 0, FrameLength, wide.Height)), StitchAxis.Horizontal);
        foreach (int offset in new[] { 300, 600, 900 })
        {
            session.AddFrame(wide.Crop(new PixelRect(offset, 0, FrameLength, wide.Height)));
        }

        var image = session.ComposeBetween(new CaptureMarks(300, 1100)).Image;
        Assert.True(image.ContentEquals(wide.Crop(new PixelRect(300, 0, 800, wide.Height))));
    }

    [Fact]
    public void Compose_KeepsStickyHeaderOnce()
    {
        var header = TestImages.Bar(700, 48);
        int body = FrameLength - header.Height;
        var session = new StitchSession(WithHeader(header, 0, body), StitchAxis.Vertical);

        foreach (int offset in Steps(250, Page.Height - body, 250))
        {
            Assert.Equal(StitchUpdateKind.Appended, session.AddFrame(WithHeader(header, offset, body)).Kind);
        }

        var expected = PixelBuffer.StackVertically([header, Page]);
        var result = session.Compose();
        Assert.True(result.ContentEquals(expected), TestImages.Describe(result, expected));
    }

    [Fact]
    public void Compose_ReproducesWideContent_WhenScrollingRight()
    {
        var wide = Page.Transpose();
        var session = new StitchSession(wide.Crop(new PixelRect(0, 0, FrameLength, wide.Height)), StitchAxis.Horizontal);

        foreach (int offset in Steps(300, wide.Width - FrameLength, 300))
        {
            var update = session.AddFrame(wide.Crop(new PixelRect(offset, 0, FrameLength, wide.Height)));
            Assert.Equal(StitchUpdateKind.Appended, update.Kind);
        }

        var result = session.Compose();
        Assert.Equal(wide.Width, session.OutputWidth);
        Assert.True(result.ContentEquals(wide), TestImages.Describe(result, wide));
    }

    [Fact]
    public void Compose_TrimsTheScrollbar()
    {
        var session = new StitchSession(TestImages.WithScrollbar(Page.CropRows(0, FrameLength), 0, Page.Height), StitchAxis.Vertical);

        foreach (int offset in Steps(280, Page.Height - FrameLength, 280))
        {
            session.AddFrame(TestImages.WithScrollbar(Page.CropRows(offset, FrameLength), offset, Page.Height));
        }

        var expected = Page.Crop(new PixelRect(0, 0, Page.Width - 12, Page.Height));
        var result = session.Compose();
        Assert.True(result.ContentEquals(expected), TestImages.Describe(result, expected));
    }

    [Fact]
    public void Compose_HandlesBackAndForthScrolling()
    {
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical);
        int[] offsets = [300, 150, 600, 450, 900, 1200, 1050, 1500, Page.Height - FrameLength];

        foreach (int offset in offsets)
        {
            Assert.True(session.AddFrame(Page.CropRows(offset, FrameLength)).Aligned);
        }

        var result = session.Compose();
        Assert.True(result.ContentEquals(Page), TestImages.Describe(result, Page));
    }

    [Fact]
    public void Compose_CapturesBothWays_WhenJumpingBackDownPastTheStart()
    {
        // Start mid-page, go up two steps, then a fast scroll down lands where the last frame no longer overlaps.
        var session = new StitchSession(Page.CropRows(1000, FrameLength), StitchAxis.Vertical);
        Assert.Equal(StitchUpdateKind.Prepended, session.AddFrame(Page.CropRows(800, FrameLength)).Kind);
        Assert.Equal(StitchUpdateKind.Prepended, session.AddFrame(Page.CropRows(600, FrameLength)).Kind);

        var jump = session.AddFrame(Page.CropRows(1300, FrameLength)); // 700 px from the last frame: no overlap
        Assert.Equal(StitchUpdateKind.Appended, jump.Kind);
        Assert.Equal(StitchUpdateKind.Appended, session.AddFrame(Page.CropRows(1600, FrameLength)).Kind);
        Assert.Equal(StitchUpdateKind.Appended, session.AddFrame(Page.CropRows(Page.Height - FrameLength, FrameLength)).Kind);

        var expected = Page.CropRows(600, Page.Height - 600);
        var result = session.Compose();
        Assert.True(result.ContentEquals(expected), TestImages.Describe(result, expected));
    }

    [Fact]
    public void Compose_CapturesBothWays_WhenJumpingBackUpPastTheStart()
    {
        var session = new StitchSession(Page.CropRows(1000, FrameLength), StitchAxis.Vertical);
        Assert.Equal(StitchUpdateKind.Appended, session.AddFrame(Page.CropRows(1200, FrameLength)).Kind);
        Assert.Equal(StitchUpdateKind.Appended, session.AddFrame(Page.CropRows(1400, FrameLength)).Kind);

        Assert.Equal(StitchUpdateKind.Prepended, session.AddFrame(Page.CropRows(700, FrameLength)).Kind);
        Assert.Equal(StitchUpdateKind.Prepended, session.AddFrame(Page.CropRows(400, FrameLength)).Kind);

        var expected = Page.CropRows(400, 1500);
        var result = session.Compose();
        Assert.True(result.ContentEquals(expected), TestImages.Describe(result, expected));
    }

    [Fact]
    public void AddFrame_ReportsNoMovement_ForAnIdenticalFrame()
    {
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical);

        var update = session.AddFrame(Page.CropRows(0, FrameLength));

        Assert.Equal(StitchUpdateKind.NoMovement, update.Kind);
        Assert.Equal(FrameLength, session.OutputLength);
    }

    [Fact]
    public void AddFrame_FailureDoesNotCorruptTheSession()
    {
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical);

        var failed = session.AddFrame(TestImages.Document(700, FrameLength, seed: 77));
        Assert.Equal(StitchUpdateKind.Failed, failed.Kind);

        foreach (int offset in Steps(280, Page.Height - FrameLength, 280))
        {
            session.AddFrame(Page.CropRows(offset, FrameLength));
        }

        var result = session.Compose();
        Assert.True(result.ContentEquals(Page), TestImages.Describe(result, Page));
    }

    [Fact]
    public void AddFrame_Fails_WhenFrameSizeChanges()
    {
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical);

        Assert.Equal(StitchUpdateKind.Failed, session.AddFrame(Page.CropRows(100, FrameLength - 1)).Kind);
    }

    [Fact]
    public void AddFrame_StopsAtTheMaximumLength()
    {
        var options = new StitchSessionOptions { MaxOutputLines = 800 };
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical, options);

        Assert.Equal(StitchUpdateKind.Appended, session.AddFrame(Page.CropRows(280, FrameLength)).Kind);
        Assert.Equal(StitchUpdateKind.LimitReached, session.AddFrame(Page.CropRows(560, FrameLength)).Kind);
        Assert.True(session.OutputLength <= 800);
    }

    [Fact]
    public void ComposeTail_ReturnsTheGrowingEdge()
    {
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical);
        session.AddFrame(Page.CropRows(280, FrameLength));
        session.AddFrame(Page.CropRows(560, FrameLength));

        var tail = session.ComposeTail(100);
        var full = session.Compose();

        Assert.True(tail.ContentEquals(full.CropRows(full.Height - 100, 100)));
    }

    [Fact]
    public void Compose_ReturnsTheFirstFrame_WhenNothingScrolled()
    {
        var first = Page.CropRows(0, FrameLength);
        var session = new StitchSession(first, StitchAxis.Vertical);

        Assert.False(session.HasScrolled);
        Assert.True(session.Compose().ContentEquals(first));
    }

    private static PixelBuffer WithHeader(PixelBuffer header, int offset, int body) =>
        PixelBuffer.StackVertically([header, Page.CropRows(offset, body)]);

    private static IEnumerable<int> Steps(int first, int last, int step)
    {
        for (int offset = first; offset < last; offset += step)
        {
            yield return offset;
        }

        yield return last;
    }
}
