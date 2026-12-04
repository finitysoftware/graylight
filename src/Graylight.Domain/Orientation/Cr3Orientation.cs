using System.Buffers.Binary;
using System.Text;

namespace Graylight.Domain.Orientation;

// CR3 is an ISO base media file: boxes of a 32-bit big-endian length, a four-letter type and a payload that may nest
// boxes. Canon's metadata is a 'uuid' box inside 'moov'; its 'CMT1' box is a small TIFF whose IFD0 has the orientation.
public static class Cr3Orientation
{
    static readonly byte[] CanonMetadata = Convert.FromHexString("85C0B687820F11E08111F4CE462B6A48"); // Opens Canon's 'uuid'.

    readonly record struct Box(string Type, long Start, long End); // where its payload starts and ends

    // Needs a seekable stream. Answers 1, "normal", for anything it cannot parse and never throws.
    public static int Read(Stream stream)
    {
        try
        {
            if (First(stream, 0, stream.Length, box => box.Type == "moov") is not { } movie
                || First(stream, movie.Start, movie.End, box => IsCanons(stream, box)) is not { } canon
                || First(stream, canon.Start + CanonMetadata.Length, canon.End, box => box.Type == "CMT1") is not { } block)
            {
                return 1;
            }

            byte[] tiff = new byte[block.End - block.Start];
            stream.Position = block.Start;
            stream.ReadExactly(tiff);
            return TiffOrientation.Read(new MemoryStream(tiff));
        }
        catch
        {
            return 1;
        }
    }

    static Box? First(Stream stream, long start, long limit, Func<Box, bool> isTheOne)
    {
        foreach (Box box in Boxes(stream, start, limit))
        {
            if (isTheOne(box)) return box;
        }
        return null;
    }

    static bool IsCanons(Stream stream, Box box)
    {
        if (box.Type != "uuid") return false;

        byte[] identifier = new byte[CanonMetadata.Length];
        stream.Position = box.Start;
        stream.ReadExactly(identifier);
        return identifier.AsSpan().SequenceEqual(CanonMetadata);
    }

    // The walk ends at a length below the 8-byte box header (corrupt, or the special lengths 0 and 1, which never come
    // before a CR3's metadata; 0 would keep the walk in place) and at a box reaching past the limit.
    static IEnumerable<Box> Boxes(Stream stream, long start, long limit)
    {
        byte[] header = new byte[8];
        for (long position = start; limit - position >= header.Length;)
        {
            stream.Position = position;
            stream.ReadExactly(header);
            long length = BinaryPrimitives.ReadUInt32BigEndian(header);
            if (length < header.Length || length > limit - position) yield break;

            yield return new Box(Encoding.ASCII.GetString(header, 4, 4), position + header.Length, position + length);
            position += length;
        }
    }
}
