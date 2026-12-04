using System.Drawing;
using Xunit;

namespace Graylight.Desktop.UnitTests;

// The pixels of one presented frame, as the swap chain holds them: RGBA with premultiplied alpha.
sealed class RenderedFrame(int width, byte[] rgba)
{
    public static readonly Color Backdrop = Color.FromArgb(166, 0, 0, 0); // Shows wherever nothing opaque is drawn.

    public Color At(int x, int y)
    {
        int i = (y * width + x) * 4;
        return Color.FromArgb(rgba[i + 3], rgba[i], rgba[i + 1], rgba[i + 2]);
    }

    public void AssertPixel(Color expected, int x, int y, int tolerance = 1)
    {
        Color actual = At(x, y);
        bool close = Math.Abs(actual.R - expected.R) <= tolerance && Math.Abs(actual.G - expected.G) <= tolerance
                  && Math.Abs(actual.B - expected.B) <= tolerance && Math.Abs(actual.A - expected.A) <= tolerance;
        Assert.True(close, $"pixel ({x}, {y}): expected {expected}, got {actual}");
    }
}
