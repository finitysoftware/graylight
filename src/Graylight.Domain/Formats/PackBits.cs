namespace Graylight.Domain.Formats;

// The run-length coding Photoshop packs rows with. The data is a run of packets, each led by a signed count: n from 0
// to 127 means the n + 1 bytes that follow are taken as they are, −n from −1 to −127 means the one byte that follows
// is written n + 1 times, and −128 means nothing.
public static class PackBits
{
    // Fills the row. Throws when the data ends before the row is full or a packet runs past its end.
    public static void Unpack(ReadOnlySpan<byte> packed, Span<byte> row)
    {
        int read = 0, written = 0;
        while (written < row.Length)
        {
            int count = (sbyte)packed[read++];
            if (count >= 0)
            {
                packed.Slice(read, count + 1).CopyTo(row.Slice(written));
                read += count + 1;
                written += count + 1;
            }
            else if (count != -128)
            {
                row.Slice(written, 1 - count).Fill(packed[read++]);
                written += 1 - count;
            }
        }
    }
}
