using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Tests.Imaging;

public sealed class PixelBufferTests
{
    [Fact]
    public void Wrap_Throws_WhenPixelCountDoesNotMatchSize()
    {
        Assert.Throws<ArgumentException>(() => PixelBuffer.Wrap(3, 3, new int[8]));
        Assert.Throws<ArgumentOutOfRangeException>(() => PixelBuffer.Wrap(0, 3, []));
    }

    [Fact]
    public void Crop_ReturnsTheRequestedArea()
    {
        var image = PixelBuffer.Wrap(3, 3, [1, 2, 3, 4, 5, 6, 7, 8, 9]);

        var cropped = image.Crop(new PixelRect(1, 1, 2, 2));

        Assert.Equal([5, 6, 8, 9], cropped.Pixels.ToArray());
    }

    [Fact]
    public void Crop_Throws_WhenAreaLeavesTheImage()
    {
        var image = PixelBuffer.Solid(4, 4, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => image.Crop(new PixelRect(2, 2, 3, 1)));
    }

    [Fact]
    public void Transpose_TwiceReturnsTheOriginal()
    {
        var image = TestImages.Document(37, 23);

        var transposed = image.Transpose();

        Assert.Equal(23, transposed.Width);
        Assert.Equal(37, transposed.Height);
        Assert.Equal(image.GetPixel(5, 7), transposed.GetPixel(7, 5));
        Assert.True(transposed.Transpose().ContentEquals(image));
    }

    [Fact]
    public void StackVertically_ConcatenatesRows()
    {
        var top = PixelBuffer.Wrap(2, 1, [1, 2]);
        var bottom = PixelBuffer.Wrap(2, 2, [3, 4, 5, 6]);

        var stacked = PixelBuffer.StackVertically([top, bottom]);

        Assert.Equal(3, stacked.Height);
        Assert.Equal([1, 2, 3, 4, 5, 6], stacked.Pixels.ToArray());
    }

    [Fact]
    public void StackVertically_Throws_ForDifferentWidths()
    {
        Assert.Throws<ArgumentException>(() => PixelBuffer.StackVertically([PixelBuffer.Solid(2, 1, 0), PixelBuffer.Solid(3, 1, 0)]));
    }

    [Fact]
    public void WithPatch_ClipsAndLeavesTheOriginalUntouched()
    {
        var image = PixelBuffer.Solid(3, 3, 0);
        var patch = PixelBuffer.Solid(2, 2, 7);

        var patched = image.WithPatch(patch, 2, 2);

        Assert.Equal(7, patched.GetPixel(2, 2));
        Assert.Equal(0, patched.GetPixel(1, 1));
        Assert.All(image.Pixels.ToArray(), p => Assert.Equal(0, p));
    }
}

public sealed class ImageEffectsTests
{
    [Fact]
    public void Blur_KeepsUniformAreasUniform()
    {
        var image = PixelBuffer.Solid(40, 30, TestImages.Opaque | 0x336699);

        var blurred = ImageEffects.Blur(image, image.Bounds, 6);

        Assert.All(blurred.Pixels.ToArray(), p => Assert.Equal(TestImages.Opaque | 0x336699, p));
    }

    [Fact]
    public void Blur_SoftensEdges()
    {
        var left = PixelBuffer.Solid(20, 20, TestImages.Opaque);
        var right = PixelBuffer.Solid(20, 20, TestImages.White);
        var image = TestImages.SideBySide(left, right);

        var blurred = ImageEffects.Blur(image, image.Bounds, 4);

        int nearEdge = blurred.GetPixel(19, 10) & 0xFF;
        Assert.InRange(nearEdge, 40, 215);
        Assert.True((blurred.GetPixel(0, 10) & 0xFF) < 20);
    }

    [Fact]
    public void Pixelate_MakesEachBlockOneColor()
    {
        var image = TestImages.Document(64, 64);

        var pixelated = ImageEffects.Pixelate(image, image.Bounds, 8);

        for (int by = 0; by < 64; by += 8)
        {
            for (int bx = 0; bx < 64; bx += 8)
            {
                int expected = pixelated.GetPixel(bx, by);
                for (int y = by; y < by + 8; y++)
                {
                    for (int x = bx; x < bx + 8; x++)
                    {
                        Assert.Equal(expected, pixelated.GetPixel(x, y));
                    }
                }
            }
        }
    }

    [Fact]
    public void Effects_Throw_WhenAreaIsOutsideTheImage()
    {
        var image = PixelBuffer.Solid(10, 10, 0);

        Assert.Throws<ArgumentException>(() => ImageEffects.Blur(image, new PixelRect(20, 20, 5, 5), 3));
        Assert.Throws<ArgumentException>(() => ImageEffects.Pixelate(image, new PixelRect(-9, 0, 5, 5), 3));
    }
}

public sealed class PixelScalerTests
{
    [Fact]
    public void Downscale_AveragesExactBlocks()
    {
        int a = TestImages.Opaque | 0x102030;
        int b = TestImages.Opaque | 0x405060;
        var image = PixelBuffer.Wrap(4, 2, [a, a, b, b, a, a, b, b]);

        var half = PixelScaler.Downscale(image, 0.5);

        Assert.Equal([a, b], half.Pixels.ToArray());
    }

    [Fact]
    public void Resize_BlendsPartialCoverage()
    {
        var image = PixelBuffer.Wrap(2, 1, [TestImages.Opaque, TestImages.Opaque | 0x0000FE]);

        var single = PixelScaler.Resize(image, 1, 1);

        Assert.Equal(127, single.GetPixel(0, 0) & 0xFF);
    }

    [Fact]
    public void Downscale_ReturnsSameInstance_ForFactorOfOneOrMore()
    {
        var image = PixelBuffer.Solid(5, 5, 0);

        Assert.Same(image, PixelScaler.Downscale(image, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PixelScaler.Downscale(image, 0));
    }
}
