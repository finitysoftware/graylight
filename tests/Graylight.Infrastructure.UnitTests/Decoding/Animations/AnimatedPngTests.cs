using Graylight.Infrastructure.Decoding.Animations;
using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using Xunit;
using static Graylight.Infrastructure.UnitTests.Decoding.Animations.AnimationFrames;

namespace Graylight.Infrastructure.UnitTests.Decoding.Animations;

// Animated PNGs built by hand; each frame is decoded through WIC and composed on the canvas.
public sealed class AnimatedPngTests : IDisposable
{
    const uint Red = 0xFFFF0000, Green = 0xFF00FF00, Blue = 0xFF0000FF, White = 0xFFFFFFFF, Black = 0xFF000000,
               HalfWhite = 0x80FFFFFF, Nothing = 0;

    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    // 2 × 2: a red, green, blue and white pixel for 50 ms, then the top right one turns blue for 70 ms.
    static byte[] TwoFrames() => new ApngBuilder(2, 2)
        .Frame(0, 0, 2, 2, [Red, Green, Blue, White], delay: 5)
        .Frame(1, 0, 1, 1, [Blue], delay: 7)
        .Build();

    string Png(string name, byte[] file) => _images.WriteBytes(name, file);

    [Theory]
    [InlineData("two.png")]
    [InlineData("two.apng")]
    [InlineData("TWO.PNG")]
    public void TryOpenAnimation_AnimatedPng_DeliversItsFramesComposedOnTheCanvas(string name)
    {
        using Animation? animation = ImageDecoder.TryOpenAnimation(Png(name, TwoFrames()));

        Assert.NotNull(animation);
        Assert.Equal((2, 2, 2), (animation.Width, animation.Height, animation.FrameCount));

        Assert.Equal([Red, Green, Blue, White], NextFrame(animation));
        Assert.Equal(50, animation.CurrentFrameEndMs);
        Assert.True(animation.HasMoreFrames);

        Assert.Equal([Red, Blue, Blue, White], NextFrame(animation));
        Assert.Equal(120, animation.CurrentFrameEndMs);
        Assert.False(animation.HasMoreFrames);
    }

    [Fact]
    public void TryOpenAnimation_PngThatIsNoAnimation_ReturnsNull()
    {
        Assert.Null(ImageDecoder.TryOpenAnimation(Png("still.png", ApngBuilder.Still(2, 1, [Red, Blue]))));
        Assert.Null(ImageDecoder.TryOpenAnimation(Png("one.png", new ApngBuilder(1, 1).Frame(0, 0, 1, 1, [Red]).Build())));
        Assert.Null(ImageDecoder.TryOpenAnimation(Png("garbage.png", [1, 2, 3, 4])));
        Assert.Null(ImageDecoder.TryOpenAnimation(Png("renamed.jpg", TwoFrames()))); // only PNG names are looked into
    }

    [Theory]
    [InlineData(1, 1)]  // reaches past the right edge
    [InlineData(0, 2)]  // lies below the canvas
    [InlineData(-1, 0)] // begins left of the canvas
    [InlineData(0, -1)] // begins above it
    public void TryOpenAnimation_FrameThatDoesNotLieWithinTheCanvas_IsNotPlayed(int left, int top)
    {
        byte[] file = new ApngBuilder(2, 2)
            .Frame(0, 0, 2, 2, [Red, Red, Red, Red], delay: 5)
            .Frame(left, top, 2, 1, [Blue, Blue], delay: 5)
            .Build();

        Assert.Null(ImageDecoder.TryOpenAnimation(Png("outside.png", file)));
    }

    // fcTL stores a frame's size unsigned; a value above int.MaxValue reads as negative.
    [Fact]
    public void TryOpenAnimation_FrameOfANegativeSize_IsNotPlayed()
    {
        byte[] file = new ApngBuilder(2, 2)
            .Frame(0, 0, 2, 2, [Red, Red, Red, Red], delay: 5)
            .Frame(0, 0, -1, -1, [Red], delay: 5)
            .Build();

        Assert.Null(ImageDecoder.TryOpenAnimation(Png("negative.png", file)));
    }

    // A download that broke off: the file announces two frames and holds one. That one is a still picture.
    [Fact]
    public void TryOpenAnimation_FileCutOffInsideItsSecondFrame_ReturnsNull()
    {
        byte[] file = TwoFrames();

        Assert.Null(ImageDecoder.TryOpenAnimation(Png("cut.png", file[..^20])));
    }

