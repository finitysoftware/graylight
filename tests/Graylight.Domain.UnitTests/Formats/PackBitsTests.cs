using Graylight.Domain.Formats;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Formats;

public sealed class PackBitsTests
{
    static byte[] Unpack(byte[] packed, int length)
    {
        byte[] row = new byte[length];
        PackBits.Unpack(packed, row);
        return row;
    }

    [Fact]
    public void Unpack_LiteralPacket_CopiesItsBytes()
        => Assert.Equal([10, 20, 30], Unpack([2, 10, 20, 30], 3)); // a count of n means n + 1 bytes follow

    [Fact]
    public void Unpack_RepeatPacket_WritesTheByteThatManyTimes()
        => Assert.Equal([7, 7, 7, 7], Unpack([unchecked((byte)-3), 7], 4)); // −n means the byte n + 1 times

    [Fact]
    public void Unpack_MixedPackets_AreUnpackedOneAfterAnother()
        => Assert.Equal([1, 2, 9, 9, 9, 5], Unpack([1, 1, 2, unchecked((byte)-2), 9, 0, 5], 6));

    [Fact]
    public void Unpack_TheCountMinus128_IsSkipped()
        => Assert.Equal([4, 4], Unpack([0x80, unchecked((byte)-1), 4], 2));

    [Fact]
    public void Unpack_LongestPackets_FillAHundredAndTwentyEightBytesEach()
    {
        byte[] literals = Enumerable.Range(0, 128).Select(i => (byte)i).ToArray();

        Assert.Equal([.. literals, .. Enumerable.Repeat((byte)3, 128)],
                     Unpack([127, .. literals, unchecked((byte)-127), 3], 256));
    }

    [Fact]
    public void Unpack_WhatTheTestBuilderPacks_ComesBackUnchanged()
    {
        byte[] row = [5, 5, 5, 5, 1, 2, 3, 3, 3, 9, 9, 0, 0, 0, 0, 0, 0, 7];

        Assert.Equal(row, Unpack(PsdBuilder.Pack(row), row.Length));
    }

    [Fact]
    public void Unpack_DataThatEndsBeforeTheRowIsFull_Throws()
        => Assert.ThrowsAny<Exception>(() => Unpack([2, 10, 20, 30], 5));

    [Fact]
    public void Unpack_PacketThatOverrunsTheRow_Throws()
        => Assert.ThrowsAny<Exception>(() => Unpack([unchecked((byte)-9), 7], 4));
}
