using Graylight.Domain.Formats;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Formats;

public sealed class TgaContainerTests
{
    const uint Red = 0xFFFF0000, Blue = 0xFF0000FF;

    static uint[] Pixels(int count) => new uint[count];

    [Theory]
    [InlineData(15, 2)] // the format has two names for five bits of each colour in two bytes
    [InlineData(16, 2)]
    [InlineData(24, 3)]
    [InlineData(32, 4)]
    public void Read_ColourPicture_ReportsItsSizeAndTheBytesOfAPixel(int depth, int bytesPerPixel)
    {
        TgaLayout? tga = TgaContainer.Read(TgaBuilder.Colour(300, 2, Pixels(600), depth));

        Assert.NotNull(tga);
        Assert.Equal((300, 2), (tga.Width, tga.Height));
        Assert.Equal((TgaKind.Colour, bytesPerPixel), (tga.Kind, tga.BytesPerPixel));
        Assert.Equal(18, tga.DataOffset);
        Assert.False(tga.IsPacked);
    }

    [Fact]
    public void Read_GrayPicture_HasOneByteAPixelAndASecondOneWhenItHasAlpha()
    {
        TgaLayout plain = TgaContainer.Read(TgaBuilder.Gray(2, 1, [10, 20]))!;
        TgaLayout withAlpha = TgaContainer.Read(TgaBuilder.Gray(2, 1, [10, 20], alphas: [255, 0]))!;

        Assert.Equal((TgaKind.Gray, 1, false), (plain.Kind, plain.BytesPerPixel, plain.HasAlpha));
        Assert.Equal((TgaKind.Gray, 2, true), (withAlpha.Kind, withAlpha.BytesPerPixel, withAlpha.HasAlpha));
    }

    [Fact]
    public void Read_PackedPicture_IsMarkedAsPacked()
    {
        Assert.True(TgaContainer.Read(TgaBuilder.Colour(2, 1, [Red, Red], packed: true))!.IsPacked);
        Assert.True(TgaContainer.Read(TgaBuilder.Gray(2, 1, [7, 7], packed: true))!.IsPacked);
        Assert.True(TgaContainer.Read(TgaBuilder.Mapped(2, 1, [Red], [0, 0], packed: true))!.IsPacked);
    }

    [Fact]
    public void Read_Header_SaysWhichRowComesFirst()
    {
        Assert.False(TgaContainer.Read(TgaBuilder.Colour(1, 1, [Red]))!.IsTopDown);
        Assert.True(TgaContainer.Read(TgaBuilder.Colour(1, 1, [Red], topDown: true))!.IsTopDown);
    }

    // A colour of four bytes has room for alpha, and only the header says whether the fourth byte is one.
    [Fact]
    public void Read_Alpha_IsThereOnlyWhenTheHeaderClaimsIt()
    {
        Assert.True(TgaContainer.Read(TgaBuilder.Colour(1, 1, [Red], depth: 32, alphaBits: 8))!.HasAlpha);
        Assert.False(TgaContainer.Read(TgaBuilder.Colour(1, 1, [Red], depth: 32, alphaBits: 0))!.HasAlpha);
        Assert.False(TgaContainer.Read(TgaBuilder.Colour(1, 1, [Red], depth: 16, alphaBits: 1))!.HasAlpha);
    }

    [Fact]
    public void Read_TextAheadOfThePixels_IsSteppedOver()
    {
        TgaLayout tga = TgaContainer.Read(TgaBuilder.Colour(1, 1, [Red], id: "made by hand"))!;

        Assert.Equal(18 + 12, tga.DataOffset);
    }

    [Theory]
    [InlineData(15, 2)]
    [InlineData(16, 2)]
    [InlineData(24, 3)]
    [InlineData(32, 4)]
    public void Read_MappedPicture_BringsItsColoursAsBgra(int paletteDepth, int bytesPerColour)
    {
        TgaLayout tga = TgaContainer.Read(TgaBuilder.Mapped(2, 1, [Red, Blue], [1, 0], paletteDepth))!;

        Assert.Equal((TgaKind.Mapped, 1), (tga.Kind, tga.BytesPerPixel));
        Assert.Equal([0, 0, 255, 255, 255, 0, 0, 255], tga.Palette);
        Assert.Equal(18 + 2 * bytesPerColour, tga.DataOffset);
    }

    // Unpacked pixels take a known number of bytes, and all of them must be in the file.
    [Fact]
    public void Read_UnpackedPictureLargerThanTheFile_ReturnsNull()
    {
        byte[] file = TgaBuilder.Colour(2, 1, Pixels(2), 32);

        Assert.Null(TgaContainer.Read(file[..^1]));
    }

    [Fact]
    public void Read_NotATgaThisViewerDecodes_ReturnsNull()
    {
        byte[] good = TgaBuilder.Colour(1, 1, [Red]);
        byte[] With(int position, byte value)
        {
            byte[] file = (byte[])good.Clone();
            file[position] = value;
            return file;
        }

        Assert.Null(TgaContainer.Read([]));
        Assert.Null(TgaContainer.Read(good.AsSpan(0, 17)));   // cut off inside the header
        Assert.Null(TgaContainer.Read(With(2, 0)));           // a file with no picture in it
        Assert.Null(TgaContainer.Read(With(2, 32)));          // a kind of packing nobody writes
        Assert.Null(TgaContainer.Read(With(16, 12)));         // a pixel depth the format does not have
        Assert.Null(TgaContainer.Read(With(12, 0)));          // no width
        Assert.Null(TgaContainer.Read(With(14, 0)));          // no height
        Assert.Null(TgaContainer.Read(TgaBuilder.Mapped(1, 1, [Red, Blue], [0]).AsSpan(0, 20))); // palette cut off
        Assert.Null(TgaContainer.Read(TgaBuilder.Mapped(1, 1, [Red, Blue], [0], paletteDepth: 8))); // 8-bit palette
    }
}
