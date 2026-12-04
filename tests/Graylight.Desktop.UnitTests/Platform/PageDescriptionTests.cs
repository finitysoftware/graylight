using System.Drawing;
using Graylight.Desktop.Platform;
using Xunit;

namespace Graylight.Desktop.UnitTests.Platform;

// A Letter page at 96 per inch, 816 × 1056, whose printer leaves half an inch along every edge.
public sealed class PageDescriptionTests
{
    static readonly PageDescription Letter = new()
    {
        PageWidth = 816, PageHeight = 1056,
        ImageableX = 48, ImageableY = 48, ImageableWidth = 720, ImageableHeight = 960,
    };

    [Fact]
    public void PictureArea_ForAWidePicture_FillsThePrintableWidthAndCentresItsHeight()
        => Assert.Equal(new RectangleF(48, 348, 720, 360), Letter.PictureArea(200, 100));

    [Fact]
    public void PictureArea_ForATallPicture_FillsThePrintableHeightAndCentresItsWidth()
        => Assert.Equal(new RectangleF(288, 48, 240, 960), Letter.PictureArea(100, 400));
}
