using System.Buffers.Binary;

namespace Graylight.Domain.Formats;

public static class TgaPixels
{
    // `row` is one unpacked row as the file stores it.
    public static void WriteBgraRow(TgaLayout layout, ReadOnlySpan<byte> row, Span<byte> bgra)
    {
        switch (layout.Kind)
        {
            case TgaKind.Gray:
                for (int source = 0, target = 0; source < row.Length; source += layout.BytesPerPixel, target += 4)
                {
                    bgra.Slice(target, 3).Fill(row[source]);
                    bgra[target + 3] = layout.HasAlpha ? row[source + 1] : (byte)255;
                }
                break;

            case TgaKind.Mapped:
                for (int x = 0; x < row.Length; x++) layout.Palette.AsSpan(row[x] * 4, 4).CopyTo(bgra[(x * 4)..]);
                break;

            default:
                WriteBgra(row, layout.BytesPerPixel, layout.HasAlpha, bgra);
                break;
        }
    }

    // Colours of a colour picture or a palette: three or four bytes already in BGRA order, or a little-endian 16-bit
    // value with five bits each of blue (lowest), green and red, and a top bit that is no colour.
    internal static void WriteBgra(ReadOnlySpan<byte> stored, int bytesEach, bool hasAlpha, Span<byte> bgra)
    {
        for (int source = 0, target = 0; source < stored.Length; source += bytesEach, target += 4)
        {
            if (bytesEach == 2)
            {
                int packed = BinaryPrimitives.ReadUInt16LittleEndian(stored[source..]);
                bgra[target] = FromFiveBits(packed);
                bgra[target + 1] = FromFiveBits(packed >> 5);
                bgra[target + 2] = FromFiveBits(packed >> 10);
            }
            else
            {
                stored.Slice(source, 3).CopyTo(bgra[target..]);
            }

            bgra[target + 3] = hasAlpha ? stored[source + 3] : (byte)255;
        }
    }

    // Repeats the top bits below the five, so that 0 stays 0 and 31 becomes 255.
    static byte FromFiveBits(int value) => (byte)((value & 31) << 3 | (value & 31) >> 2);
}
