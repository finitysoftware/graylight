using Graylight.Domain.Formats;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Formats;

public sealed class ApngContainerTests
{
    const uint Red = 0xFFFF0000, Green = 0xFF00FF00, Blue = 0xFF0000FF, HalfWhite = 0x80FFFFFF;

    static uint[] Pixels(int count) => new uint[count];

    // 4 × 2: a first frame that fills the canvas, then one of two pixels in its lower row.
    static byte[] TwoFrames(int dataChunksOfTheSecond = 1) => new ApngBuilder(4, 2)
        .Frame(0, 0, 4, 2, [Red, Red, Red, Red, Blue, Blue, Blue, Blue], delay: 5)
        .Frame(1, 1, 2, 1, [Green, HalfWhite], delay: 7, dataChunks: dataChunksOfTheSecond)
        .Build();

    static bool IsAnimated(byte[] file) => ApngContainer.IsAnimated(new MemoryStream(file));

    [Fact]
    public void Read_AnimatedPng_ReportsTheCanvasAndEachFramesRectangleDelayDisposalAndBlend()
    {
        byte[] file = new ApngBuilder(300, 200)
            .Picture(Pixels(300 * 200))
            .Frame(0, 0, 4, 2, Pixels(8), delay: 5, delayPer: 100, disposal: 0, blend: 0)
            .Frame(1, 1, 2, 1, Pixels(2), delay: 3, delayPer: 25, disposal: 1, blend: 1)
            .Frame(2, 0, 1, 2, Pixels(2), delay: 0, delayPer: 100, disposal: 2, blend: 1)
            .Build();

        ApngLayout? png = ApngContainer.Read(file);

        Assert.NotNull(png);
        Assert.Equal((300, 200), (png.Width, png.Height));
        Assert.Equal(
            [
                new CanvasFrame(0, 0, 4, 2, DelayMs: 50, FrameDisposal.Keep, FrameBlend.Replace),
                new CanvasFrame(1, 1, 2, 1, DelayMs: 120, FrameDisposal.RestoreBackground, FrameBlend.Over),
                new CanvasFrame(2, 0, 1, 2, DelayMs: 0, FrameDisposal.RestorePrevious, FrameBlend.Over),
            ],
            png.Frames.Select(frame => frame.Placement));
    }

    // A delay names its own unit, and the spec says a unit of zero stands for hundredths of a second.
    [Fact]
    public void Read_DelayWithNoUnit_IsInHundredthsOfASecond()
    {
        byte[] file = new ApngBuilder(1, 1)
            .Frame(0, 0, 1, 1, [Red], delay: 4, delayPer: 0)
            .Build();

        Assert.Equal(40, ApngContainer.Read(file)!.Frames[0].Placement.DelayMs);
    }

    [Fact]
    public void Read_StillPng_HasNoFrames()
    {
        Assert.Empty(ApngContainer.Read(ApngBuilder.Still(2, 1, [Red, Blue]))!.Frames);
    }

    // An fcTL chunk is 26 bytes; a damaged file can hold a shorter one.
    [Fact]
    public void Read_FrameAnnouncedByAChunkThatIsTooShort_KeepsTheFramesBeforeIt()
    {
        byte[] file = TwoFrames();
        int first = file.AsSpan().IndexOf("fcTL"u8);
        int second = first + 4 + file.AsSpan(first + 4).IndexOf("fcTL"u8);
        file[second - 1] = 10; // the chunk's length, which stands ahead of its name

        ApngLayout? png = ApngContainer.Read(file);

        Assert.Single(png!.Frames);
    }

    // An fdAT chunk's pixels lie behind a four-byte sequence number; a damaged file can hold a shorter chunk.
    [Fact]
    public void Read_FramePixelsInAChunkTooShortForTheirSequenceNumber_KeepTheFramesBeforeThem()
    {
        byte[] file = TwoFrames();
        file[file.AsSpan().IndexOf("fdAT"u8) - 1] = 2; // the chunk's length, which stands ahead of its name

        ApngLayout? png = ApngContainer.Read(file);

        Assert.Single(png!.Frames);
    }

    // The file ends with the twelve-byte IEND chunk, so twenty bytes from the end is inside the second frame's pixels.
    [Fact]
    public void Read_FileCutOffInsideAFrame_KeepsTheFramesBeforeIt()
    {
        byte[] file = TwoFrames();

        ApngLayout? png = ApngContainer.Read(file.AsSpan(0, file.Length - 20));

        Assert.Single(png!.Frames);
    }

