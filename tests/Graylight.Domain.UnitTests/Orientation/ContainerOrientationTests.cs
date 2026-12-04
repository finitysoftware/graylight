using System.Buffers.Binary;
using System.Text;
using Graylight.Domain.Orientation;
using Xunit;

namespace Graylight.Domain.UnitTests.Orientation;

public sealed class ContainerOrientationTests
{
    // A little-endian TIFF whose IFD0 holds only the orientation.
    static byte[] Tiff(byte orientation) =>
    [
        (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0,
        1, 0,
        0x12, 0x01, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0,
        0, 0, 0, 0,
    ];

    static byte[] Box(string type, params byte[][] content)
    {
        byte[] payload = content.SelectMany(part => part).ToArray();
        byte[] box = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        payload.CopyTo(box, 8);
        return box;
    }

    static int Read(byte[] file) => ContainerOrientation.Read(new MemoryStream(file));

    [Fact]
    public void Read_TiffFile_AnswersFromItsFirstDirectory() => Assert.Equal(6, Read(Tiff(6)));

    [Fact]
    public void Read_Cr3File_AnswersFromCanonsMetadata()
    {
        byte[] canon = Convert.FromHexString("85C0B687820F11E08111F4CE462B6A48");
        byte[] file = [.. Box("ftyp", new byte[16]), .. Box("moov", Box("uuid", canon, Box("CMT1", Tiff(8))))];

        Assert.Equal(8, Read(file));
    }

    [Fact]
    public void Read_NeitherKindOfFile_ReturnsNormal()
        => Assert.Equal(1, Read(Encoding.ASCII.GetBytes("FUJIFILMCCD-RAW 0201")));
}
