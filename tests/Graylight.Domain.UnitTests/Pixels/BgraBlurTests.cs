using Graylight.Domain.Pixels;
using Xunit;

namespace Graylight.Domain.UnitTests.Pixels;

public sealed class BgraBlurTests
{
    const int Size = 32;

    static byte[] Image(Func<int, int, byte> value)
    {
        byte[] pixels = new byte[Size * Size * 4];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                for (int channel = 0; channel < 4; channel++)
                    pixels[(y * Size + x) * 4 + channel] = value(x, y);
        return pixels;
    }

    static byte At(byte[] pixels, int x, int y, int channel = 0) => pixels[(y * Size + x) * 4 + channel];

    [Fact]
    public void Gaussian_EvenlyColouredImage_StaysAsItIsRightUpToItsEdges()
    {
        byte[] blurred = BgraBlur.Gaussian(Image((_, _) => 200), Size, Size, sigma: 3f);

        Assert.All(blurred, value => Assert.Equal(200, value));
    }

    [Fact]
    public void Gaussian_SinglePixel_SpreadsEvenlyAroundItself()
    {
        byte[] blurred = BgraBlur.Gaussian(Image((x, y) => x == 16 && y == 16 ? (byte)255 : (byte)0), Size, Size, sigma: 2f);

        Assert.InRange(At(blurred, 16, 16), 5, 20); // 255 / (2π · 2²) is about 10
        Assert.True(At(blurred, 16, 16) > At(blurred, 18, 16));
        Assert.True(At(blurred, 18, 16) > At(blurred, 21, 16));
        Assert.Equal(At(blurred, 18, 16), At(blurred, 14, 16));
        Assert.Equal(At(blurred, 18, 16), At(blurred, 16, 18));
        Assert.Equal(At(blurred, 18, 16), At(blurred, 16, 14));
    }

    [Fact]
    public void Gaussian_HardEdge_BecomesAGentleRamp()
    {
        byte[] blurred = BgraBlur.Gaussian(Image((x, _) => x < 16 ? (byte)0 : (byte)255), Size, Size, sigma: 3f);

        for (int x = 1; x < Size; x++)
        {
            int step = At(blurred, x, 10) - At(blurred, x - 1, 10);
            Assert.InRange(step, 0, 36); // never backwards, and nowhere near the 255 of the original edge
        }
        Assert.InRange(At(blurred, 3, 10), 0, 2);
        Assert.InRange(At(blurred, 28, 10), 253, 255);
    }

    [Fact]
    public void Gaussian_BlursEveryChannelAndLeavesTheSourceAlone()
    {
        byte[] source = Image((x, _) => x < 16 ? (byte)0 : (byte)255);
        byte[] copy = [.. source];

        byte[] blurred = BgraBlur.Gaussian(source, Size, Size, sigma: 3f);

        Assert.Equal(copy, source);
        for (int channel = 1; channel < 4; channel++)
            Assert.Equal(At(blurred, 15, 10), At(blurred, 15, 10, channel));
    }
}
