using System.Runtime.InteropServices;
using Graylight.Domain.Orientation;
using Xunit;

namespace Graylight.Domain.UnitTests.Orientation;

public sealed class PixelOrientationTests
{
    const uint A = 0xFF0000AA, B = 0xFF0000BB, C = 0xFF0000CC,
               D = 0xFF0000DD, E = 0xFF0000EE, F = 0xFF0000FF;

    static byte[] ToBytes(uint[] pixels)
    {
        byte[] bytes = new byte[pixels.Length * 4];
        Buffer.BlockCopy(pixels, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    static uint[] ToPixels(byte[] bytes)
    {
        uint[] pixels = new uint[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, pixels, 0, bytes.Length);
        return pixels;
    }

    static uint[] Apply(uint[] src, ref int width, ref int height, int orientation)
    {
        byte[] turned = PixelOrientation.Apply(ToBytes(src), width, height, orientation);
        (width, height) = PixelOrientation.TurnedSize(width, height, orientation);
        return ToPixels(turned);
    }

    [Theory]
    [InlineData(1, 3, 2)]
    [InlineData(2, 3, 2)]
    [InlineData(3, 3, 2)]
    [InlineData(4, 3, 2)]
    [InlineData(5, 2, 3)]
    [InlineData(6, 2, 3)]
    [InlineData(7, 2, 3)]
    [InlineData(8, 2, 3)]
    public void TurnedSize_SwapsWidthAndHeightForTheQuarterTurns(int orientation, int width, int height)
    {
        Assert.Equal((width, height), PixelOrientation.TurnedSize(3, 2, orientation));
    }

    // A 3×2 picture turned clockwise is  D A / E B / F C. Only its last two rows are asked for, into rows one pixel
    // wider than the picture, so the first row and the padding stay untouched.
    [Fact]
    public void WriteRows_SomeRowsIntoWiderRows_WritesThoseRowsAndNothingElse()
    {
        byte[] source = ToBytes([A, B, C, D, E, F]);
        const uint Untouched = 0x11111111;
        uint[] destination = Enumerable.Repeat(Untouched, 3 * 3).ToArray();
        GCHandle pinned = GCHandle.Alloc(destination, GCHandleType.Pinned);
        try
        {
            PixelOrientation.WriteRows(source, 3, 2, orientation: 6, firstRow: 1, rowCount: 2,
                                       pinned.AddrOfPinnedObject(), rowPitch: 12);
        }
        finally
        {
            pinned.Free();
        }

        Assert.Equal([Untouched, Untouched, Untouched, E, B, Untouched, F, C, Untouched], destination);
    }

    static readonly uint[] Square = { A, B, C, D }; // A B over C D.

    public static TheoryData<int, uint[]> SquareCases => new()
    {
        { 1, new[] { A, B, C, D } }, // identity
        { 2, new[] { B, A, D, C } }, // mirror horizontal
        { 3, new[] { D, C, B, A } }, // rotate 180
        { 4, new[] { C, D, A, B } }, // mirror vertical
        { 5, new[] { A, C, B, D } }, // transpose
        { 6, new[] { C, A, D, B } }, // rotate 90 CW: the left column, read upward, becomes the top row
        { 7, new[] { D, B, C, A } }, // transverse: transpose, then rotate 180
        { 8, new[] { B, D, A, C } }, // rotate 90 CCW: the right column, read downward, becomes the top row
    };

    [Theory]
    [MemberData(nameof(SquareCases))]
    public void Apply_TwoByTwo_MatchesHandComputedResult(int orientation, uint[] expected)
    {
        int w = 2, h = 2;
        uint[] result = Apply(Square, ref w, ref h, orientation);

        Assert.Equal(2, w);
        Assert.Equal(2, h);
        Assert.Equal(expected, result);
    }

    // A B        rot 90 CW:   E C A      rot 90 CCW:  B D F
    // C D   →                 F D B                    A C E
    // E F
    [Fact]
    public void Apply_Rotate90Cw_SwapsDimensions_2x3()
    {
        int w = 2, h = 3;
        uint[] result = Apply(new[] { A, B, C, D, E, F }, ref w, ref h, 6);

        Assert.Equal(3, w);
        Assert.Equal(2, h);
        Assert.Equal(new[] { E, C, A, F, D, B }, result);
    }

    [Fact]
    public void Apply_Rotate90Ccw_SwapsDimensions_2x3()
    {
        int w = 2, h = 3;
        uint[] result = Apply(new[] { A, B, C, D, E, F }, ref w, ref h, 8);

        Assert.Equal(3, w);
        Assert.Equal(2, h);
        Assert.Equal(new[] { B, D, F, A, C, E }, result);
    }

    [Fact]
    public void Apply_Rotate180_KeepsDimensions_2x3()
    {
        int w = 2, h = 3;
        uint[] result = Apply(new[] { A, B, C, D, E, F }, ref w, ref h, 3);

        Assert.Equal(2, w);
        Assert.Equal(3, h);
        Assert.Equal(new[] { F, E, D, C, B, A }, result);
    }

    [Fact]
    public void Apply_CwThenCcw_IsIdentity()
    {
        int w = 2, h = 3;
        uint[] src = { A, B, C, D, E, F };
        uint[] rotated = Apply(src, ref w, ref h, 6);
        uint[] restored = Apply(rotated, ref w, ref h, 8);

        Assert.Equal(2, w);
        Assert.Equal(3, h);
        Assert.Equal(src, restored);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(-3)]
    public void Apply_IdentityOrInvalidOrientation_ReturnsSameArray(int orientation)
    {
        byte[] input = ToBytes(Square);

        Assert.Same(input, PixelOrientation.Apply(input, 2, 2, orientation));
    }

    [Fact]
    public void Apply_SinglePixel_AllOrientations_Unchanged()
    {
        for (int orientation = 1; orientation <= 8; orientation++)
        {
            int w = 1, h = 1;
            uint[] result = Apply(new[] { A }, ref w, ref h, orientation);
            Assert.Equal(1, w);
            Assert.Equal(1, h);
            Assert.Equal(new[] { A }, result);
        }
    }
}
