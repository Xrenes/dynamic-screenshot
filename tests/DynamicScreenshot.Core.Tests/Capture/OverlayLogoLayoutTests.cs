using DynamicScreenshot.Core.Capture;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.Core.Tests.Capture;

/// <summary>
/// The makers' logos sit in the corner the overlay's bars leave empty (centred under the tool bar, level with the
/// action bar), and wherever the area is, they find a spot next to the bars that covers nothing and stays on screen.
/// The sizes are the overlay's own, in device-independent units on a 1920 × 1080 display at 125 %.
/// </summary>
public sealed class OverlayLogoLayoutTests
{
    private const double Gap = 8;
    private const double Margin = 8;
    private const double DirectionGap = 6;
    private const double HudGap = 12;
    private const double PreviewGap = 16;
    private static readonly RectD Screen = new(0, 0, 1536, 864);
    private static readonly BarSize Logos = new(86, 40);
    private static readonly BarSize ToolSize = new(83, 290);
    private static readonly BarSize DirectionSize = new(80, 45);
    private static readonly BarSize ActionSize = new(290, 42);
    private static readonly BarSize HudSize = new(300, 44);

    [Fact]
    public void InTheMiddle_TheLogosSitInTheCorner_CentredUnderTheTools_LevelWithTheActions()
    {
        var area = new RectD(439, 225, 532, 255); // the area in the reported screenshot

        var (logos, bars) = Selected(area);

        AssertCentredUnder(logos, bars.Tools);
        AssertLevelWith(logos, bars.Actions);
        Assert.True(logos.X > bars.Actions.Right, $"{logos} should start after the action bar {bars.Actions}");
        Assert.True(logos.Y > bars.Tools.Bottom, $"{logos} should sit under the tool bar {bars.Tools}");
    }

    [Fact]
    public void ForATinyArea_TheLogosStillSitInTheCorner()
    {
        var (logos, bars) = Selected(new RectD(700, 400, 10, 10));

        AssertCentredUnder(logos, bars.Tools);
        AssertLevelWith(logos, bars.Actions);
    }

    [Fact]
    public void WhenTheToolBarReachesBelowTheActions_TheLogosSitUnderTheToolBar()
    {
        var (logos, bars) = Selected(new RectD(400, 10, 600, 100)); // a short area at the top: the tools hang lower

        AssertCentredUnder(logos, bars.Tools);
        Assert.Equal(bars.Tools.Bottom + Gap, logos.Y, 0.5);
    }

    [Fact]
    public void NearTheLeftScreenEdge_TheLogosSitAfterTheActionBar_LevelWithIt()
    {
        var (logos, bars) = Selected(new RectD(2, 300, 80, 200)); // the action bar reaches past the area here

        Assert.Equal(bars.Actions.Right + Gap, logos.X, 0.5);
        AssertLevelWith(logos, bars.Actions);
    }

    [Fact]
    public void AtTheRightScreenEdge_TheLogosSitBeforeTheActionBar_UnderTheArea()
    {
        var area = new RectD(1100, 200, 428, 400); // the tools go inside the area

        var (logos, bars) = Selected(area);

        Assert.Equal(bars.Actions.X - Gap, logos.Right, 0.5);
        AssertLevelWith(logos, bars.Actions);
        Assert.False(logos.IntersectsWith(area));
    }

    [Fact]
    public void AtTheBottomScreenEdge_TheLogosStandBesideTheToolBarsFoot()
    {
        var area = new RectD(400, 500, 600, 356); // the actions go inside the area

        var (logos, bars) = Selected(area);

        Assert.Equal(bars.Tools.Right + Gap, logos.X, 0.5);
        Assert.Equal(bars.Tools.Bottom, logos.Bottom, 0.5);
        Assert.False(logos.IntersectsWith(area));
    }

    [Fact]
    public void InTheBottomRightCorner_TheLogosGoInside_BeforeTheActionBar()
    {
        var area = new RectD(900, 400, 628, 456); // both bars go inside the area, stacked

        var (logos, bars) = Selected(area);

        Assert.Equal(bars.Actions.X - Gap, logos.Right, 0.5);
        AssertLevelWith(logos, bars.Actions);
    }

    [Fact]
    public void ForTheWholeScreen_TheLogosGoInside_BeforeTheActionBar()
    {
        var (logos, bars) = Selected(Screen);

        Assert.Equal(bars.Actions.X - Gap, logos.Right, 0.5);
        AssertLevelWith(logos, bars.Actions);
    }

