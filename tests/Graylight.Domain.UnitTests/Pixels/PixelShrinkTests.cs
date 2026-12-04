using Graylight.Domain.Pixels;
using Xunit;

namespace Graylight.Domain.UnitTests.Pixels;

public sealed class PixelShrinkTests
{
    static byte[] Plain(int width, int height, byte value)
    {
        byte[] pixels = new byte[width * height * 4];
        Array.Fill(pixels, value);
        return pixels;
    }

    [Fact]
    public void APictureThatFitsAlready_IsLeftAsItIs()
    {
        byte[] pixels = [1, 2, 3, 4, 5, 6, 7, 8];

        byte[] fitted = PixelShrink.ToFit(pixels, 2, 1, 10, 10, out int width, out int height);

        Assert.Equal((2, 1), (width, height));
        Assert.Equal(pixels, fitted);
    }

    // Four by two into a box of two by one: each pixel of the result stands for four. An average that falls between
    // two values goes to the nearer one, and half way goes up.
    [Fact]
    public void APictureHalved_HasInEveryPixelTheAverageOfTheFourItStandsFor()
    {
        byte[] pixels =
        [
            0, 0, 0, 0,   40, 40, 40, 41,   100, 0, 0, 255,   100, 0, 0, 255,
            0, 0, 0, 0,   40, 40, 43, 41,   200, 8, 0, 255,   200, 0, 4, 255,
        ];

        byte[] fitted = PixelShrink.ToFit(pixels, 4, 2, 2, 1, out int width, out int height);

        Assert.Equal((2, 1), (width, height));
        Assert.Equal([20, 20, 21, 21, 150, 2, 1, 255], fitted);
    }

    [Theory]
    [InlineData(400, 200, 100, 100, 100, 50)]   // too wide
    [InlineData(200, 400, 100, 100, 50, 100)]   // too tall
    [InlineData(1920, 1080, 200, 120, 200, 112)] // a window over a monitor, in the box the taskbar gives
    [InlineData(3000, 2, 100, 100, 100, 1)]      // never less than one pixel
    public void APictureTooLarge_IsMadeToFitTheBox_AndKeepsItsShape(
        int width, int height, int maxWidth, int maxHeight, int fittedWidth, int fittedHeight)
    {
        byte[] fitted = PixelShrink.ToFit(Plain(width, height, 77), width, height, maxWidth, maxHeight,
                                          out int resultWidth, out int resultHeight);

        Assert.Equal((fittedWidth, fittedHeight), (resultWidth, resultHeight));
        Assert.Equal(fittedWidth * fittedHeight * 4, fitted.Length);
        Assert.All(fitted, value => Assert.Equal(77, value));
    }

    // Three columns into two: no column of the picture is left out of the result, and none is counted twice.
    [Fact]
    public void APictureShrunkByLessThanHalf_StillHasEveryPixelInItOnce()
    {
        byte[] pixels = [30, 30, 30, 30, 60, 60, 60, 60, 90, 90, 90, 90];

        byte[] fitted = PixelShrink.ToFit(pixels, 3, 1, 2, 1, out int width, out _);

        Assert.Equal(2, width);
        Assert.Equal([30, 30, 30, 30, 75, 75, 75, 75], fitted);
    }
}
