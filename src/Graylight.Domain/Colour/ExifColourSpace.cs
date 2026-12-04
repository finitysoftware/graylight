using Graylight.Domain.Formats;

namespace Graylight.Domain.Colour;

// A camera set to Adobe RGB embeds no profile: it writes ColorSpace "uncalibrated" and the interoperability index
// "R03", the DCF name for Adobe RGB ("R98" is sRGB). The index lies in IFD0 > EXIF IFD > interoperability IFD.
public static class ExifColourSpace
{
    const ushort ExifDirectory = 0x8769, MarkDirectory = 0xA005, Mark = 0x0001;

    // Never throws: bytes that are no JPEG, or have no such mark, name nothing.
    public static bool NamesAdobeRgb(byte[] jpeg)
    {
        using MemoryStream? exif = JpegExif.Find(jpeg);
        if (exif is null) return false;

        Span<byte> entry = stackalloc byte[TiffDirectory.EntryBytes];
        return TiffDirectory.TryReadHeader(exif, out bool little, out uint directory)
            && TiffDirectory.TryFindEntry(exif, little, directory, ExifDirectory, entry)
            && TiffDirectory.TryFindEntry(exif, little, TiffDirectory.U32(entry[8..], little), MarkDirectory, entry)
            && TiffDirectory.TryFindEntry(exif, little, TiffDirectory.U32(entry[8..], little), Mark, entry)
            && entry.Slice(8, 3).SequenceEqual("R03"u8);
    }
}