    [Fact]
    public void WhileScrolling_TheLogosSitUnderTheDirectionKeys_WhereTheToolBarWas()
    {
        var area = new RectD(439, 225, 532, 255);

        var (logos, live) = Scrolling(area);

        AssertCentredUnder(logos, live.Directions);
        Assert.Equal(live.Directions.Bottom + Gap, logos.Y, 0.5);
        Assert.False(logos.IntersectsWith(area));
    }

    [Fact]
    public void WhileScrollingAtTheRightScreenEdge_TheLogosStandBesideTheCaptureBar()
    {
        var area = new RectD(1000, 200, 528, 500); // the direction keys are inside the area; the capture bar is above it

        var (logos, live) = Scrolling(area);

        Assert.Equal(live.Hud.Right + Gap, logos.X, 0.5);
        Assert.Equal(live.Hud.Center.Y, logos.Center.Y, 0.5);
        Assert.False(logos.IntersectsWith(area));
    }

    [Fact]
    public void WhileScrollingTheWholeScreen_TheLogosGoInside_UnderTheDirectionKeys()
    {
        var (logos, live) = Scrolling(Screen);

        AssertUnder(logos, live.Directions); // the keys stand against the screen edge: the logos move in a little
        Assert.Equal(live.Directions.Bottom + Gap, logos.Y, 0.5);
        Assert.Equal(Screen.Right - Margin, logos.Right, 0.5);
    }

    [Fact]
    public void WithoutBars_ThereAreNoLogos()
    {
        var request = new LogoPlacementRequest(new RectD(400, 200, 600, 500), Logos, Screen, Tools: null, Actions: null, Directions: null);

        Assert.Null(OverlayLogoLayout.Place(request, Gap, Margin));
    }

    [Theory]
    [InlineData(0, 0, 1536, 864)]
    [InlineData(1440, 800, 96, 64)]
    [InlineData(1440, 2, 80, 48)]
    [InlineData(0, 800, 120, 64)]
    [InlineData(2, 2, 48, 32)]
    [InlineData(764, 428, 8, 8)]
    [InlineData(240, 80, 1040, 720)]
    [InlineData(1200, 240, 336, 240)]
    [InlineData(0, 0, 1536, 96)]
    [InlineData(1496, 0, 40, 864)]
    [InlineData(0, 0, 40, 864)]
    [InlineData(0, 768, 1536, 96)]
    [InlineData(300, 300, 900, 520)]
    [InlineData(20, 200, 400, 300)]
    public void Everywhere_TheLogosShow_OnScreen_CoveringNoBar(double x, double y, double width, double height)
    {
        var area = new RectD(x, y, width, height);

        var (selected, bars) = Selected(area);
        var (scrolling, live) = Scrolling(area);
        var preview = Preview(area, bars.Tools, bars.Directions);
        var (paused, _) = Selected(area, preview); // drawing in the middle of a capture: the preview stays

        AssertOnScreen(selected);
        AssertClear(selected, bars.Tools, bars.Actions, bars.Directions);
        AssertOnScreen(paused);
        AssertClear(paused, bars.Tools, bars.Actions, bars.Directions, preview);
        AssertOnScreen(scrolling);
        AssertClear(scrolling, live.Directions, live.Hud, live.Preview);
    }

    [Theory]
    [InlineData(200, 120, 400, 300)]
    [InlineData(600, 300, 300, 200)]
    [InlineData(100, 400, 900, 300)]
    [InlineData(50, 50, 200, 150)]
    public void WithRoomAroundTheArea_TheLogosNeverCoverIt(double x, double y, double width, double height)
    {
        var area = new RectD(x, y, width, height);

        var (selected, _) = Selected(area);
        var (scrolling, _) = Scrolling(area);

        Assert.False(selected.IntersectsWith(area), $"{selected} covers the area {area}");
        Assert.False(scrolling.IntersectsWith(area), $"{scrolling} covers the area {area} while scrolling");
    }

    private static (RectD Logos, (RectD Tools, RectD Actions, RectD Directions) Bars) Selected(RectD area, RectD? preview = null)
    {
        var bars = Bars(area);
        var request = new LogoPlacementRequest(area, Logos, Screen, bars.Tools, bars.Actions, bars.Directions, Preview: preview);
        var logos = OverlayLogoLayout.Place(request, Gap, Margin);
        Assert.True(logos.HasValue, $"no spot for the logos around {area}");
        return (logos.Value, bars);
    }

