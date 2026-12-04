using Graylight.Infrastructure.Decoding.Animations;
using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using Xunit;
using static Graylight.Infrastructure.UnitTests.Decoding.Animations.AnimationFrames;
using static Graylight.TestSupport.GifBuilder;

namespace Graylight.Infrastructure.UnitTests.Decoding.Animations;

// Animated GIFs built by hand, decoded through WIC and composed on the canvas.
public sealed class AnimatedGifTests : IDisposable
{
    const uint RedPixel = 0xFFFF0000, GreenPixel = 0xFF00FF00, BluePixel = 0xFF0000FF, WhitePixel = 0xFFFFFFFF, Nothing = 0;

    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    // 2 × 2: a red, green, blue and white pixel for 50 ms, then the top right one turns blue for 70 ms.
    static byte[] TwoFrames() => new GifBuilder(2, 2)
        .Loop()
        .Frame(0, 0, 2, 2, [Red, Green, Blue, White], delay: 5)
        .Frame(1, 0, 1, 1, [Blue], delay: 7)
        .Build();

    string Gif(string name, byte[] file) => _images.WriteBytes(name, file);

    [Fact]
    public void TryOpenAnimation_AnimatedGif_DeliversItsFramesComposedOnTheCanvas()
    {
        using Animation? animation = ImageDecoder.TryOpenAnimation(Gif("two.gif", TwoFrames()));

        Assert.NotNull(animation);
        Assert.Equal((2, 2, 2), (animation.Width, animation.Height, animation.FrameCount));

        Assert.Equal([RedPixel, GreenPixel, BluePixel, WhitePixel], NextFrame(animation));
        Assert.Equal(50, animation.CurrentFrameEndMs);
        Assert.True(animation.HasMoreFrames);

        Assert.Equal([RedPixel, BluePixel, BluePixel, WhitePixel], NextFrame(animation));
        Assert.Equal(120, animation.CurrentFrameEndMs);
        Assert.False(animation.HasMoreFrames);
    }

    [Fact]
    public void TryOpenAnimation_FileAnotherProgramHasOpenForWriting_IsOpenedAllTheSame()
    {
        string path = Gif("held.gif", TwoFrames());
        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        Assert.True(ImageDecoder.IsAnimation(path));
        using Animation? animation = ImageDecoder.TryOpenAnimation(path);
        Assert.NotNull(animation);
    }

    [Fact]
    public void TryOpenAnimation_StillGif_ReturnsNull()
    {
        string still = Gif("still.gif", new GifBuilder(2, 1).Frame(0, 0, 2, 1, [Red, Blue]).Build());

        Assert.Null(ImageDecoder.TryOpenAnimation(still));
    }

    [Fact]
    public void TryOpenAnimation_FileThatIsNoAnimation_ReturnsNull()
    {
        Assert.Null(ImageDecoder.TryOpenAnimation(Gif("garbage.gif", [1, 2, 3, 4])));
        Assert.Null(ImageDecoder.TryOpenAnimation(Gif("renamed.png", TwoFrames()))); // only .gif is looked into
    }

    [Fact]
    public void TryOpenAnimation_FrameThatReachesPastTheCanvas_IsNotPlayed()
    {
        byte[] file = new GifBuilder(2, 2)
            .Frame(0, 0, 2, 2, [Red, Red, Red, Red], delay: 5)
            .Frame(1, 1, 2, 1, [Blue, Blue], delay: 5)
            .Build();

        Assert.Null(ImageDecoder.TryOpenAnimation(Gif("overhang.gif", file)));
    }

    [Fact]
    public void IsAnimation_TellsAnimatedFilesFromStillsAndFromFilesThatCannotBeRead()
    {
        Assert.True(ImageDecoder.IsAnimation(Gif("two.gif", TwoFrames())));
        Assert.True(ImageDecoder.IsAnimation(Gif("TWO.GIF", TwoFrames())));
        Assert.True(ImageDecoder.IsAnimation(
            _images.WriteBytes("animated.webp", Convert.FromBase64String(WebpSamples.Animated))));
        Assert.False(ImageDecoder.IsAnimation(Gif("still.gif", new GifBuilder(1, 1).Frame(0, 0, 1, 1, [Red]).Build())));
        Assert.False(ImageDecoder.IsAnimation(Gif("garbage.gif", [1, 2, 3, 4])));
        Assert.False(ImageDecoder.IsAnimation(_images.PathFor("missing.gif")));
    }

