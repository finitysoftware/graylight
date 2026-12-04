using System.Text;
using Graylight.Domain.Formats;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Formats;

public sealed class WebpContainerTests
{
    // The start of a WebP file: "RIFF", a size, "WEBP", the first chunk's fourCC and the VP8X flags byte at offset
    // 20. Both size fields stay zero; WebpContainer does not read them.
    static byte[] Riff(string firstChunk, byte vp8xFlags = 0, int length = 32)
    {
        var data = new byte[length];
        "RIFF"u8.CopyTo(data);
        "WEBP"u8.CopyTo(data.AsSpan(8));
        Encoding.ASCII.GetBytes(firstChunk).CopyTo(data, 12);
        if (length > 20) data[20] = vp8xFlags;
        return data;
    }

    const byte AnimationFlag = 0x02;
    const byte AlphaFlag = 0x10;
    const byte ExifFlag = 0x08;

    static readonly byte[] Still = Convert.FromBase64String(WebpSamples.Still);

    [Theory]
    [InlineData(5)] // an odd length, which the file pads
    [InlineData(6)]
    public void Profile_WebpThatCarriesOne_IsReturnedWhole(int length)
    {
        byte[] profile = Enumerable.Range(1, length).Select(i => (byte)i).ToArray();

        Assert.Equal(profile, WebpContainer.Profile(WebpSamples.WithProfile(Still, 2, 2, profile)));
    }

    [Fact]
    public void Profile_WebpWithoutOne_IsNull()
    {
        Assert.Null(WebpContainer.Profile(Still));
        Assert.Null(WebpContainer.Profile(Convert.FromBase64String(WebpSamples.Animated)));
    }

    [Fact]
    public void Profile_BytesThatAreNoWebpOrAreCutOff_IsNullWithoutThrowing()
    {
        byte[] whole = WebpSamples.WithProfile(Still, 2, 2, [1, 2, 3, 4, 5, 6]);
        int profileEnd = whole.AsSpan().IndexOf("ICCP"u8) + 8 + 6;

        Assert.Null(WebpContainer.Profile([]));
        Assert.Null(WebpContainer.Profile([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16]));
        for (int length = 0; length < profileEnd; length++) Assert.Null(WebpContainer.Profile(whole.AsSpan(0, length)));
        Assert.NotNull(WebpContainer.Profile(whole.AsSpan(0, profileEnd)));
    }

    [Fact]
    public void IsAnimated_Vp8xWithAnimationFlag_True()
        => Assert.True(WebpContainer.IsAnimated(Riff("VP8X", AnimationFlag)));

    [Fact]
    public void IsAnimated_AnimationFlagAmongOtherFeatures_True()
        => Assert.True(WebpContainer.IsAnimated(
            Riff("VP8X", (byte)(AnimationFlag | AlphaFlag | ExifFlag))));

    [Fact]
    public void IsAnimated_Vp8xWithoutAnimationFlag_False()
        => Assert.False(WebpContainer.IsAnimated(Riff("VP8X", (byte)(AlphaFlag | ExifFlag))));

    // The byte where VP8X keeps its flags means nothing in a lossy or lossless first chunk.
    [Fact]
    public void IsAnimated_StillImageChunks_False()
    {
        Assert.False(WebpContainer.IsAnimated(Riff("VP8 ", AnimationFlag)));
        Assert.False(WebpContainer.IsAnimated(Riff("VP8L", AnimationFlag)));
    }

    [Fact]
    public void IsAnimated_NonWebpData_False()
    {
        Assert.False(WebpContainer.IsAnimated(new byte[32]));
        var wave = Riff("VP8X", AnimationFlag);
        "WAVE"u8.CopyTo(wave.AsSpan(8));
        Assert.False(WebpContainer.IsAnimated(wave));
    }

    // 20 bytes end just before the flags byte.
    [Fact]
    public void IsAnimated_TruncatedBeforeFlagsByte_False()
        => Assert.False(WebpContainer.IsAnimated(
            Riff("VP8X", AnimationFlag).AsSpan(0, WebpContainer.SniffLength - 1)));

    [Fact]
    public void IsAnimated_ExactSniffLength_Suffices()
        => Assert.True(WebpContainer.IsAnimated(
            Riff("VP8X", AnimationFlag).AsSpan(0, WebpContainer.SniffLength)));
}
