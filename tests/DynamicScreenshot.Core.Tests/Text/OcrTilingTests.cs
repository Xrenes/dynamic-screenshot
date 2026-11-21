using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Text;

namespace DynamicScreenshot.Core.Tests.Text;

public sealed class OcrTilingTests
{
    [Fact]
    public void Plan_UsesOneTile_WhenTheImageFits()
    {
        var tiles = OcrTiling.Plan(800, 600, 2000, 2000, 160);

        var tile = Assert.Single(tiles);
        Assert.Equal(tile.Area, tile.Owned);
        Assert.Equal(800, tile.Area.Width);
        Assert.Equal(600, tile.Area.Height);
    }

    [Theory]
    [InlineData(2100)]
    [InlineData(3841)]
    [InlineData(7256)]
    [InlineData(50_000)]
    public void Plan_CoversEveryRowOnce_WithinTheSizeLimit_AndKeepsTheOverlap(int height)
    {
        const int Max = 2000, Overlap = 160;

        var tiles = OcrTiling.Plan(744, height, 2500, Max, Overlap);

        Assert.All(tiles, tile => Assert.InRange(tile.Area.Height, 1, Max));
        Assert.Equal(0, tiles[0].Area.Y);
        Assert.Equal(height, tiles[^1].Area.Bottom);
        for (int i = 1; i < tiles.Count; i++)
        {
            Assert.True(tiles[i - 1].Area.Bottom - tiles[i].Area.Y >= Overlap, $"tiles {i - 1} and {i} overlap by less than {Overlap} rows");
            Assert.Equal(tiles[i - 1].Owned.Bottom, tiles[i].Owned.Y);
        }

        Assert.Equal(0, tiles[0].Owned.Y);
        Assert.Equal(height, tiles[^1].Owned.Bottom);
        Assert.All(tiles, tile => Assert.True(tile.Area.Y <= tile.Owned.Y && tile.Owned.Bottom <= tile.Area.Bottom));
        Assert.Equal((int)Math.Ceiling((height - Overlap) / (double)(Max - Overlap)), tiles.Count);
    }

    [Fact]
    public void Plan_SplitsBothWays_ForHugeImages_AndOwnsEachPointOnce()
    {
        var tiles = OcrTiling.Plan(23_000, 4500, 10_000, 2000, 160);

        Assert.Equal(3 * 3, tiles.Count);
        foreach (var point in new[] { new PointD(0, 0), new PointD(9_999.5, 1999.5), new PointD(15_000, 3000), new PointD(22_999, 4499) })
        {
            Assert.Equal(1, tiles.Count(tile => tile.Owns(point)));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(120)]
    [InlineData(320)]
    [InlineData(400)]
    public void Plan_HandlesNarrowImages_WhoseWidthIsTheTileWidth(int width)
    {
        var tiles = OcrTiling.Plan(width, 5000, width, 2000, 160);

        Assert.All(tiles, tile => Assert.Equal(width, tile.Area.Width));
        Assert.Equal(5000, tiles[^1].Area.Bottom);
    }

    [Fact]
    public void Plan_RejectsAnOverlapThatLeavesNoRoom()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OcrTiling.Plan(1000, 1000, 300, 300, 150));
    }
}