    [Fact]
    public void IsAnimation_TellsAnimatedPngsFromStillsAndFromFilesThatCannotBeRead()
    {
        Assert.True(ImageDecoder.IsAnimation(Png("two.png", TwoFrames())));
        Assert.True(ImageDecoder.IsAnimation(Png("two.apng", TwoFrames())));
        Assert.False(ImageDecoder.IsAnimation(Png("still.png", ApngBuilder.Still(2, 1, [Red, Blue]))));
        Assert.False(ImageDecoder.IsAnimation(Png("one.png", new ApngBuilder(1, 1).Frame(0, 0, 1, 1, [Red]).Build())));
        Assert.False(ImageDecoder.IsAnimation(Png("garbage.png", [1, 2, 3, 4])));
        Assert.False(ImageDecoder.IsAnimation(_images.PathFor("missing.png")));
    }

    // The default picture a viewer without APNG support shows need not be part of the animation.
    [Fact]
    public void Frames_PictureThatIsNotAFrame_IsNeverShown()
    {
        byte[] file = new ApngBuilder(2, 1)
            .Picture([White, White])
            .Frame(0, 0, 2, 1, [Red, Green], delay: 5)
            .Frame(1, 0, 1, 1, [Blue], delay: 5)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Png("apart.png", file))!;

        Assert.Equal(2, animation.FrameCount);
        Assert.Equal([Red, Green], NextFrame(animation));
        Assert.Equal([Red, Blue], NextFrame(animation));
    }

    [Theory]
    [InlineData(1, 0xFF808080)] // laid over the canvas: half white on black is grey
    [InlineData(0, HalfWhite)]  // put in place of what the canvas held
    public void Frames_PartlyTransparentPixel_IsMixedWithTheCanvasOrReplacesIt(int blend, uint expected)
    {
        byte[] file = new ApngBuilder(1, 1)
            .Frame(0, 0, 1, 1, [Black], delay: 5)
            .Frame(0, 0, 1, 1, [HalfWhite], delay: 5, blend: blend)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Png("blend.png", file))!;
        NextFrame(animation);

        Assert.Equal([expected], NextFrame(animation));
    }

    [Fact]
    public void Frames_OfAPaletteFile_AreReadThroughThePalette()
    {
        byte[] file = new ApngBuilder(2, 1, palette: [Red, Blue, Green])
            .Frame(0, 0, 2, 1, [0, 1], delay: 5)
            .Frame(0, 0, 1, 1, [2], delay: 5)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Png("indexed.png", file))!;

        Assert.Equal([Red, Blue], NextFrame(animation));
        Assert.Equal([Green, Blue], NextFrame(animation));
    }

    [Fact]
    public void Frames_PixelsSpreadOverSeveralChunks_ComeOutWhole()
    {
        byte[] file = new ApngBuilder(2, 2)
            .Frame(0, 0, 2, 2, [Red, Red, Red, Red], delay: 5, dataChunks: 2)
            .Frame(0, 0, 2, 2, [Red, Green, Blue, White], delay: 5, dataChunks: 3)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Png("pieces.png", file))!;

        Assert.Equal([Red, Red, Red, Red], NextFrame(animation));
        Assert.Equal([Red, Green, Blue, White], NextFrame(animation));
    }

    // WIC reads damaged pixel data as empty pixels without complaint, but refuses an impossible header: here the
    // second frame gets a width of zero, which stands eight bytes behind its fcTL chunk name.
    [Fact]
    public void Frames_OneThatDoesNotDecode_EndsPlaybackWithoutThrowing()
    {
        byte[] file = new ApngBuilder(1, 1)
            .Frame(0, 0, 1, 1, [Red], delay: 5)
            .Frame(0, 0, 1, 1, [Blue], delay: 5)
            .Build();
        file.AsSpan(file.AsSpan().LastIndexOf("fcTL"u8) + 8, 4).Clear();
        using Animation animation = ImageDecoder.TryOpenAnimation(Png("damaged.png", file))!;
        NextFrame(animation);

        using var target = new PixelDestination();
        var (destination, pitch) = target.Provide(1, 1);

        Assert.False(animation.TryCopyNextFrame(destination, pitch));
    }

    // The first frame covers only the left pixel, so what the second one drew must not survive into the next cycle.
    [Fact]
    public void Reset_AfterTheLastFrame_StartsOverOnAnEmptyCanvas()
    {
        byte[] file = new ApngBuilder(2, 1)
            .Picture([White, White])
            .Frame(0, 0, 1, 1, [Red], delay: 5)
            .Frame(1, 0, 1, 1, [Blue], delay: 5)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Png("cycle.png", file))!;
        NextFrame(animation);
        Assert.Equal([Red, Blue], NextFrame(animation));

        animation.Reset();

        Assert.Equal([Red, Nothing], NextFrame(animation));
        Assert.Equal(50, animation.CurrentFrameEndMs);
    }
}
