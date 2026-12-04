using System.Runtime.InteropServices;
using Graylight.Infrastructure.Decoding.Animations;
using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using Xunit;
using static Graylight.TestSupport.WebpSamples;

namespace Graylight.Infrastructure.UnitTests.Decoding;

// Runs the bundled libwebp against tiny lossless fixtures, which makes the expected pixels exact.
public sealed class WebpDecoderTests : IDisposable
{
    static readonly byte[] RedBgra = [0, 0, 255, 255];
    static readonly byte[] BlueBgra = [255, 0, 0, 255];

    static readonly byte[] StillBgra =
    [
        0, 0, 255, 255,   0, 255, 0, 255,
        255, 0, 0, 255,   30, 20, 10, 128,
    ];

    readonly List<string> _files = [];

    string TempWebp(string base64)
    {
        string path = Path.Combine(Path.GetTempPath(), $"webp-decode-{Guid.NewGuid():N}.webp");
        File.WriteAllBytes(path, Convert.FromBase64String(base64));
        _files.Add(path);
        return path;
    }

    public void Dispose()
    {
        foreach (string path in _files) File.Delete(path);
    }

    // The next 2×2 frame of an animation as tightly packed BGRA.
    static byte[] NextFrame(Animation animation)
    {
        const int size = 2 * 2 * 4;
        IntPtr memory = Marshal.AllocHGlobal(size);
        try
        {
            Assert.True(animation.TryCopyNextFrame(memory, 2 * 4));
            byte[] frame = new byte[size];
            Marshal.Copy(memory, frame, 0, size);
            return frame;
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    static byte[] Repeat(byte[] pixel, int count)
        => Enumerable.Repeat(pixel, count).SelectMany(p => p).ToArray();

    // Decodes into rows wider than the pixels, as the renderer provides them.
    static byte[] Decode(string path, out int width, out int height)
    {
        using var target = new PixelDestination(rowPadding: 8);
        WebpDecoder.DecodeToBgraDestination(path, target.Provide, out width, out height);
        return target.Pixels();
    }

    [Fact]
    public void BundledLibwebp_Loads()
    {
        Assert.True(WebpDecoder.IsAvailable);
    }

    [Fact]
    public void Decode_StillImage_ReturnsStraightAlphaBgraPixels()
    {
        byte[] pixels = Decode(TempWebp(Still), out int width, out int height);

        Assert.Equal(2, width);
        Assert.Equal(2, height);
        Assert.Equal(StillBgra, pixels);
    }

    [Fact]
    public void Decode_AnimatedFile_ReturnsFirstFrame()
    {
        byte[] pixels = Decode(TempWebp(Animated), out int width, out int height);

        Assert.Equal(2, width);
        Assert.Equal(2, height);
        Assert.Equal(Repeat(RedBgra, 4), pixels);
    }

    [Fact]
    public void DecodeSquareBgra_NonSquareImage_ReturnsSquareOfRequestedSize()
    {
        byte[] pixels = WebpDecoder.DecodeSquareBgra(TempWebp(Wide), 3);

        Assert.Equal(Repeat([120, 80, 40, 255], 3 * 3), pixels);
    }

    [Fact]
    public void TryOpenAnimation_StillImage_ReturnsNull()
        => Assert.Null(WebpDecoder.TryOpenAnimation(TempWebp(Still)));

    [Fact]
    public void TryOpenAnimation_AnimatedFile_DeliversFramesWithCumulativeEndTimes()
    {
        using Animation? animation = WebpDecoder.TryOpenAnimation(TempWebp(Animated));

        Assert.NotNull(animation);
        Assert.Equal(2, animation.Width);
        Assert.Equal(2, animation.Height);
        Assert.Equal(2, animation.FrameCount);
        Assert.Equal(0, animation.CurrentFrameEndMs);

        Assert.Equal(Repeat(RedBgra, 4), NextFrame(animation));
        Assert.Equal(50, animation.CurrentFrameEndMs);
        Assert.True(animation.HasMoreFrames);

        Assert.Equal(Repeat(BlueBgra, 4), NextFrame(animation));
        Assert.Equal(120, animation.CurrentFrameEndMs);
        Assert.False(animation.HasMoreFrames);
    }

    [Fact]
    public void Reset_AfterTheLastFrame_RestartsFromTheFirstFrame()
    {
        using Animation? animation = WebpDecoder.TryOpenAnimation(TempWebp(Animated));
        Assert.NotNull(animation);
        NextFrame(animation);
        NextFrame(animation);

        animation.Reset();

        Assert.Equal(0, animation.CurrentFrameEndMs);
        Assert.True(animation.HasMoreFrames);
        Assert.Equal(Repeat(RedBgra, 4), NextFrame(animation));
        Assert.Equal(50, animation.CurrentFrameEndMs);
    }

    [Fact]
    public void ZeroDurationFrames_LastOneHundredMillisecondsEach()
    {
        using Animation? animation =
            WebpDecoder.TryOpenAnimation(TempWebp(AnimatedZeroDurations));
        Assert.NotNull(animation);

        NextFrame(animation);
        Assert.Equal(100, animation.CurrentFrameEndMs);

        NextFrame(animation);
        Assert.Equal(200, animation.CurrentFrameEndMs);
    }

    [Fact]
    public void ImageDecoder_DecodesWebpThumbnails()
    {
        byte[] pixels = ImageDecoder.DecodeSquareBgra(TempWebp(Wide), 3);

        Assert.Equal(Repeat([120, 80, 40, 255], 3 * 3), pixels);
    }

    static readonly byte[] Garbage = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];

    string TempBytes(byte[] bytes)
    {
        string path = Path.Combine(Path.GetTempPath(), $"webp-decode-{Guid.NewGuid():N}.webp");
        File.WriteAllBytes(path, bytes);
        _files.Add(path);
        return path;
    }

    // A valid header followed by a pixel stream that is cut off.
    static byte[] Truncated(string base64)
    {
        byte[] full = Convert.FromBase64String(base64);
        return full[..(full.Length - 12)];
    }

    [Fact]
    public void DecodeToBgraDestination_NotAWebp_ThrowsWithoutAskingForADestination()
        => Assert.Throws<InvalidOperationException>(
            () => WebpDecoder.DecodeToBgraDestination(TempBytes(Garbage),
                (_, _) => throw new NotSupportedException("no destination expected"),
                out _, out _));

    [Fact]
    public void TryOpen_EmptyOrDamagedData_ReturnsNull()
    {
        Assert.Null(WebpFrames.TryOpen([]));
        Assert.Null(WebpFrames.TryOpen(Garbage));
    }

    [Fact]
    public void Decode_TruncatedStill_Throws()
        => Assert.Throws<InvalidOperationException>(() => Decode(TempBytes(Truncated(Still)), out _, out _));

    [Fact]
    public void ImageDecoder_DecodesWebpFiles()
    {
        using var target = new PixelDestination();

        ImageDecoder.DecodeToBgraDestination(TempWebp(Still), target.Provide, out int width, out int height);

        Assert.Equal(2, width);
        Assert.Equal(2, height);
        Assert.Equal(StillBgra, target.Pixels());
    }

    [Fact]
    public void IsAnimatedWebpFile_TellsAnimationsFromStills()
    {
        Assert.True(WebpDecoder.IsAnimatedWebpFile(TempWebp(Animated)));
        Assert.False(WebpDecoder.IsAnimatedWebpFile(TempWebp(Still)));
    }

    [Fact]
    public void IsAnimatedWebpFile_MissingOrTruncatedFile_IsFalseWithoutThrowing()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"does-not-exist-{Guid.NewGuid():N}.webp");

