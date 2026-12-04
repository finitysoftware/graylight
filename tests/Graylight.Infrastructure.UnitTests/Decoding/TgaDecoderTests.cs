using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Decoding;

// TGA files built by hand and decoded by the viewer's own decoder; WIC has none for the format.
public sealed class TgaDecoderTests : IDisposable
{
    const uint Red = 0xFFFF0000, Green = 0xFF00FF00, Blue = 0xFF0000FF, White = 0xFFFFFFFF, HalfRed = 0x80FF0000;

    static readonly uint[] Four = [Red, Green, Blue, White]; // 2 × 2, all different, so a flip or mirror shows.

    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    string Tga(string name, byte[] file) => _images.WriteBytes(name, file);

    // Decodes into rows wider than the pixels, as the renderer provides them.
    static uint[] Decode(string path, out int width, out int height)
    {
        using var target = new PixelDestination(rowPadding: 8);
        ImageDecoder.DecodeToBgraDestination(path, target.Provide, out width, out height);

        uint[] pixels = new uint[width * height];
        Buffer.BlockCopy(target.Pixels(), 0, pixels, 0, pixels.Length * 4);
        return pixels;
    }

    static uint[] Decode(string path) => Decode(path, out _, out _);

    // A program that is still saving the file has it open for writing.
    [Fact]
    public void Decode_FileAnotherProgramHasOpenForWriting_IsReadAllTheSame()
    {
        string path = Tga("held.tga", TgaBuilder.Colour(2, 2, Four));
        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        Assert.Equal(Four, Decode(path));
    }

    [Theory]
    [InlineData("picture.tga", 16)]
    [InlineData("picture.tga", 24)]
    [InlineData("picture.tga", 32)]
    [InlineData("PICTURE.TGA", 24)]
    public void Decode_ColourPicture_ReturnsItsPixels(string name, int depth)
    {
        uint[] pixels = Decode(Tga(name, TgaBuilder.Colour(2, 2, Four, depth)), out int width, out int height);

        Assert.Equal((2, 2), (width, height));
        Assert.Equal(Four, pixels);
    }

    [Fact]
    public void Decode_FileThatBeginsWithItsTopRow_ComesOutUprightToo()
    {
        Assert.Equal(Four, Decode(Tga("topdown.tga", TgaBuilder.Colour(2, 2, Four, topDown: true))));
    }

    // In file order (bottom row first) this is green, blue and four reds: one raw packet of two pixels and one run
    // that crosses a row end.
    [Fact]
    public void Decode_PackedPicture_ReturnsItsPixels()
    {
        uint[] picture = [Red, Red, Red, Red, Green, Blue];

        Assert.Equal(picture, Decode(Tga("packed.tga", TgaBuilder.Colour(2, 3, picture, packed: true))));
        Assert.Equal(picture, Decode(Tga("packed32.tga", TgaBuilder.Colour(2, 3, picture, depth: 32, packed: true))));
    }

    [Fact]
    public void Decode_GrayPicture_ReturnsGreys()
    {
        Assert.Equal([0xFF000000, 0xFFC8C8C8, 0xFFFFFFFF, 0xFF010101],
                     Decode(Tga("gray.tga", TgaBuilder.Gray(2, 2, [0, 200, 255, 1]))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Decode_GrayPictureWithAlpha_ReturnsGreysOfThatOpacity(bool packed)
    {
        byte[] file = TgaBuilder.Gray(2, 2, [0, 200, 200, 200], alphas: [255, 128, 128, 0], packed: packed);

        Assert.Equal([0xFF000000, 0x80C8C8C8, 0x80C8C8C8, 0x00C8C8C8], Decode(Tga("grayalpha.tga", file)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Decode_MappedPicture_LooksItsPixelsUpInThePalette(bool packed)
    {
        byte[] file = TgaBuilder.Mapped(2, 2, [Red, Blue, Green], [0, 1, 2, 2], packed: packed);

        Assert.Equal([Red, Blue, Green, Green], Decode(Tga("mapped.tga", file)));
    }

    [Fact]
    public void Decode_FourBytePixels_AreTransparentOnlyWhenTheHeaderSaysTheyHaveAlpha()
    {
        uint[] picture = [HalfRed, Blue];

        Assert.Equal([HalfRed, Blue], Decode(Tga("alpha.tga", TgaBuilder.Colour(2, 1, picture, depth: 32, alphaBits: 8))));
        Assert.Equal([Red, Blue], Decode(Tga("noalpha.tga", TgaBuilder.Colour(2, 1, picture, depth: 32, alphaBits: 0))));
    }

    [Fact]
    public void DecodeSquareBgra_ReturnsSquareOfRequestedSize()
    {
        string path = Tga("wide.tga", TgaBuilder.Colour(8, 4, Enumerable.Repeat(Red, 32).ToArray()));

        Assert.Equal(Enumerable.Repeat(new byte[] { 0, 0, 255, 255 }, 3 * 3).SelectMany(pixel => pixel),
                     ImageDecoder.DecodeSquareBgra(path, 3));
    }

    [Fact]
    public void Decode_AnotherFormatNamedTga_FallsBackToWic()
    {
        string path = Tga("really-a-png.tga", ApngBuilder.Still(2, 1, [Red, Blue]));

        Assert.Equal([Red, Blue], Decode(path));
        Assert.Equal(3 * 3 * 4, ImageDecoder.DecodeSquareBgra(path, 3).Length);
    }

    [Fact]
    public void Decode_FileThatIsNoPictureOrIsCutOff_Throws()
    {
        byte[] whole = TgaBuilder.Colour(2, 2, Four);
        byte[] packed = TgaBuilder.Colour(2, 2, Four, packed: true);

        Assert.ThrowsAny<Exception>(() => Decode(Tga("garbage.tga", [1, 2, 3, 4])));
        Assert.ThrowsAny<Exception>(() => Decode(Tga("cut.tga", whole[..^3])));
        Assert.ThrowsAny<Exception>(() => Decode(Tga("cutpacked.tga", packed[..^3])));
    }
}
