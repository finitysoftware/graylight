using System.Buffers.Binary;

namespace Graylight.Domain.Formats;

// Finds entries in a TIFF stream, which JPEG EXIF data also is. A TIFF begins with its byte order, a magic number and
// the offset of IFD0. A directory is a count and 12-byte entries: tag, type, count, and the value or its offset.
static class TiffDirectory
{
    public const int EntryBytes = 12;

    const ushort Tiff = 42; // This and the next three: magic numbers followed by an ordinary first directory.
    const ushort OlympusRO = 0x4F52; // the letters "RO" in the file's byte order
    const ushort OlympusRS = 0x5352; // "RS"
    const ushort Panasonic = 0x0055;

    // Every offset in a TIFF counts from the start of the stream. False unless it is a TIFF or a camera format that is
    // TIFF in all but the magic number; BigTIFF, magic 43, is not read.
    public static bool TryReadHeader(Stream stream, out bool little, out uint firstDirectory)
    {
        little = false;
        firstDirectory = 0;

        stream.Position = 0;
        Span<byte> header = stackalloc byte[8];
        if (!Fill(stream, header)) return false;

        if (header.StartsWith("II"u8)) little = true;
        else if (!header.StartsWith("MM"u8)) return false;

        if (U16(header.Slice(2, 2), little) is not (Tiff or OlympusRO or OlympusRS or Panasonic)) return false;

        firstDirectory = U32(header.Slice(4, 4), little);
        return true;
    }

    // A linear scan, not a binary search: some writers do not sort entries by tag as the format requires.
    public static bool TryFindEntry(Stream stream, bool little, uint directory, ushort tag, Span<byte> entry)
    {
        if (directory > stream.Length) return false;
        stream.Position = directory;

        Span<byte> count = stackalloc byte[2];
        if (!Fill(stream, count)) return false;
        int entries = U16(count, little);

        for (int i = 0; i < entries; i++)
        {
            if (!Fill(stream, entry)) return false;
            if (U16(entry.Slice(0, 2), little) == tag) return true;
        }
        return false;
    }

    public static ushort U16(ReadOnlySpan<byte> bytes, bool little)
        => little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);

    public static uint U32(ReadOnlySpan<byte> bytes, bool little)
        => little ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);

    static bool Fill(Stream stream, Span<byte> buffer)
        => stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) == buffer.Length;
}
