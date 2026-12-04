using System.Drawing;
using System.Drawing.Imaging;
using Graylight.Desktop.Platform;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Platform;

// The bitmap a paste is given: a BITMAPV5HEADER for 32-bit BGRA with alpha in sRGB, then the rows from the bottom up,
// the order every reader of a DIB takes for a positive height.
public sealed class ClipboardBitmapTests : IDisposable
{
    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    [Fact]
    public void Decode_GivesTheHeaderAndThenTheRowsFromTheBottomUp()
    {
        Color[] rows = [Color.Red, Color.Lime, Color.Blue];
        string path = _images.Save("rows.png", 2, 3, (_, y) => rows[y], ImageFormat.Png);

        byte[] dib = GlobalMemoryReader.ReadAndFree(ClipboardBitmap.Decode(path));

        Assert.Equal(124, BitConverter.ToInt32(dib, 0));                // the header's size
        Assert.Equal((2, 3), (BitConverter.ToInt32(dib, 4), BitConverter.ToInt32(dib, 8)));
        Assert.Equal(1, BitConverter.ToUInt16(dib, 12));                // planes
        Assert.Equal(32, BitConverter.ToUInt16(dib, 14));               // bits per pixel
        Assert.Equal(3, BitConverter.ToInt32(dib, 16));                 // BI_BITFIELDS
        Assert.Equal(24, BitConverter.ToInt32(dib, 20));                // the pixels' size
        Assert.Equal(0x00FF0000u, BitConverter.ToUInt32(dib, 40));      // red
        Assert.Equal(0x0000FF00u, BitConverter.ToUInt32(dib, 44));      // green
        Assert.Equal(0x000000FFu, BitConverter.ToUInt32(dib, 48));      // blue
        Assert.Equal(0xFF000000u, BitConverter.ToUInt32(dib, 52));      // alpha
        Assert.Equal(0x73524742u, BitConverter.ToUInt32(dib, 56));      // LCS_sRGB
        Assert.Equal(
            [.. TestImages.Bgra(Color.Blue, 2), .. TestImages.Bgra(Color.Lime, 2), .. TestImages.Bgra(Color.Red, 2)],
            dib[124..148]);
    }

    // A paste of a file that no longer decodes gets nothing rather than ending the program.
    [Fact]
    public void Decode_FileThatIsNoPicture_GivesNothing()
    {
        string path = _images.WriteBytes("broken.png", [1, 2, 3]);

        Assert.Equal(IntPtr.Zero, ClipboardBitmap.Decode(path));
    }
}
