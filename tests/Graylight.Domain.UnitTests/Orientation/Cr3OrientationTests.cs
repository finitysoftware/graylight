using System.Buffers.Binary;
using System.Text;
using Graylight.Domain.Orientation;
using Xunit;

namespace Graylight.Domain.UnitTests.Orientation;

public sealed class Cr3OrientationTests
{
    static readonly byte[] CanonUuid = Convert.FromHexString("85C0B687820F11E08111F4CE462B6A48"); // Canon's metadata box.
    static readonly byte[] OtherUuid = Convert.FromHexString("BE7ACFCB97A942E89C71999491E3AFAC");

    // A box: its length including these eight bytes, its four-letter type, and what it holds.
    static byte[] Box(string type, params byte[][] content)
    {
        byte[] payload = content.SelectMany(part => part).ToArray();
        byte[] box = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        payload.CopyTo(box, 8);
        return box;
    }

    // A little-endian TIFF whose IFD0 holds only the orientation.
    static byte[] Tiff(byte orientation) =>
    [
        (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0,
        1, 0,
        0x12, 0x01, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0,
        0, 0, 0, 0,
    ];

    static byte[] File(params byte[][] boxes) => boxes.SelectMany(box => box).ToArray();

    static readonly byte[] FileType = Box("ftyp", Encoding.ASCII.GetBytes("crx \0\0\0\u0001crx isom"));

    static int Read(byte[] file) => Cr3Orientation.Read(new MemoryStream(file));

    [Fact]
    public void Read_OrientationInCanonsMetadataBox_IsReturned()
    {
        byte[] file = File(
            FileType,
            Box("moov",
                Box("uuid", CanonUuid,
                    Box("CNCV", new byte[30]),
                    Box("CMT1", Tiff(8)),
                    Box("CMT2", Tiff(3))),      // the EXIF block: its number must not be taken
                Box("mvhd", new byte[100])),
            Box("mdat", new byte[64]));

        Assert.Equal(8, Read(file));
    }

    [Fact]
    public void Read_AnotherUuidBoxAheadOfCanons_IsPassedOver()
    {
        byte[] file = File(
            FileType,
            Box("moov",
                Box("uuid", OtherUuid, Box("CMT1", Tiff(3))),
                Box("uuid", CanonUuid, Box("CMT1", Tiff(6)))));

        Assert.Equal(6, Read(file));
    }

    [Fact]
    public void Read_FileWithoutCanonsBox_ReturnsNormal()
    {
        byte[] file = File(FileType, Box("moov", Box("mvhd", new byte[100])), Box("mdat", new byte[64]));

        Assert.Equal(1, Read(file));
    }

    [Fact]
    public void Read_CanonsBoxOutsideTheMovieBox_IsNotLookedAt()
    {
        byte[] file = File(FileType, Box("uuid", CanonUuid, Box("CMT1", Tiff(6))), Box("moov"));

        Assert.Equal(1, Read(file));
    }

    [Fact]
    public void Read_NotABoxFile_ReturnsNormal()
    {
        Assert.Equal(1, Read(Tiff(6)));
        Assert.Equal(1, Read([]));
    }

    [Fact]
    public void Read_BoxThatClaimsMoreThanTheFileHolds_ReturnsNormal()
    {
        byte[] file = File(FileType, Box("moov", Box("uuid", CanonUuid, Box("CMT1", Tiff(6)))));

        Assert.Equal(1, Read(file[..^10]));
    }

    // The metadata block is read into memory whole, so a length it cannot have would be that much memory asked for.
    [Fact]
    public void Read_BlockThatClaimsMoreThanTheBoxAroundItHolds_AsksForNoMemoryForIt()
    {
        byte[] file = File(FileType, Box("moov", Box("uuid", CanonUuid, Box("CMT1", Tiff(6)))));
        int block = file.AsSpan().IndexOf("CMT1"u8) - 4;
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(block), 0x4000_0000); // a gigabyte where there are 34 bytes

        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(1, Read(file));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1 << 20);
    }

    [Fact]
    public void Read_BoxWithALengthOfZero_EndsTheSearch()
    {
        byte[] file = File(FileType, Box("free"), Box("moov", Box("uuid", CanonUuid, Box("CMT1", Tiff(6)))));
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(FileType.Length), 0); // a walk over it would never advance

        Assert.Equal(1, Read(file));
    }

    [Fact]
    public void Read_NonSeekableStream_ReturnsNormal()
    {
        using var pipe = new System.IO.Pipes.AnonymousPipeServerStream(System.IO.Pipes.PipeDirection.Out);

        Assert.Equal(1, Cr3Orientation.Read(pipe));
    }
}