    [Fact]
    public void Read_NotAPng_ReturnsNull()
    {
        Assert.Null(ApngContainer.Read([]));
        Assert.Null(ApngContainer.Read([1, 2, 3, 4]));
        Assert.Null(ApngContainer.Read(new GifBuilder(1, 1).Frame(0, 0, 1, 1, [0]).Build()));
        Assert.Null(ApngContainer.Read(TwoFrames().AsSpan(0, 20))); // cut off inside the header
    }

    [Fact]
    public void IsAnimated_PngThatAnnouncesSeveralFrames_IsTrue()
    {
        Assert.True(IsAnimated(TwoFrames()));
        Assert.True(IsAnimated(new ApngBuilder(1, 1).Picture([Red]).Frame(0, 0, 1, 1, [Red]).Frame(0, 0, 1, 1, [Blue]).Build()));
    }

    [Fact]
    public void IsAnimated_StillOrSingleFramePng_IsFalse()
    {
        Assert.False(IsAnimated(ApngBuilder.Still(2, 1, [Red, Blue])));
        Assert.False(IsAnimated(new ApngBuilder(1, 1).Frame(0, 0, 1, 1, [Red]).Build()));
    }

    // Every PNG listed or prefetched is asked this, so it must stop at the first IDAT: the signature, IHDR, and the
    // eight bytes that start the IDAT chunk.
    [Fact]
    public void IsAnimated_StillPng_ReadsNoFurtherThanTheStartOfThePicture()
    {
        var file = new MemoryStream(ApngBuilder.Still(64, 64, Pixels(64 * 64)));

        ApngContainer.IsAnimated(file);

        Assert.Equal(8 + 25 + 8, file.Position);
    }

    [Fact]
    public void IsAnimated_NotAPng_IsFalse()
    {
        Assert.False(IsAnimated([]));
        Assert.False(IsAnimated([1, 2, 3, 4]));
        Assert.False(IsAnimated(new GifBuilder(1, 1).Frame(0, 0, 1, 1, [0]).Frame(0, 0, 1, 1, [1]).Build()));

        byte[] wrongSignature = TwoFrames();
        wrongSignature[0] = 0;
        Assert.False(IsAnimated(wrongSignature));
    }

    [Fact]
    public void FramePng_OfAFrame_IsTheStillPngOfThatFrameAlone()
    {
        byte[] file = TwoFrames();
        ApngLayout png = ApngContainer.Read(file)!;

        Assert.Equal(ApngBuilder.Still(4, 2, [Red, Red, Red, Red, Blue, Blue, Blue, Blue]),
                     ApngContainer.FramePng(file, png.Frames[0]));
        Assert.Equal(ApngBuilder.Still(2, 1, [Green, HalfWhite]), ApngContainer.FramePng(file, png.Frames[1]));
    }

    [Fact]
    public void FramePng_FrameWhosePixelsAreSpreadOverSeveralChunks_HoldsAllOfThem()
    {
        byte[] file = TwoFrames(dataChunksOfTheSecond: 3);
        byte[] whole = ApngBuilder.Chunks(ApngBuilder.Still(2, 1, [Green, HalfWhite])).Single(c => c.Type == "IDAT").Data;

        ApngLayout png = ApngContainer.Read(file)!;
        var chunks = ApngBuilder.Chunks(ApngContainer.FramePng(file, png.Frames[1]));

        Assert.Equal(2, png.Frames.Count);
        Assert.Equal(["IHDR", "IDAT", "IDAT", "IDAT", "IEND"], chunks.Select(c => c.Type));
        Assert.Equal(whole, chunks.Where(c => c.Type == "IDAT").SelectMany(c => c.Data));
    }

    // A frame's pixels can be indices into the file's palette, so the palette and its transparency go with them.
    [Fact]
    public void FramePng_OfAPaletteFile_BringsThePaletteAlong()
    {
        uint[] palette = [Red, HalfWhite];
        byte[] file = new ApngBuilder(2, 1, palette)
            .Frame(0, 0, 2, 1, [0, 1])
            .Frame(1, 0, 1, 1, [0])
            .Build();

        Assert.Equal(ApngBuilder.Still(1, 1, [0], palette),
                     ApngContainer.FramePng(file, ApngContainer.Read(file)!.Frames[1]));
    }
}