    private static (RectD Logos, (RectD Directions, RectD Hud, RectD Preview) Live) Scrolling(RectD area)
    {
        // While scrolling, only the direction keys are left of the bars; the capture bar and the live preview show.
        var bars = Bars(area);
        var hud = Hud(area);
        var preview = Preview(area, bars.Tools, bars.Directions);
        var request = new LogoPlacementRequest(area, Logos, Screen, Tools: null, Actions: null, bars.Directions, hud, preview);
        var logos = OverlayLogoLayout.Place(request, Gap, Margin);
        Assert.True(logos.HasValue, $"no spot for the logos around {area} while scrolling");
        return (logos.Value, (bars.Directions, hud, preview));
    }

    /// <summary>The bars as the overlay places them: the direction keys over the tool bar, as one column.</summary>
    private static (RectD Tools, RectD Actions, RectD Directions) Bars(RectD area)
    {
        var column = new BarSize(Math.Max(ToolSize.Width, DirectionSize.Width), DirectionSize.Height + DirectionGap + ToolSize.Height);
        var placement = OverlayToolbarLayout.Place(area, column, ActionSize, Screen, Gap, Margin);
        var side = placement.Tools;
        var directions = new RectD(side.X + ((column.Width - DirectionSize.Width) / 2), side.Y, DirectionSize.Width, DirectionSize.Height);
        var tools = new RectD(side.X + ((column.Width - ToolSize.Width) / 2), side.Y + DirectionSize.Height + DirectionGap, ToolSize.Width, ToolSize.Height);
        return (tools, placement.Actions, directions);
    }

    /// <summary>The capture bar as the overlay places it: above the area, or inside along its top edge.</summary>
    private static RectD Hud(RectD area)
    {
        double x = Math.Clamp(area.X + (area.Width / 2) - (HudSize.Width / 2), Margin, Screen.Width - HudSize.Width - Margin);
        double above = area.Y - HudGap - HudSize.Height;
        double y = above >= Margin ? above : Math.Max(Margin, area.Y + HudGap);
        return new RectD(x, y, HudSize.Width, HudSize.Height);
    }

    /// <summary>The live preview as the overlay places it: left of the area, else beyond the bars, else inside.</summary>
    private static RectD Preview(RectD area, RectD tools, RectD directions)
    {
        double height = Math.Min(Math.Max(area.Height, 240), Math.Min(560, Screen.Height - (2 * Margin)));
        double top = Math.Clamp(area.Y, Margin, Math.Max(Margin, Screen.Height - height - Margin));
        double leftRoom = area.X - PreviewGap - Margin;
        double rightStart = Math.Max(area.Right, Math.Max(directions.Right, tools.Right)) + PreviewGap;
        double rightRoom = Screen.Width - Margin - rightStart;
        if (leftRoom >= 130)
        {
            double width = Math.Min(220, leftRoom);
            return new RectD(area.X - PreviewGap - width, top, width, height);
        }

        if (rightRoom >= 130)
        {
            return new RectD(rightStart, top, Math.Min(220, rightRoom), height);
        }

        return new RectD(area.X + 12, area.Y + 12, Math.Min(170, Math.Max(80, area.Width * 0.3)), Math.Max(60, Math.Min(area.Height * 0.55, 380)));
    }

    private static void AssertCentredUnder(RectD logos, RectD bar) =>
        Assert.True(Math.Abs(logos.Center.X - bar.Center.X) <= 0.5, $"{logos} is not centred on {bar}");

    /// <summary>Under the bar: centred on it, or as near as the screen edge allows.</summary>
    private static void AssertUnder(RectD logos, RectD bar) =>
        Assert.True(Math.Abs(logos.Center.X - bar.Center.X) <= (Math.Abs(logos.Width - bar.Width) / 2) + 0.5, $"{logos} is not under {bar}");

    private static void AssertLevelWith(RectD logos, RectD bar) =>
        Assert.True(Math.Abs(logos.Center.Y - bar.Center.Y) <= 0.5, $"{logos} is not level with {bar}");

    private static void AssertOnScreen(RectD logos)
    {
        Assert.True(logos.X >= Screen.X + Margin && logos.Right <= Screen.Right - Margin, $"{logos} is off screen horizontally");
        Assert.True(logos.Y >= Screen.Y + Margin && logos.Bottom <= Screen.Bottom - Margin, $"{logos} is off screen vertically");
    }

    private static void AssertClear(RectD logos, params RectD[] others)
    {
        foreach (var other in others)
        {
            Assert.False(logos.IntersectsWith(other.Inflate(Gap / 2)), $"{logos} touches {other}");
        }
    }
}
