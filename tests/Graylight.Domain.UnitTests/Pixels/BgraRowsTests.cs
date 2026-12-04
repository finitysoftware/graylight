using System.Runtime.InteropServices;
using Graylight.Domain.Pixels;
using Xunit;

namespace Graylight.Domain.UnitTests.Pixels;

public sealed class BgraRowsTests
{
    static readonly byte[] Pixels = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16]; // 2×2: rows 1..8, 9..16.

    static byte[] CopyInto(int pitch)
    {
        byte[] target = new byte[pitch * 2];
        Array.Fill(target, (byte)0xEE);
        GCHandle pin = GCHandle.Alloc(target, GCHandleType.Pinned);
        try
        {
            BgraRows.Copy(Pixels, 2, 2, pin.AddrOfPinnedObject(), (uint)pitch);
        }
        finally
        {
            pin.Free();
        }
        return target;
    }

    [Fact]
    public void Copy_PitchEqualToTheRowWidth_CopiesThePixelsAsTheyAre()
        => Assert.Equal(Pixels, CopyInto(pitch: 8));

    [Fact]
    public void Copy_WiderPitch_StartsEachRowAtThePitchAndLeavesThePaddingAlone()
    {
        byte[] target = CopyInto(pitch: 12);

        Assert.Equal(
            [1, 2, 3, 4, 5, 6, 7, 8, 0xEE, 0xEE, 0xEE, 0xEE,
             9, 10, 11, 12, 13, 14, 15, 16, 0xEE, 0xEE, 0xEE, 0xEE],
            target);
    }
}
