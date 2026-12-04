namespace Graylight.TestSupport;

// Builds a JPEG's EXIF data by hand: a small TIFF whose IFD0 points to the EXIF IFD, which holds the colour space and
// points to the interoperability IFD with its mark, "R98" for sRGB or "R03" for Adobe RGB.
public static class ExifBuilder
{
    // An APP1 segment; a colour space, mark or orientation that is not given is left out.
    public static byte[] Segment(int? colourSpace = null, string? mark = null, bool littleEndian = true,
                                 int? orientation = null)
    {
        using var tiff = new MemoryStream();
        void U16(int value) => tiff.Write(littleEndian ? [(byte)value, (byte)(value >> 8)] : [(byte)(value >> 8), (byte)value]);
        void U32(int value)
        {
            U16(littleEndian ? value : value >> 16);
            U16(littleEndian ? value >> 16 : value);
        }
        void Entry(int tag, int type, int value)
        {
            U16(tag);
            U16(type);
            U32(1);
            if (type == 3) { U16(value); U16(0); } // a 16-bit number sits at the start of the four bytes
            else U32(value);
        }

        int firstEntries = orientation is null ? 1 : 2;
        int exifEntries = (colourSpace is null ? 0 : 1) + (mark is null ? 0 : 1);
        int exifDirectory = 8 + 2 + firstEntries * 12 + 4;
        int markDirectory = exifDirectory + 2 + exifEntries * 12 + 4;

        tiff.Write(littleEndian ? "II"u8 : "MM"u8);
        U16(42);
        U32(8);

        U16(firstEntries);
        if (orientation is { } turned) Entry(0x0112, 3, turned);
        Entry(0x8769, 4, exifDirectory); // where the EXIF directory lies
        U32(0);

        U16(exifEntries);
        if (colourSpace is { } space) Entry(0xA001, 3, space);
        if (mark is not null) Entry(0xA005, 4, markDirectory);
        U32(0);

        if (mark is not null)
        {
            U16(1);
            U16(0x0001);
            U16(2); // text
            U32(4);
            tiff.Write([(byte)mark[0], (byte)mark[1], (byte)mark[2], 0]);
            U32(0);
        }

        byte[] payload = [.. "Exif\0\0"u8, .. tiff.ToArray()];
        return [0xFF, 0xE1, (byte)((payload.Length + 2) >> 8), (byte)(payload.Length + 2), .. payload];
    }

    // The JPEG with the segment placed right behind its two starting bytes.
    public static byte[] InJpeg(byte[] jpeg, byte[] segment) => [.. jpeg[..2], .. segment, .. jpeg[2..]];
}