    [Fact]
    public void Frames_TransparentColour_LetsTheEarlierFramesShow()
    {
        byte[] file = new GifBuilder(2, 2)
            .Frame(0, 0, 2, 2, [Red, Red, Red, Red], delay: 5)
            .Frame(0, 0, 2, 2, [White, Green, White, White], delay: 5, transparent: White)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Gif("keyed.gif", file))!;
        NextFrame(animation);

        Assert.Equal([RedPixel, GreenPixel, RedPixel, RedPixel], NextFrame(animation));
    }

    [Fact]
    public void Frames_DisposedOfByRestoringTheBackground_LeaveAHoleBehind()
    {
        byte[] file = new GifBuilder(2, 1)
            .Frame(0, 0, 2, 1, [Red, Red], delay: 5, disposal: 2)
            .Frame(1, 0, 1, 1, [Blue], delay: 5)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Gif("holes.gif", file))!;
        NextFrame(animation);

        Assert.Equal([Nothing, BluePixel], NextFrame(animation));
    }

    [Fact]
    public void Frames_WithNoDelayOrOneTooShortToShow_LastATenthOfASecond()
    {
        byte[] file = new GifBuilder(1, 1)
            .Frame(0, 0, 1, 1, [Red], delay: 0)
            .Frame(0, 0, 1, 1, [Blue], delay: 1)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Gif("fast.gif", file))!;

        NextFrame(animation);
        Assert.Equal(100, animation.CurrentFrameEndMs);
        NextFrame(animation);
        Assert.Equal(200, animation.CurrentFrameEndMs);
    }

    [Fact]
    public void Frames_OneThatDoesNotDecode_EndsPlaybackWithoutThrowing()
    {
        byte[] file = new GifBuilder(1, 1)
            .Frame(0, 0, 1, 1, [Red], delay: 5)
            .Frame(0, 0, 1, 1, [Blue], delay: 5, damaged: true)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Gif("damaged.gif", file))!;
        NextFrame(animation);

        using var target = new PixelDestination();
        var (destination, pitch) = target.Provide(1, 1);

        Assert.False(animation.TryCopyNextFrame(destination, pitch));
    }

    [Fact]
    public void TryCopyNextFrame_PastTheLastFrame_ReturnsFalse()
    {
        using Animation animation = ImageDecoder.TryOpenAnimation(Gif("two.gif", TwoFrames()))!;
        NextFrame(animation);
        NextFrame(animation);

        using var target = new PixelDestination();
        var (destination, pitch) = target.Provide(2, 2);

        Assert.False(animation.TryCopyNextFrame(destination, pitch));
        Assert.Equal(120, animation.CurrentFrameEndMs);
    }

    // The first frame covers only the left pixel, so what the second one drew must not survive into the next cycle.
    [Fact]
    public void Reset_AfterTheLastFrame_StartsOverOnAnEmptyCanvas()
    {
        byte[] file = new GifBuilder(2, 1)
            .Frame(0, 0, 1, 1, [Red], delay: 5)
            .Frame(1, 0, 1, 1, [Blue], delay: 5)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Gif("cycle.gif", file))!;
        NextFrame(animation);
        Assert.Equal([RedPixel, BluePixel], NextFrame(animation));

        animation.Reset();

        Assert.Equal([RedPixel, Nothing], NextFrame(animation));
        Assert.Equal(50, animation.CurrentFrameEndMs);
    }

    [Fact]
    public void TryCopyNextFrame_WiderRowPitch_WritesRowsAtThatPitch()
    {
        using Animation animation = ImageDecoder.TryOpenAnimation(Gif("two.gif", TwoFrames()))!;

        Assert.Equal([RedPixel, GreenPixel, BluePixel, WhitePixel], NextFrame(animation, rowPadding: 24));
    }

    // The load worker opens the animation and decodes its first frame; the render thread, an STA, decodes the rest.
    [Fact]
    public void Frames_DecodedOnAnotherThreadThanTheOneThatOpenedTheFile_ComeOutTheSame()
    {
        string path = Gif("two.gif", TwoFrames());
        Animation? animation = null;
        uint[] second = [];
        Exception? failure = null;

        var loadWorker = new Thread(() =>
        {
            animation = ImageDecoder.TryOpenAnimation(path)!;
            NextFrame(animation);
        });
        loadWorker.Start();
        loadWorker.Join();

        var renderThread = new Thread(() =>
        {
            try
            {
                second = NextFrame(animation!);
                animation!.Reset();
                NextFrame(animation);
                animation.Dispose();
            }
            catch (Exception e) { failure = e; }
        });
        renderThread.SetApartmentState(ApartmentState.STA);
        renderThread.Start();
        renderThread.Join();

        Assert.Null(failure);
        Assert.Equal([RedPixel, BluePixel, BluePixel, WhitePixel], second);
    }
}
