using System.Drawing;

namespace Graylight.Desktop.Platform;

// A page as the print window describes it, laid out as Windows.Graphics.Printing.PrintPageDescription: its size and
// the part of it the printer reaches, in device-independent pixels, and the printer's resolution.
struct PageDescription
{
    public float PageWidth, PageHeight;
    public float ImageableX, ImageableY, ImageableWidth, ImageableHeight;
    public uint DpiX, DpiY;

    // Where a picture of this shape lies: as large as the printable part allows, and in its middle.
    public readonly RectangleF PictureArea(float pictureWidth, float pictureHeight)
    {
        bool wide = pictureWidth * ImageableHeight >= pictureHeight * ImageableWidth;
        float width = wide ? ImageableWidth : ImageableHeight * pictureWidth / pictureHeight;
        float height = wide ? ImageableWidth * pictureHeight / pictureWidth : ImageableHeight;
        return new RectangleF(ImageableX + (ImageableWidth - width) / 2, ImageableY + (ImageableHeight - height) / 2,
                              width, height);
    }
}
