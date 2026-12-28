using DynamicScreenshot.Core.Capture;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.Core.Tests.Capture;

/// <summary>
/// The Lightshot arrangement: the tool bar stands beside the area's right edge, the action bar lies under it,
/// both meeting at the bottom-right corner, and both move out of the way of the screen edges.
/// </summary>
public sealed class OverlayToolbarLayoutTests
{
    private const double Gap = 8;
    private const double Margin = 6;
    private static readonly RectD Screen = new(0, 0, 1920, 1080);
    private static readonly BarSize Tools = new(44, 400);
    private static readonly BarSize Actions = new(260, 44);

    [Fact]
    public void WithRoomAround_ToolsStandRightOfTheArea_AndActionsLieBelowIt()
    {
        var area = new RectD(400, 200, 600, 500);

        var placement = Place(area);

        Assert.Equal(area.Right + Gap, placement.Tools.X);
        Assert.Equal(area.Bottom, placement.Tools.Bottom);
        Assert.Equal(area.Bottom + Gap, placement.Actions.Y);
        Assert.Equal(area.Right, placement.Actions.Right);
    }

    [Fact]
    public void AtTheRightScreenEdge_ToolsStayRight_InsideTheArea()
    {
        var area = new RectD(1300, 200, 610, 500);

        var placement = Place(area);

        Assert.Equal(area.Right - Gap, placement.Tools.Right); // never to the left: that side is the preview's
    }

    [Fact]
    public void AtTheBottomScreenEdge_ActionsStayAtTheBottom_InsideTheArea()
    {
        var area = new RectD(400, 500, 600, 575);

        var placement = Place(area);

        Assert.Equal(area.Bottom - Gap, placement.Actions.Bottom);
    }

    [Fact]
    public void ForTheWholeScreen_BothBarsGoInside_ToolsAboveActions()
    {
        var placement = Place(Screen);

        Assert.Equal(Screen.Right - Gap, placement.Tools.Right);
        Assert.Equal(Screen.Bottom - Gap, placement.Actions.Bottom);
        Assert.Equal(placement.Actions.Y - Gap, placement.Tools.Bottom);
    }

    [Fact]
    public void NearTheLeftScreenEdge_TheActionsStayOnScreen()
    {
        var area = new RectD(2, 300, 80, 200);

        var placement = Place(area);

        Assert.Equal(Screen.X + Margin, placement.Actions.X);
    }

    [Theory]
    [InlineData(0, 0, 1920, 1080)]
    [InlineData(1800, 1000, 120, 80)]
    [InlineData(1800, 2, 100, 60)]
    [InlineData(0, 1000, 150, 80)]
    [InlineData(2, 2, 60, 40)]
    [InlineData(955, 535, 10, 10)]
    [InlineData(300, 100, 1300, 900)]
    [InlineData(1500, 300, 420, 300)]
    [InlineData(0, 0, 1920, 120)]
    [InlineData(1870, 0, 50, 1080)]
    [InlineData(50, 50, 200, 150)] // the action bar reaches past the area's right edge, and there's no room above it
    public void BarsStayOnScreen_AndNeverCoverEachOther(double x, double y, double width, double height)
    {
        var placement = Place(new RectD(x, y, width, height));

        AssertOnScreen(placement.Tools);
        AssertOnScreen(placement.Actions);
        Assert.False(placement.Tools.IntersectsWith(placement.Actions), $"{placement.Tools} overlaps {placement.Actions}");
    }

    private static ToolbarPlacement Place(RectD area) => OverlayToolbarLayout.Place(area, Tools, Actions, Screen, Gap, Margin);

    private static void AssertOnScreen(RectD bar)
    {
        Assert.True(bar.X >= Screen.X + Margin - 0.001 && bar.Right <= Screen.Right - Margin + 0.001, $"{bar} is off screen horizontally");
        Assert.True(bar.Y >= Screen.Y + Margin - 0.001 && bar.Bottom <= Screen.Bottom - Margin + 0.001, $"{bar} is off screen vertically");
    }
}
