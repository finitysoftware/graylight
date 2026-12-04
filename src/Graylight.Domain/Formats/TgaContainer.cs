using System.Buffers.Binary;

namespace Graylight.Domain.Formats;

// What a pixel of a TGA file is: a colour, a grey value, or an index into the file's table of colours.
public enum TgaKind { Colour, Gray, Mapped }

// A mapped picture's palette is already converted to BGRA, four bytes a colour.
public sealed record TgaLayout(int Width, int Height, TgaKind Kind, int BytesPerPixel, bool HasAlpha, bool IsTopDown,
                               bool IsPacked, int DataOffset, byte[] Palette);

// TGA has no signature: a file is taken for one when its 18-byte header makes sense. An optional text, an optional
// colour table and the pixels follow it.
public static class TgaContainer
{
    const int HeaderBytes = 18;

    // Null when the bytes are not a TGA file this viewer decodes. Types 9 to 11 are types 1 to 3 packed; unpacked
    // pixels must lie whole in the file. The descriptor's low four bits count alpha bits and bit 5 marks top-down
    // rows; alpha is a pixel's last byte, so only 32-bit colour and 16-bit grey have one to spare.
    public static TgaLayout? Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderBytes) return null;

        int textLength = file[0], type = file[2];
        int paletteLength = BinaryPrimitives.ReadUInt16LittleEndian(file[5..]), paletteBytesEach = (file[7] + 7) / 8;
        int width = BinaryPrimitives.ReadUInt16LittleEndian(file[12..]);
        int height = BinaryPrimitives.ReadUInt16LittleEndian(file[14..]);
        int depth = file[16], descriptor = file[17];

        TgaKind? kind = (type & ~8, depth) switch
        {
            (1, 8) when paletteBytesEach >= 2 => TgaKind.Mapped,
            (2, 15 or 16 or 24 or 32) => TgaKind.Colour,
            (3, 8 or 16) => TgaKind.Gray,
            _ => null,
        };

        int paletteOffset = HeaderBytes + textLength;
        int dataOffset = paletteOffset + paletteLength * paletteBytesEach;
        if (kind is null || width == 0 || height == 0 || file.Length < dataOffset) return null;

        int bytesPerPixel = (depth + 7) / 8;
        bool isPacked = (type & 8) != 0;
        if (!isPacked && (long)width * height * bytesPerPixel > file.Length - dataOffset) return null;

        byte[] palette = [];
        if (kind == TgaKind.Mapped)
        {
            palette = new byte[paletteLength * 4];
            TgaPixels.WriteBgra(file[paletteOffset..dataOffset], paletteBytesEach, hasAlpha: false, palette);
        }

        return new TgaLayout(width, height, kind.Value, bytesPerPixel,
                             HasAlpha: (descriptor & 0x0F) != 0 && (kind, depth) is (TgaKind.Colour, 32) or (TgaKind.Gray, 16),
                             IsTopDown: (descriptor & 0x20) != 0,
                             IsPacked: isPacked,
                             dataOffset, palette);
    }
}
