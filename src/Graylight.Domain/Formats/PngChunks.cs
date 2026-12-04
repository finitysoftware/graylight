using System.Buffers.Binary;

namespace Graylight.Domain.Formats;

// A PNG chunk is a big-endian length, a four-letter type, that many bytes of data, and a CRC-32 over type and data.
static class PngChunks
{
    static readonly uint[] ChecksumTable = BuildChecksumTable();

    // Steps over the chunk at the position. False at the end of the file, or where it is cut off inside a chunk.
    public static bool Next(ReadOnlySpan<byte> file, ref int position,
                            out ReadOnlySpan<byte> type, out ReadOnlySpan<byte> data)
    {
        type = data = default;
        if (position + 8 > file.Length) return false;

        long end = position + 12L + BinaryPrimitives.ReadUInt32BigEndian(file[position..]);
        if (end > file.Length) return false;

        type = file.Slice(position + 4, 4);
        data = file[(position + 8)..((int)end - 4)];
        position = (int)end;
        return true;
    }

    public static void Write(Stream png, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        png.Write(type);
        png.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Checksum(Checksum(~0u, type), data));
        png.Write(number);
    }

    // Table-driven CRC-32, a byte at a time.
    static uint Checksum(uint sum, ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes) sum = ChecksumTable[(byte)(sum ^ b)] ^ sum >> 8;
        return sum;
    }

    static uint[] BuildChecksumTable()
    {
        uint[] table = new uint[256];
        for (uint value = 0; value < 256; value++)
        {
            uint sum = value;
            for (int bit = 0; bit < 8; bit++) sum = (sum & 1) != 0 ? sum >> 1 ^ 0xEDB88320 : sum >> 1;
            table[value] = sum;
        }
        return table;
    }
}
