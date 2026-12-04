using Graylight.Domain.Formats;

namespace Graylight.Domain.Orientation;

// The EXIF orientation of a JPEG, including the one a non-TIFF RAW such as Fuji RAF embeds.
public static class JpegOrientation
{
    // Answers 1, "normal", for anything it cannot parse and never throws, as TiffOrientation does.
    public static int Read(byte[] jpeg)
    {
        using MemoryStream? exif = JpegExif.Find(jpeg);
        return exif is null ? 1 : TiffOrientation.Read(exif);
    }
}
