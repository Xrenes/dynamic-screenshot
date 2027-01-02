using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.Core.Tests.Stitching;

/// <summary>
/// Where the first frame (the area as it was when scrolling started) ends up in the stitched screenshot, so marks
/// drawn on it before scrolling can follow the content.
/// </summary>
public sealed class FramePlacementTests
{
    private const int FrameLength = 500;
    private static readonly PixelBuffer Page = TestImages.Document(700, 2400, seed: 23);

    [Fact]
    public void BeforeAnyScrolling_TheFirstFrameIsTheWholeScreenshot()
    {
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical);

        Assert.Equal((0, 0), session.FirstFramePlacement.OffsetAt(250));
    }

    [Fact]
    public void PointsBeyondTheFrame_AreContent_NotTheStickyStrips()
    {
        var placement = new FramePlacement(StitchAxis.Vertical, FrameLength, HeaderLines: 40, FooterLines: 30, BodyShift: 700, FooterShift: 2000, CrossShift: 0);

        Assert.Equal((0, 0), placement.OffsetAt(10));          // in the header
        Assert.Equal((0, 700), placement.OffsetAt(-300));      // scrolled out above: content further up the page
        Assert.Equal((0, 2000), placement.OffsetAt(490));      // in the footer
        Assert.Equal((0, 700), placement.OffsetAt(900));       // scrolled out below: content further down
    }

    [Fact]
    public void ScrollingDown_LeavesTheFirstFrameAtTheTop()
    {
        var session = new StitchSession(Page.CropRows(0, FrameLength), StitchAxis.Vertical);
        session.AddFrame(Page.CropRows(300, FrameLength));
        session.AddFrame(Page.CropRows(600, FrameLength));

        Assert.Equal((0, 0), session.FirstFramePlacement.OffsetAt(250));
    }

    [Fact]
    public void ScrollingUp_PushesTheFirstFrameDownByWhatWasAddedAbove()
    {
        const int Start = 900;
        var first = Page.CropRows(Start, FrameLength);
        var session = new StitchSession(first, StitchAxis.Vertical);
        session.AddFrame(Page.CropRows(Start - 300, FrameLength));
        session.AddFrame(Page.CropRows(Start - 600, FrameLength));

        var (dx, dy) = session.FirstFramePlacement.OffsetAt(250);
        var composed = session.Compose();

        Assert.Equal(0, dx);
        Assert.Equal(600, dy);
        Assert.True(composed.CropRows(250 + dy, 1).ContentEquals(first.CropRows(250, 1)), "the marked row moved with its content");
    }

    [Fact]
    public void StickyHeaderMarks_StayInTheHeader_WhileContentMarksFollowTheContent()
    {
        var header = TestImages.Bar(700, 48);
        int body = FrameLength - header.Height;
        const int Start = 900;
        var first = WithHeader(header, Start, body);
        var session = new StitchSession(first, StitchAxis.Vertical);
        session.AddFrame(WithHeader(header, Start - 250, body));
        session.AddFrame(WithHeader(header, Start - 500, body));
        var placement = session.FirstFramePlacement;
        var composed = session.Compose();

        Assert.Equal((0, 0), placement.OffsetAt(20)); // inside the header
        var (_, dy) = placement.OffsetAt(300);
        Assert.Equal(500, dy);
        Assert.True(composed.CropRows(300 + dy, 1).ContentEquals(first.CropRows(300, 1)), "the content row moved with its content");
    }

    [Fact]
    public void SidewaysCapture_ShiftsAlongX()
    {
        var wide = Page.Transpose();
        const int Start = 700;
        var first = wide.Crop(new PixelRect(Start, 0, FrameLength, wide.Height));
        var session = new StitchSession(first, StitchAxis.Horizontal);
        session.AddFrame(wide.Crop(new PixelRect(Start - 300, 0, FrameLength, wide.Height)));

        var (dx, dy) = session.FirstFramePlacement.OffsetAt(250);

        Assert.Equal(300, dx);
        Assert.Equal(0, dy);
    }

    [Fact]
    public void Identity_MovesNothing() =>
        Assert.Equal((0, 0), FramePlacement.Identity(StitchAxis.Vertical, FrameLength).OffsetAt(10));

    [Fact]
    public void ABoxAcrossTheFootersEdge_IsCutThere_SoEveryRowItCoveredStaysCovered()
    {
        var footer = TestImages.Bar(700, 30, color: 0x5F203A);
        int body = FrameLength - footer.Height;
        var first = WithFooter(0, body, footer);
        var session = new StitchSession(first, StitchAxis.Vertical);
        session.AddFrame(WithFooter(250, body, footer));
        session.AddFrame(WithFooter(500, body, footer));
        var placement = session.FirstFramePlacement;
        var composed = session.Compose();

        var pieces = placement.Split(400, 490); // the last rows of the content and the top of the footer

        Assert.Equal(2, pieces.Count);
        Assert.Equal(placement.FooterShift, pieces[^1].Dy);
        foreach (var piece in pieces)
        {
            int start = (int)piece.Start, rows = (int)(piece.End - piece.Start);
            Assert.True(composed.CropRows(start + piece.Dy, rows).ContentEquals(first.CropRows(start, rows)), $"rows {start} to {piece.End} went with their content");
        }
    }

    [Fact]
    public void ABoxOverHeaderContentAndFooter_BecomesThreePieces_EvenDrawnUpwards()
    {
        var placement = new FramePlacement(StitchAxis.Vertical, FrameLength, HeaderLines: 40, FooterLines: 30, BodyShift: 700, FooterShift: 2000, CrossShift: -12);

        Assert.Equal(
            [new PlacedSpan(10, 40, -12, 0), new PlacedSpan(40, 470, -12, 700), new PlacedSpan(470, 490, -12, 2000)],
            placement.Split(490, 10));
    }

    [Fact]
    public void PiecesThatMoveAlike_StayOnePiece()
    {
        // Scrolled down: the header and the content both stayed where they were, so nothing is cut at the header's edge.
        var placement = new FramePlacement(StitchAxis.Vertical, FrameLength, HeaderLines: 40, FooterLines: 0, BodyShift: 0, FooterShift: 0, CrossShift: 0);

        Assert.Equal([new PlacedSpan(10, 300, 0, 0)], placement.Split(10, 300));
    }

    private static PixelBuffer WithHeader(PixelBuffer header, int offset, int body) =>
        PixelBuffer.StackVertically([header, Page.CropRows(offset, body)]);

    private static PixelBuffer WithFooter(int offset, int body, PixelBuffer footer) =>
        PixelBuffer.StackVertically([Page.CropRows(offset, body), footer]);
}
