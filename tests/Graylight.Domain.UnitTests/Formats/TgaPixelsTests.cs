using Graylight.Domain.Formats;
using Xunit;

namespace Graylight.Domain.UnitTests.Formats;

public sealed class TgaPixelsTests
{
    static TgaLayout Layout(TgaKind kind, int width, int bytesPerPixel, bool hasAlpha = false, byte[]? palette = null)
        => new(width, 1, kind, bytesPerPixel, hasAlpha, IsTopDown: false, IsPacked: false, DataOffset: 18, palette ?? []);

    static byte[] Row(TgaLayout layout, params byte[] stored)
    {
        byte[] bgra = new byte[layout.Width * 4];
        TgaPixels.WriteBgraRow(layout, stored, bgra);
        return bgra;
    }

    [Fact]
    public void WriteBgraRow_ThreeBytePixels_AreAlreadyInOrderAndBecomeOpaque()
    {
        byte[] row = Row(Layout(TgaKind.Colour, 2, 3), 10, 20, 30, 40, 50, 60);

        Assert.Equal([10, 20, 30, 255, 40, 50, 60, 255], row);
    }

    [Fact]
    public void WriteBgraRow_FourBytePixelsWithAlpha_KeepIt()
    {
        byte[] row = Row(Layout(TgaKind.Colour, 2, 4, hasAlpha: true), 10, 20, 30, 0, 40, 50, 60, 128);

        Assert.Equal([10, 20, 30, 0, 40, 50, 60, 128], row);
    }

    // Many files leave the fourth byte empty; shown as alpha it would make the whole picture invisible.
    [Fact]
    public void WriteBgraRow_FourBytePixelsWithoutAlpha_AreOpaqueWhateverTheFourthByteHolds()
    {
        byte[] row = Row(Layout(TgaKind.Colour, 1, 4), 10, 20, 30, 0);

        Assert.Equal([10, 20, 30, 255], row);
    }

    // Sixteen bits: five each of blue, green and red from the lowest bit up. Five bits are spread over eight so that
    // the brightest stays the brightest: 31 becomes 255, 16 becomes 132.
    [Fact]
    public void WriteBgraRow_TwoBytePixels_AreSpreadFromFiveBitsToEight()
    {
        int red = 31 << 10, green = 16 << 5, blue = 1;
        int both = red | green | blue;

        byte[] row = Row(Layout(TgaKind.Colour, 2, 2), (byte)both, (byte)(both >> 8), 0xFF, 0xFF);

        Assert.Equal([8, 132, 255, 255, 255, 255, 255, 255], row);
    }

    [Fact]
    public void WriteBgraRow_GrayPixels_BecomeGreyAndOpaque()
    {
        Assert.Equal([0, 0, 0, 255, 200, 200, 200, 255], Row(Layout(TgaKind.Gray, 2, 1), 0, 200));
    }

    [Fact]
    public void WriteBgraRow_GrayPixelsWithAlpha_KeepIt()
    {
        byte[] row = Row(Layout(TgaKind.Gray, 2, 2, hasAlpha: true), 10, 128, 200, 0);

        Assert.Equal([10, 10, 10, 128, 200, 200, 200, 0], row);
    }

    [Fact]
    public void WriteBgraRow_MappedPixels_AreLookedUpInThePalette()
    {
        byte[] palette = [1, 2, 3, 255, 4, 5, 6, 255];

        Assert.Equal([4, 5, 6, 255, 1, 2, 3, 255, 4, 5, 6, 255], Row(Layout(TgaKind.Mapped, 3, 1, palette: palette), 1, 0, 1));
    }
}
