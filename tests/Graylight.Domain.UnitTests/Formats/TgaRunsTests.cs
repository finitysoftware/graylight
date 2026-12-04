using Graylight.Domain.Formats;
using Xunit;

namespace Graylight.Domain.UnitTests.Formats;

public sealed class TgaRunsTests
{
    static byte[] Unpack(int bytesPerPixel, int pixels, params byte[] packed)
    {
        byte[] unpacked = new byte[pixels * bytesPerPixel];
        TgaRuns.Unpack(packed, bytesPerPixel, unpacked);
        return unpacked;
    }

    // A packet with its top bit set holds one pixel and says how often it repeats, less one.
    [Fact]
    public void Unpack_RunPacket_RepeatsItsPixel()
    {
        Assert.Equal([1, 2, 3, 1, 2, 3, 1, 2, 3], Unpack(3, 3, 0x82, 1, 2, 3));
    }

    [Fact]
    public void Unpack_RunPacketOfWidePixels_IsFollowedByTheNextPacket()
    {
        Assert.Equal([1, 2, 1, 2, 3, 4], Unpack(2, 3, 0x81, 1, 2, 0x80, 3, 4));
    }

    // A packet without it holds that many pixels, less one, as they are.
    [Fact]
    public void Unpack_RawPacket_CopiesItsPixels()
    {
        Assert.Equal([1, 2, 3, 4, 5, 6], Unpack(2, 3, 0x02, 1, 2, 3, 4, 5, 6));
    }

    [Fact]
    public void Unpack_PacketsOfBothKinds_FollowOneAnother()
    {
        Assert.Equal([9, 9, 9, 1, 2, 7, 7], Unpack(1, 7, 0x82, 9, 0x01, 1, 2, 0x81, 7));
    }

    [Fact]
    public void Unpack_DataThatEndsBeforeThePictureIsFull_Throws()
    {
        Assert.ThrowsAny<Exception>(() => Unpack(1, 5, 0x81, 9));
    }
}