        Assert.False(WebpDecoder.IsAnimatedWebpFile(missing));
        Assert.False(WebpDecoder.IsAnimatedWebpFile(TempBytes("RIFF"u8.ToArray())));
    }

    [Fact]
    public void TryOpenAnimation_FileThatIsNotAWebp_ReturnsNull()
    {
        string path = Path.Combine(Path.GetTempPath(), $"webp-decode-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, Convert.FromBase64String(Animated));
        _files.Add(path);

        Assert.Null(WebpDecoder.TryOpenAnimation(path));
        Assert.False(WebpDecoder.IsAnimatedWebpFile(path));
    }

    [Fact]
    public void TryCopyNextFrame_PastTheLastFrame_ReturnsFalse()
    {
        using Animation? animation = WebpDecoder.TryOpenAnimation(TempWebp(Animated));
        Assert.NotNull(animation);
        NextFrame(animation);
        NextFrame(animation);

        IntPtr memory = Marshal.AllocHGlobal(16);
        try
        {
            Assert.False(animation.TryCopyNextFrame(memory, 8));
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    [Fact]
    public void TryCopyNextFrame_WiderRowPitch_WritesRowsAtThatPitch()
    {
        using Animation? animation = WebpDecoder.TryOpenAnimation(TempWebp(Animated));
        Assert.NotNull(animation);
        const int pitch = 16;
        IntPtr memory = Marshal.AllocHGlobal(pitch * 2);
        try
        {
            Assert.True(animation.TryCopyNextFrame(memory, pitch));

            byte[] rows = new byte[pitch * 2];
            Marshal.Copy(memory, rows, 0, rows.Length);
            Assert.Equal(Repeat(RedBgra, 2), rows[..8]);
            Assert.Equal(Repeat(RedBgra, 2), rows[pitch..(pitch + 8)]);
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    [Fact]
    public void Animation_AfterDispose_RejectsFurtherUse()
    {
        Animation? animation = WebpDecoder.TryOpenAnimation(TempWebp(Animated));
        Assert.NotNull(animation);

        animation.Dispose();
        animation.Dispose(); // a second dispose is harmless

        Assert.Throws<ObjectDisposedException>(() => animation.Reset());
        Assert.Throws<ObjectDisposedException>(() => animation.TryCopyNextFrame(IntPtr.Zero, 8));
    }
}
