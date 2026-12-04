using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Graylight.Desktop.Platform;
using Graylight.TestSupport;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Xunit;
using D2DPixelFormat = Vortice.DCommon.PixelFormat;
using Format = Vortice.DXGI.Format;

namespace Graylight.Desktop.UnitTests.Platform;

// The preview the print window shows: a Letter page, 816 × 1056, with half an inch the printer does not reach, drawn
// at half its size. What goes to the printer is not drawn here: only the print window hands out a document to write.
public sealed class PrintedPictureTests : IDisposable
{
    static readonly PageDescription Letter = new()
    {
        PageWidth = 816, PageHeight = 1056,
        ImageableX = 48, ImageableY = 48, ImageableWidth = 720, ImageableHeight = 960,
    };

    readonly TestImages _images = new();
    readonly Direct2DDevice _direct2D = new();

    public void Dispose()
    {
        _direct2D.Dispose();
        _images.Dispose();
    }

    // At half size a picture of 200 × 100 lies from 24 to 384 across and from 174 to 354 down.
    [Fact]
    public void Preview_DrawsThePictureWhereItLiesOnAWhitePage()
    {
        string path = _images.SaveSolid("red.png", 200, 100, Color.Red, ImageFormat.Png);
        using var picture = new PrintedPicture(_direct2D, path);

        using ID2D1Bitmap1 preview = picture.Preview(Letter, 408, 528);

        Assert.Equal((408, 528), (preview.PixelSize.Width, preview.PixelSize.Height));
        Assert.Equal(Color.Red.ToArgb(), At(preview, 204, 264).ToArgb());
        Assert.Equal(Color.White.ToArgb(), At(preview, 204, 150).ToArgb()); // above the picture
        Assert.Equal(Color.White.ToArgb(), At(preview, 10, 264).ToArgb());  // beside it, where the printer cannot reach
    }

    // The decoder gives straight alpha and Direct2D draws premultiplied, so half-transparent grey of 200 over the white
    // page comes out at 227; taken as premultiplied, it would come out white.
    [Fact]
    public void Preview_LaysATranslucentPictureOverTheWhitePage()
    {
        string path = _images.SaveSolid("grey.png", 200, 100, Color.FromArgb(128, 200, 200, 200), ImageFormat.Png);
        using var picture = new PrintedPicture(_direct2D, path);

        using ID2D1Bitmap1 preview = picture.Preview(Letter, 408, 528);

        Assert.InRange(At(preview, 204, 264).R, 226, 228);
    }

    // The bitmap is drawn on the GPU; a copy of it the CPU may read is made to look at one pixel.
    Color At(ID2D1Bitmap1 bitmap, int x, int y)
    {
        var readable = new BitmapProperties1(new D2DPixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied), 96, 96,
                                             BitmapOptions.CpuRead | BitmapOptions.CannotDraw);
        using ID2D1Bitmap1 copy = _direct2D.Context.CreateBitmap(bitmap.PixelSize, IntPtr.Zero, 0, readable);
        copy.CopyFromBitmap(bitmap);
        MappedRectangle pixels = copy.Map(MapOptions.Read);
        try
        {
            return Color.FromArgb(Marshal.ReadInt32(pixels.Bits, y * (int)pixels.Pitch + x * 4));
        }
        finally
        {
            copy.Unmap();
        }
    }
}
