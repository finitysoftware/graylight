using Graylight.Domain.Formats;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Formats;

public sealed class GifContainerTests
{
    static byte[] Pixels(int count) => new byte[count];

    [Fact]
    public void Read_AnimatedGif_ReportsTheCanvasAndEachFramesRectangleDelayAndDisposal()
    {
        byte[] file = new GifBuilder(300, 200)
            .Frame(0, 0, 4, 2, Pixels(8), delay: 5, disposal: 1)
            .Frame(1, 1, 2, 1, Pixels(2), delay: 12, disposal: 2)
            .Frame(2, 0, 1, 2, Pixels(2), delay: 0, disposal: 3)
            .Build();

        GifLayout? gif = GifContainer.Read(file);

        Assert.NotNull(gif);
        Assert.Equal((300, 200), (gif.Width, gif.Height));
        Assert.Equal(
            [
                new CanvasFrame(0, 0, 4, 2, DelayMs: 50, FrameDisposal.Keep),
                new CanvasFrame(1, 1, 2, 1, DelayMs: 120, FrameDisposal.RestoreBackground),
                new CanvasFrame(2, 0, 1, 2, DelayMs: 0, FrameDisposal.RestorePrevious),
            ],
            gif.Frames);
    }

    [Fact]
    public void Read_StillGif_HasOneFrame()
    {
        GifLayout? gif = GifContainer.Read(new GifBuilder(4, 2).Frame(0, 0, 4, 2, Pixels(8)).Build());

        Assert.Single(gif!.Frames);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)] // not defined by the format
    public void Read_DisposalThatAsksForNothing_KeepsTheFrame(int disposal)
    {
        GifLayout? gif = GifContainer.Read(new GifBuilder(2, 1).Frame(0, 0, 2, 1, Pixels(2), disposal: disposal).Build());

        Assert.Equal(FrameDisposal.Keep, gif!.Frames[0].Disposal);
    }

    [Fact]
    public void Read_ExtensionsBetweenTheFrames_ArePassedOver()
    {
        byte[] file = new GifBuilder(2, 1)
            .Loop()
            .Comment(new string('x', 600)) // longer than one sub-block holds
            .Frame(0, 0, 2, 1, Pixels(2), delay: 3)
            .Comment("between")
            .Frame(0, 0, 2, 1, Pixels(2), delay: 4)
            .Build();

        GifLayout? gif = GifContainer.Read(file);

        Assert.Equal([30, 40], gif!.Frames.Select(frame => frame.DelayMs));
    }

    [Fact]
    public void Read_FrameWithColoursOfItsOwn_IsReadLikeAnyOther()
    {
        byte[] file = new GifBuilder(2, 1)
            .Frame(0, 0, 2, 1, Pixels(2), delay: 3, ownColours: true)
            .Frame(1, 0, 1, 1, Pixels(1), delay: 4)
            .Build();

        GifLayout? gif = GifContainer.Read(file);

        Assert.Equal([new CanvasFrame(0, 0, 2, 1, 30, FrameDisposal.Keep), new CanvasFrame(1, 0, 1, 1, 40, FrameDisposal.Keep)],
                     gif!.Frames);
    }

    [Fact]
    public void Read_FileCutOffInsideAFrame_KeepsTheFramesBeforeIt()
    {
        byte[] file = new GifBuilder(4, 2)
            .Frame(0, 0, 4, 2, Pixels(8), delay: 5)
            .Frame(0, 0, 4, 2, Pixels(8), delay: 6)
            .Build();

        GifLayout? gif = GifContainer.Read(file.AsSpan(0, file.Length - 4));

        Assert.Equal([50], gif!.Frames.Select(frame => frame.DelayMs));
    }

    [Fact]
    public void Read_NotAGif_ReturnsNull()
    {
        Assert.Null(GifContainer.Read([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, 0, 0]));
        Assert.Null(GifContainer.Read([]));
        Assert.Null(GifContainer.Read("GIF89a"u8)); // the header and nothing behind it
    }
}
