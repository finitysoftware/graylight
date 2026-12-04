using Graylight.Domain.Formats;
using Xunit;

namespace Graylight.Domain.UnitTests.Formats;

public sealed class FrameCanvasTests
{
    const uint Red = 0xFFFF0000, Green = 0xFF00FF00, Blue = 0xFF0000FF, Black = 0xFF000000, HalfBlack = 0x80000000,
               HalfWhite = 0x80FFFFFF, Nothing = 0;

    static byte[] Bgra(params uint[] pixels)
    {
        byte[] bytes = new byte[pixels.Length * 4];
        Buffer.BlockCopy(pixels, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    static uint[] Shown(FrameCanvas canvas)
    {
        uint[] pixels = new uint[canvas.Pixels.Length / 4];
        Buffer.BlockCopy(canvas.Pixels.ToArray(), 0, pixels, 0, canvas.Pixels.Length);
        return pixels;
    }

    static CanvasFrame Frame(int left, int top, int width, int height, FrameDisposal disposal = FrameDisposal.Keep,
                             FrameBlend blend = FrameBlend.Over)
        => new(left, top, width, height, DelayMs: 0, disposal, blend);

    // A 2 × 2 canvas that already shows red everywhere.
    static FrameCanvas RedCanvas(FrameDisposal disposalOfTheRed = FrameDisposal.Keep)
    {
        var canvas = new FrameCanvas(2, 2);
        canvas.Show(Frame(0, 0, 2, 2, disposalOfTheRed), Bgra(Red, Red, Red, Red));
        return canvas;
    }

    // The size comes from the file. A byte count that wrapped round would make a canvas the frames do not fit.
    [Fact]
    public void New_SizeWhoseBytesDoNotFitAnInt_Throws()
        => Assert.Throws<OverflowException>(() => new FrameCanvas(65_535, 16_385));

    [Fact]
    public void Show_FrameSmallerThanTheCanvas_LeavesTheRestTransparent()
    {
        var canvas = new FrameCanvas(2, 2);

        canvas.Show(Frame(1, 0, 1, 2), Bgra(Red, Blue));

        Assert.Equal([Nothing, Red, Nothing, Blue], Shown(canvas));
    }

    [Fact]
    public void Show_LaterFrame_IsLaidOverWhatIsThere()
    {
        FrameCanvas canvas = RedCanvas();

        canvas.Show(Frame(0, 1, 2, 1), Bgra(Green, Blue));

        Assert.Equal([Red, Red, Green, Blue], Shown(canvas));
    }

    [Fact]
    public void Show_TransparentPixelsOfAFrame_LeaveTheCanvasAsItIs()
    {
        FrameCanvas canvas = RedCanvas();

        canvas.Show(Frame(0, 0, 2, 2), Bgra(Nothing, Green, Nothing, Nothing));

        Assert.Equal([Red, Green, Red, Red], Shown(canvas));
    }

    [Fact]
    public void Show_TransparentPixelWhereTheCanvasIsEmpty_LeavesItEmpty()
    {
        var canvas = new FrameCanvas(2, 1);

        canvas.Show(Frame(0, 0, 2, 1), Bgra(Nothing, Red));

        Assert.Equal([Nothing, Red], Shown(canvas));
    }

    // Over black half white is solid grey. Over half-transparent black three quarters of the pixel are covered, two
    // thirds of that by the white on top. Where the canvas was empty there is nothing to mix with.
    [Fact]
    public void Show_PartlyTransparentPixel_IsMixedWithWhatIsUnderIt()
    {
        var canvas = new FrameCanvas(3, 1);
        canvas.Show(Frame(0, 0, 2, 1), Bgra(Black, HalfBlack));

        canvas.Show(Frame(0, 0, 3, 1), Bgra(HalfWhite, HalfWhite, HalfWhite));

        Assert.Equal([0xFF808080, 0xC0AAAAAA, HalfWhite], Shown(canvas));
    }

    [Fact]
    public void Show_FrameThatReplaces_PutsEvenItsTransparentPixelsInPlaceOfTheCanvas()
    {
        FrameCanvas canvas = RedCanvas();

        canvas.Show(Frame(0, 0, 2, 1, blend: FrameBlend.Replace), Bgra(Nothing, HalfWhite));

        Assert.Equal([Nothing, HalfWhite, Red, Red], Shown(canvas));
    }

    [Fact]
    public void Show_AfterAFrameThatRestoresTheBackground_ItsRectangleIsCleared()
    {
        FrameCanvas canvas = RedCanvas();
        canvas.Show(Frame(0, 0, 1, 2, FrameDisposal.RestoreBackground), Bgra(Blue, Blue));

        canvas.Show(Frame(1, 1, 1, 1), Bgra(Green));

        Assert.Equal([Nothing, Red, Nothing, Green], Shown(canvas));
    }

    [Fact]
    public void Show_AfterAFrameThatRestoresThePrevious_WhatWasUnderItIsBack()
    {
        FrameCanvas canvas = RedCanvas();
        canvas.Show(Frame(0, 0, 1, 2, FrameDisposal.RestorePrevious), Bgra(Blue, Blue));
        Assert.Equal([Blue, Red, Blue, Red], Shown(canvas));

        canvas.Show(Frame(1, 1, 1, 1), Bgra(Green));

        Assert.Equal([Red, Red, Red, Green], Shown(canvas));
    }

    [Fact]
    public void Clear_StartsOverWithAnEmptyCanvasAndNothingToDisposeOf()
    {
        FrameCanvas canvas = RedCanvas(FrameDisposal.RestorePrevious);

        canvas.Clear();
        canvas.Show(Frame(0, 0, 1, 1), Bgra(Green));

        Assert.Equal([Green, Nothing, Nothing, Nothing], Shown(canvas));
    }
}
