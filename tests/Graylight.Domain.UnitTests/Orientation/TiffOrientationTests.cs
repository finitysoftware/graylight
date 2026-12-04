using Graylight.Domain.Orientation;
using Xunit;

namespace Graylight.Domain.UnitTests.Orientation;

public sealed class TiffOrientationTests
{
    // A TIFF of an 8-byte header and IFD0 right behind it, holding the given entries with their values inline; a
    // SHORT fills the first two bytes of the four-byte value field in either byte order.
    static byte[] BuildTiff(bool little, params (ushort Tag, ushort Type, uint Count, ushort Value)[] entries)
    {
        using var ms = new MemoryStream();

        void W16(ushort v)
        {
            if (little) { ms.WriteByte((byte)v); ms.WriteByte((byte)(v >> 8)); }
            else { ms.WriteByte((byte)(v >> 8)); ms.WriteByte((byte)v); }
        }
        void W32(uint v)
        {
            if (little)
            {
                ms.WriteByte((byte)v); ms.WriteByte((byte)(v >> 8));
                ms.WriteByte((byte)(v >> 16)); ms.WriteByte((byte)(v >> 24));
            }
            else
            {
                ms.WriteByte((byte)(v >> 24)); ms.WriteByte((byte)(v >> 16));
                ms.WriteByte((byte)(v >> 8)); ms.WriteByte((byte)v);
            }
        }

        byte order = little ? (byte)'I' : (byte)'M';
        ms.WriteByte(order); ms.WriteByte(order);
        W16(42);   // the TIFF magic number
        W32(8);    // the offset of IFD0

        W16((ushort)entries.Length);
        foreach (var (tag, type, count, value) in entries)
        {
            W16(tag);
            W16(type);
            W32(count);
            W16(value);
            W16(0);
        }
        W32(0); // no next IFD

        return ms.ToArray();
    }

    static int Read(byte[] tiff) => TiffOrientation.Read(new MemoryStream(tiff));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Read_OrientationSix_BothEndiannesses(bool little)
    {
        byte[] tiff = BuildTiff(little,
            (0x0100, 3, 1, 4000),      // ImageWidth, ahead of the tag
            (0x0112, 3, 1, 6),         // Orientation: rotate 90 CW
            (0x011A, 3, 1, 300));      // another tag behind it
        Assert.Equal(6, Read(tiff));
    }

    [Fact]
    public void Read_OrientationEight_BigEndian()
    {
        byte[] tiff = BuildTiff(little: false, (0x0112, 3, 1, 8));
        Assert.Equal(8, Read(tiff));
    }

    // Olympus and Panasonic keep the TIFF layout and put their own number where TIFF has 42.
    [Theory]
    [InlineData(true, (byte)'R', (byte)'O')]   // "IIRO": Olympus ORF
    [InlineData(true, (byte)'R', (byte)'S')]   // "IIRS": Olympus ORF
    [InlineData(false, (byte)'O', (byte)'R')]  // "MMOR": Olympus ORF, big-endian
    [InlineData(true, (byte)0x55, (byte)0)]    // Panasonic RW2 and Leica RWL
    public void Read_CameraFormatWithItsOwnMagicNumber_IsReadLikeATiff(bool little, byte third, byte fourth)
    {
        byte[] file = BuildTiff(little, (0x0112, 3, 1, 6));
        file[2] = third;
        file[3] = fourth;

        Assert.Equal(6, Read(file));
    }

    [Fact]
    public void Read_OrientationOne_Explicit()
    {
        byte[] tiff = BuildTiff(little: true, (0x0112, 3, 1, 1));
        Assert.Equal(1, Read(tiff));
    }

    [Fact]
    public void Read_MissingOrientationTag_ReturnsNormal()
    {
        byte[] tiff = BuildTiff(little: true, (0x0100, 3, 1, 4000));
        Assert.Equal(1, Read(tiff));
    }

    [Fact]
    public void Read_OutOfRangeValue_ReturnsNormal()
    {
        byte[] tiff = BuildTiff(little: true, (0x0112, 3, 1, 9));
        Assert.Equal(1, Read(tiff));
    }

    // Type 4 is LONG; the orientation has to be a SHORT, type 3.
    [Fact]
    public void Read_WrongFieldType_ReturnsNormal()
    {
        byte[] tiff = BuildTiff(little: true, (0x0112, 4, 1, 6));
        Assert.Equal(1, Read(tiff));
    }

    [Fact]
    public void Read_BadMagic_ReturnsNormal()
    {
        byte[] tiff = BuildTiff(little: true, (0x0112, 3, 1, 6));
        tiff[2] = 99; // in place of the 42
        Assert.Equal(1, Read(tiff));
    }

    [Fact]
    public void Read_NotATiff_ReturnsNormal()
    {
        Assert.Equal(1, Read(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0 })); // the start of a JPEG
    }

    [Fact]
    public void Read_TruncatedStream_ReturnsNormal()
    {
        byte[] tiff = BuildTiff(little: true, (0x0112, 3, 1, 6));
        Assert.Equal(1, Read(tiff[..10])); // the header is whole, the IFD is cut off
    }

    [Fact]
    public void Read_EmptyStream_ReturnsNormal()
    {
        Assert.Equal(1, Read(Array.Empty<byte>()));
    }

    [Fact]
    public void Read_NonSeekableStream_ReturnsNormal()
    {
        byte[] tiff = BuildTiff(little: true, (0x0112, 3, 1, 6));
        using var pipe = new System.IO.Pipes.AnonymousPipeServerStream(
            System.IO.Pipes.PipeDirection.Out);
        using var reader = new System.IO.Pipes.AnonymousPipeClientStream(
            System.IO.Pipes.PipeDirection.In, pipe.ClientSafePipeHandle);
        pipe.Write(tiff);
        pipe.Dispose();

        Assert.Equal(1, TiffOrientation.Read(reader));
    }
}
