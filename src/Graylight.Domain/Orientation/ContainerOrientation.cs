namespace Graylight.Domain.Orientation;

// The orientation a camera RAW file states in its container: in IFD0 for the formats built on TIFF, in Canon's
// metadata box for CR3. A file of neither kind, or one that says nothing, answers 1, "normal".
public static class ContainerOrientation
{
    // Needs a seekable stream; never throws.
    public static int Read(Stream stream)
    {
        int orientation = TiffOrientation.Read(stream);
        return orientation != 1 ? orientation : Cr3Orientation.Read(stream);
    }
}
