using Graylight.Desktop.Platform;
using Xunit;
using Line = Graylight.Desktop.Platform.TextBitmap.Line;

namespace Graylight.Desktop.UnitTests.Platform;

public sealed class TextBitmapTests
{
    const int NoLimit = 10_000;
    const string Face = "Segoe UI";

    // The strongest alpha among the pixels of a rectangle.
    static byte Ink(byte[] pixels, int width, int left, int top, int right, int bottom)
    {
        byte strongest = 0;
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
                strongest = Math.Max(strongest, pixels[(y * width + x) * 4 + 3]);
        return strongest;
    }

    [Fact]
    public void HasFace_TellsAnInstalledFontFromOneGdiWouldSubstitute()
    {
        Assert.True(TextBitmap.HasFace("Segoe UI"));
        Assert.True(TextBitmap.HasFace("segoe ui"));
        Assert.False(TextBitmap.HasFace("No Such Face"));
    }

    [Fact]
    public void Render_DrawsWhiteGlyphsOnATransparentGround()
    {
        byte[] pixels = TextBitmap.Render([new("Hello", Face, 40, 255)], NoLimit, 0, out int width, out int height);

        Assert.Equal(width * height * 4, pixels.Length);
        Assert.Equal(255, Ink(pixels, width, 0, 0, width, height)); // solid inside the strokes
        Assert.Equal(0, pixels[3]);                                 // nothing in the corner, above the letters
        for (int i = 0; i < pixels.Length; i += 4)
            Assert.True(pixels[i] == 255 && pixels[i + 1] == 255 && pixels[i + 2] == 255);
    }

    [Fact]
    public void Render_LineBrightness_IsHowOpaqueItsGlyphsAre()
    {
        byte[] pixels = TextBitmap.Render([new("Hello", Face, 40, 255), new("Hello", Face, 40, 128)], NoLimit, 0,
                                          out int width, out int height);

        Assert.Equal(255, Ink(pixels, width, 0, 0, width, height / 2));
        Assert.Equal(128, Ink(pixels, width, 0, height / 2, width, height));
    }

    [Fact]
    public void Render_DrawsEachLineInItsOwnFace()
    {
        TextBitmap.Render([new("Hello", Face, 40, 255)], NoLimit, 0, out int proportional, out _);
        TextBitmap.Render([new("Hello", "Consolas", 40, 255)], NoLimit, 0, out int monospaced, out _);
        TextBitmap.Render([new("Hillo", "Consolas", 40, 255)], NoLimit, 0, out int monospacedToo, out _);

        Assert.NotEqual(proportional, monospaced);
        Assert.Equal(monospaced, monospacedToo);
    }

    [Fact]
    public void Render_StacksTheLinesWithTheSpacingBetweenThem()
    {
        TextBitmap.Render([new("Hello", Face, 40, 255)], NoLimit, 0, out _, out int one);
        TextBitmap.Render([new("Hello", Face, 40, 255), new("Hello", Face, 40, 255)], NoLimit, 0, out _, out int two);
        TextBitmap.Render([new("Hello", Face, 40, 255), new("Hello", Face, 40, 255)], NoLimit, 12, out _, out int spaced);

        Assert.Equal(one * 2, two);
        Assert.Equal(two + 12, spaced);
    }

    [Fact]
    public void Render_Spacing_MovesTheSecondLineDown()
    {
        Line[] lines = [new("Hello", Face, 40, 255), new("Hello", Face, 40, 255)];
        byte[] tight = TextBitmap.Render(lines, NoLimit, 0, out int width, out int tightHeight);
        byte[] spaced = TextBitmap.Render(lines, NoLimit, 12, out _, out int spacedHeight);

        Assert.Equal(LastInkRow(tight, width, tightHeight) + 12, LastInkRow(spaced, width, spacedHeight));

        static int LastInkRow(byte[] pixels, int width, int height)
        {
            int row = height - 1;
            while (Ink(pixels, width, 0, row, width, row + 1) == 0) row--;
            return row;
        }
    }

    [Fact]
    public void Render_CentersANarrowLineUnderAWideOne()
    {
        byte[] pixels = TextBitmap.Render([new("WWWWWWWWWWWW", Face, 40, 255), new("I", Face, 40, 255)], NoLimit, 0,
                                          out int width, out int height);

        int quarter = width / 4;
        Assert.Equal(0, Ink(pixels, width, 0, height / 2, quarter, height));
        Assert.Equal(0, Ink(pixels, width, width - quarter, height / 2, width, height));
        Assert.Equal(255, Ink(pixels, width, quarter, height / 2, width - quarter, height));
    }

    // The bars of the Ts run along the top of the line almost unbroken; the dots of an ellipsis sit at its foot.
    [Fact]
    public void Render_LineWiderThanTheLimit_IsCutShortWithAnEllipsis()
    {
        byte[] pixels = TextBitmap.Render([new(new string('T', 100), Face, 40, 255)], 300, 0, out int width, out int height);

        Assert.Equal(300, width);
        Assert.Equal(255, Ink(pixels, width, 0, 0, 40, height / 2));
        Assert.Equal(0, Ink(pixels, width, width - 12, 0, width, height / 2));
    }
}
