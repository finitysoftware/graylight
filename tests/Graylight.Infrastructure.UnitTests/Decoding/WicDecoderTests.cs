using System.Drawing;
using System.Drawing.Imaging;
using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Decoding;

public sealed class WicDecoderTests : IDisposable
{
    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    static readonly Color Teal = Color.FromArgb(255, 40, 80, 120);

    // 2×2 with one translucent pixel; rows: red, green / blue, translucent.
    static Color Quad(int x, int y) => (x, y) switch
    {
        (0, 0) => Color.FromArgb(255, 255, 0, 0),
        (1, 0) => Color.FromArgb(255, 0, 255, 0),
        (0, 1) => Color.FromArgb(255, 0, 0, 255),
        _ => Color.FromArgb(128, 10, 20, 30),
    };

    static readonly byte[] QuadBgra =
    [
        0, 0, 255, 255,   0, 255, 0, 255,
        255, 0, 0, 255,   30, 20, 10, 128,
    ];

    string QuadPng() => _images.Save("quad.png", 2, 2, Quad, ImageFormat.Png);

    [Fact]
    public void DecodeToBgra_ImageInMemory_ReturnsStraightAlphaBgraPixels()
    {
        byte[] data = File.ReadAllBytes(QuadPng());

        Assert.Equal(QuadBgra, WicDecoder.DecodeToBgra(data));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)] // rows wider than the pixels, like a GPU upload buffer
    public void DecodeToBgraDestination_WritesEachRowAtTheRequestedPitch(int rowPadding)
    {
        using var target = new PixelDestination(rowPadding);

        WicDecoder.DecodeToBgraDestination(QuadPng(), target.Provide, out int width, out int height);

        Assert.Equal(2, width);
        Assert.Equal(2, height);
        Assert.Equal(QuadBgra, target.Pixels());
    }

    [Fact]
    public void TryGetImageSize_ValidImage_ReportsItsDimensions()
    {
        byte[] data = File.ReadAllBytes(_images.SaveSolid("wide.png", 8, 4, Teal, ImageFormat.Png));

        Assert.True(WicDecoder.TryGetImageSize(data, out int width, out int height));
        Assert.Equal(8, width);
        Assert.Equal(4, height);
    }

    [Fact]
    public void TryGetImageSize_NotAnImage_ReturnsFalse()
    {
        Assert.False(WicDecoder.TryGetImageSize([1, 2, 3, 4, 5, 6, 7, 8], out int width, out int height));
        Assert.Equal(0, width);
        Assert.Equal(0, height);
    }

    [Fact]
    public void DecodeSquareBgra_File_ReturnsSquareOfRequestedSize()
    {
        string path = _images.SaveSolid("wide.png", 8, 4, Teal, ImageFormat.Png);

        Assert.Equal(TestImages.Bgra(Teal, 3 * 3), WicDecoder.DecodeSquareBgra(path, 3));
    }

    [Fact]
    public void DecodeSquareBgra_Memory_ReturnsSquareOfRequestedSize()
    {
        byte[] data = File.ReadAllBytes(_images.SaveSolid("tall.png", 4, 8, Teal, ImageFormat.Png));

        Assert.Equal(TestImages.Bgra(Teal, 3 * 3), WicDecoder.DecodeSquareBgra(data, 3));
    }

    // 6×2: red on the left third, green in the middle, blue on the right.
    [Fact]
    public void DecodeSquareBgra_CropsTheCenterOfTheLongSide()
    {
        string path = _images.Save("bands.png", 6, 2,
            (x, _) => x < 2 ? Color.Red : x < 4 ? Color.Lime : Color.Blue, ImageFormat.Png);

        byte[] square = WicDecoder.DecodeSquareBgra(path, 2);

        Assert.Equal(TestImages.Bgra(Color.Lime, 2 * 2), square);
    }

    [Fact]
    public void DecodeSquareBgra_SourceSmallerThanTheSquare_IsScaledUpToFillIt()
    {
        string path = _images.SaveSolid("tiny.png", 2, 2, Teal, ImageFormat.Png);

        Assert.Equal(TestImages.Bgra(Teal, 5 * 5), WicDecoder.DecodeSquareBgra(path, 5));
    }

    [Fact]
    public void SquareFromBgraPixels_ReturnsSquareOfRequestedSize()
    {
        byte[] square = WicDecoder.SquareFromBgraPixels(TestImages.Bgra(Teal, 8 * 4), 8, 4, 3);

        Assert.Equal(TestImages.Bgra(Teal, 3 * 3), square);
    }
}
