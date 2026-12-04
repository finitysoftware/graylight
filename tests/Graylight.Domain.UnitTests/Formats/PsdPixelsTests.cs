using Graylight.Domain.Formats;
using Xunit;

namespace Graylight.Domain.UnitTests.Formats;

public sealed class PsdPixelsTests
{
    // A file of two pixels in a row.
    static PsdLayout Layout(PsdColour colour, int bytesPerSample = 1)
        => new(Width: 2, Height: 1, Channels: 5, bytesPerSample, colour, IsLarge: false, IsPacked: false, 0, null, null);

    static byte[] Row(PsdLayout layout, params byte[] channels)
    {
        byte[] bgra = new byte[8];
        PsdPixels.WriteBgraRow(layout, channels, bgra);
        return bgra;
    }

    [Fact]
    public void WriteBgraRow_Rgb_InterleavesTheChannelsBlueFirstAndOpaque()
        => Assert.Equal([50, 30, 10, 255, 60, 40, 20, 255],
                        Row(Layout(PsdColour.Rgb), 10, 20, /* green */ 30, 40, /* blue */ 50, 60));

    [Fact]
    public void WriteBgraRow_Grayscale_RepeatsTheValueInEveryColour()
        => Assert.Equal([7, 7, 7, 255, 200, 200, 200, 255], Row(Layout(PsdColour.Grayscale), 7, 200));

    [Fact]
    public void WriteBgraRow_SixteenBitSamples_AreShownByTheirHighByte()
        => Assert.Equal([0x56, 0x34, 0x12, 255, 0x00, 0x80, 0xFF, 255],
                        Row(Layout(PsdColour.Rgb, bytesPerSample: 2),
                            0x12, 0xAB, 0xFF, 0xFF, /* green */ 0x34, 0xCD, 0x80, 0x00, /* blue */ 0x56, 0xEF, 0x00, 0x7F));

    // Photoshop stores CMYK the wrong way round: 255 is no ink, 0 is all of it.
    [Fact]
    public void WriteBgraRow_Cmyk_PaperWithoutInkIsWhiteAndFullBlackIsBlack()
        => Assert.Equal([255, 255, 255, 255, 0, 0, 0, 255],
                        Row(Layout(PsdColour.Cmyk), 255, 255, /* magenta */ 255, 255, /* yellow */ 255, 255, /* black */ 255, 0));

    [Fact]
    public void WriteBgraRow_Cmyk_RoundsToTheNearestValue()
        => Assert.Equal([133, 133, 113, 255], // 144 · 235 / 255 is 132.7, and 123 · 235 / 255 is 113.4
                        Row(Layout(PsdColour.Cmyk), 123, 255, /* magenta */ 144, 255, /* yellow */ 144, 255, /* black */ 235, 255)[..4]);

    [Fact]
    public void WriteBgraRow_Cmyk_EachInkTakesItsColourAwayAndBlackDarkensWhatIsLeft()
        => Assert.Equal([255, 255, 0, 255, 128, 64, 128, 255],
                        Row(Layout(PsdColour.Cmyk), 0, 255, /* magenta */ 255, 128, /* yellow */ 255, 255, /* black */ 255, 128));
}
