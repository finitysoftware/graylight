using Graylight.Domain.Formats;

namespace Graylight.Domain.Orientation;

// Reads the EXIF orientation tag (0x0112) from IFD0 of a TIFF stream: NEF, CR2, ARW, DNG, and Olympus ORF and
// Panasonic RW2, which differ only in the magic number. Fuji RAF is no TIFF; JpegOrientation reads its embedded JPEG.
public static class TiffOrientation
{
    // Needs a seekable stream. Answers 1, "normal", for anything it cannot parse and never throws: a picture shown
    // unrotated is better than a picture not shown. The tag is one SHORT (type 3) inline at the start of the value.
    public static int Read(Stream stream)
    {
        try
        {
            Span<byte> entry = stackalloc byte[TiffDirectory.EntryBytes];
            if (!TiffDirectory.TryReadHeader(stream, out bool little, out uint firstDirectory)
                || !TiffDirectory.TryFindEntry(stream, little, firstDirectory, 0x0112, entry))
            {
                return 1;
            }

            if (TiffDirectory.U16(entry.Slice(2, 2), little) != 3) return 1;
            if (TiffDirectory.U32(entry.Slice(4, 4), little) != 1) return 1;

            int value = TiffDirectory.U16(entry.Slice(8, 2), little);
            return value is >= 1 and <= 8 ? value : 1;
        }
        catch
        {
            return 1;
        }
    }
}
