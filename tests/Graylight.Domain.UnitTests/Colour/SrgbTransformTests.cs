using Graylight.Domain.Colour;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Colour;

// The expected colours were worked out apart from the code, with plain arithmetic: the profile's curve, the matrix
// from its primaries to sRGB's, the sRGB curve back.
public sealed class SrgbTransformTests
{
    const uint Red = 0xFFFF0000, Green = 0xFF00FF00, Blue = 0xFF0000FF, White = 0xFFFFFFFF, Black = 0xFF000000;

    static readonly byte[] Swapped = IccBuilder.Profile(IccBuilder.RedAndGreenSwapped, IccBuilder.Gamma(2.2));
    static readonly byte[] AdobeRgb = IccBuilder.Profile(IccBuilder.AdobeRgb, IccBuilder.Gamma(2.2));

    static uint Rgb(int red, int green, int blue) => 0xFF000000 | (uint)red << 16 | (uint)green << 8 | (uint)blue;

    static uint[] Convert(byte[] profile, params uint[] pixels)
    {
        byte[] bgra = new byte[pixels.Length * 4];
        Buffer.BlockCopy(pixels, 0, bgra, 0, bgra.Length);
        byte[] converted = new byte[bgra.Length];

        SrgbTransform.From(profile)!.Convert(bgra, converted);

        uint[] result = new uint[pixels.Length];
        Buffer.BlockCopy(converted, 0, result, 0, converted.Length);
        return result;
    }

    static void AssertWithinOne(uint expected, uint actual)
    {
        for (int shift = 0; shift < 32; shift += 8)
            Assert.InRange((int)(actual >> shift & 255), (int)(expected >> shift & 255) - 1, (int)(expected >> shift & 255) + 1);
    }

    [Fact]
    public void From_ProfileWithoutPrimaries_IsNull()
    {
        Assert.Null(SrgbTransform.From(IccBuilder.WithoutTags()));
        Assert.Null(SrgbTransform.From([]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void From_ProfileWithACurveThatIsNotRead_IsNull(int primary)
    {
        byte[][] curves = [IccBuilder.Gamma(2.2), IccBuilder.Gamma(2.2), IccBuilder.Gamma(2.2)];
        curves[primary] = IccBuilder.Formula(1, 2.2, 1, 0);

        Assert.Null(SrgbTransform.From(IccBuilder.Profile(IccBuilder.AdobeRgb, curves)));
    }

    [Fact]
    public void Convert_ColourSpaceWithRedAndGreenSwapped_SwapsThemBack()
    {
        Assert.Equal([Green, Red, Blue, White, Black], Convert(Swapped, Red, Green, Blue, White, Black));
    }

    [Fact]
    public void Convert_KeepsEachPixelsAlpha()
    {
        Assert.Equal([0x8000FF00, 0x0000FF00, 0x01FFFFFF], Convert(Swapped, 0x80FF0000, 0x00FF0000, 0x01FFFFFF));
    }

    // Adobe RGB has a plain power of 2.2 where sRGB has its own curve, so even a grey moves a little.
    [Fact]
    public void Convert_AdobeRgb_GivesTheColoursTheArithmeticGives()
    {
        uint[] converted = Convert(AdobeRgb, Rgb(128, 128, 128), Rgb(200, 50, 50), Rgb(90, 120, 60), Rgb(220, 180, 140));

        Assert.Equal(Rgb(129, 129, 129), converted[0]);
        AssertWithinOne(Rgb(232, 46, 46), converted[1]);
        AssertWithinOne(Rgb(72, 121, 53), converted[2]);
        AssertWithinOne(Rgb(234, 182, 139), converted[3]);
    }

    // A picture can be Adobe RGB without carrying a profile; its colours must come out as through one.
    [Fact]
    public void AdobeRgb_ConvertsLikeAProfileOfAdobeRgb()
    {
        uint[] pixels = [Rgb(128, 128, 128), Rgb(200, 50, 50), Rgb(90, 120, 60), Rgb(41, 73, 38), Rgb(0, 255, 0), Black, White];
        byte[] bgra = new byte[pixels.Length * 4];
        Buffer.BlockCopy(pixels, 0, bgra, 0, bgra.Length);
        byte[] converted = new byte[bgra.Length];

        SrgbTransform.AdobeRgb.Convert(bgra, converted);

        uint[] result = new uint[pixels.Length];
        Buffer.BlockCopy(converted, 0, result, 0, converted.Length);
        uint[] throughProfile = Convert(AdobeRgb, pixels);
        for (int i = 0; i < pixels.Length; i++) AssertWithinOne(throughProfile[i], result[i]);
        Assert.Equal(Rgb(129, 129, 129), result[0]);
    }

    // A strongly saturated colour of Adobe RGB lies outside sRGB: the channel that would have to go below zero
    // stays at zero, and the others are what they would be anyway.
    [Fact]
    public void Convert_ColourOutsideSrgb_IsCutOffAtItsEdge()
    {
        uint[] converted = Convert(AdobeRgb, Rgb(41, 73, 38), Rgb(30, 60, 200), Rgb(0, 255, 0), Rgb(255, 0, 0));

        AssertWithinOne(Rgb(0, 71, 30), converted[0]);
        AssertWithinOne(Rgb(0, 57, 205), converted[1]);
        Assert.Equal(Rgb(0, 255, 0), converted[2]);
        Assert.Equal(Rgb(255, 0, 0), converted[3]);
    }

    // Linear light is where the two curves differ most: the darkest values spread far apart.
    [Fact]
    public void Convert_LinearLight_AppliesTheSrgbCurve()
    {
        byte[] linear = IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.Straight());

        Assert.Equal([Rgb(13, 22, 28), Rgb(56, 79, 96), Rgb(188, 137, 99), Rgb(255, 188, 0)],
                     Convert(linear, Rgb(1, 2, 3), Rgb(10, 20, 30), Rgb(128, 64, 32), Rgb(255, 128, 0)));
    }

    // Red is taken as linear light, green is squared, blue is sRGB already.
    [Fact]
    public void Convert_EachPrimaryIsReadThroughItsOwnCurve()
    {
        byte[] profile = IccBuilder.Profile(
            IccBuilder.Srgb, [IccBuilder.Straight(), IccBuilder.Gamma(2.0), IccBuilder.SrgbTable(1024)]);

        AssertWithinOne(Rgb(188, 206, 128), Convert(profile, Rgb(128, 200, 128))[0]);
    }

    // The pixels are written without a check at each one, so the room for them is checked once, up front.
    [Fact]
    public void Convert_DestinationTooSmallForThePixels_Throws()
    {
        byte[] bgra = new byte[8], tooSmall = new byte[4];

        Assert.ThrowsAny<ArgumentException>(() => SrgbTransform.From(Swapped)!.Convert(bgra, tooSmall));
    }

    [Fact]
    public void Convert_IntoTheMemoryThePixelsLieIn_Works()
    {
        byte[] bgra = [0, 0, 255, 255, 0, 255, 0, 128];

        SrgbTransform.From(Swapped)!.Convert(bgra, bgra);

        Assert.Equal([0, 255, 0, 255, 0, 0, 255, 128], bgra);
    }
}
