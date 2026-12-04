using SharpGen.Runtime;
using SharpGen.Runtime.Win32;
using Graylight.Domain.Colour;
using Graylight.Domain.Orientation;
using Vortice.WIC;

namespace Graylight.Infrastructure.Decoding;

// What a picture file says about itself. A value the file does not state, or that WIC cannot read from it, is null.
public sealed record PictureDetails
{
    public required long FileSize { get; init; }
    public required DateTime Modified { get; init; }
    public (int Width, int Height)? Size { get; init; } // As shown: turned for a picture on its side.
    public int? BitsPerChannel { get; init; }
    public string? ColourProfile { get; init; }
    public string? Camera { get; init; }
    public double? ExposureSeconds { get; init; }
    public double? FNumber { get; init; }
    public int? Iso { get; init; }
    public DateTime? Taken { get; init; }

    // Only the header is read; no pixel is decoded. A file WIC cannot open still has a size and a time; a file that is
    // gone, as one deleted after its folder was read, has nothing.
    public static PictureDetails? Read(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists) return null;

        var details = new PictureDetails { FileSize = file.Length, Modified = file.LastWriteTime };
        try
        {
            return WithWhatWicReads(details, path);
        }
        catch (SharpGenException)
        {
            return details;
        }
    }

    // The photo metadata names find a value wherever the format keeps it: in a JPEG's EXIF segment, a TIFF's
    // directories, and so on.
    static PictureDetails WithWhatWicReads(PictureDetails details, string path)
    {
        using var factory = new IWICImagingFactory();
        using var decoder = factory.CreateDecoderFromFileName(path, FileAccess.Read, DecodeOptions.CacheOnDemand);
        using var frame = decoder.GetFrame(0);
        using var component = factory.CreateComponentInfo(frame.PixelFormat);
        using var format = component.QueryInterface<IWICPixelFormatInfo>();
        using IWICMetadataQueryReader? notes = Notes(frame);

        int orientation = Stated(notes, "System.Photo.Orientation") as ushort? ?? 1;
        return details with
        {
            Size = PixelOrientation.TurnedSize(frame.Size.Width, frame.Size.Height, orientation),
            BitsPerChannel = (int)(format.BitsPerPixel / format.ChannelCount),
            ColourProfile = IccProfile.Description(WicDecoder.EmbeddedProfile(factory, frame)),
            Camera = Stated(notes, "System.Photo.CameraModel") as string,
            ExposureSeconds = Stated(notes, "System.Photo.ExposureTime") as double?,
            FNumber = Stated(notes, "System.Photo.FNumber") as double?,
            Iso = Stated(notes, "System.Photo.ISOSpeed") as ushort?,
            Taken = Stated(notes, "System.Photo.DateTaken") as DateTime?,
        };
    }

    // Null for a format that keeps no metadata, such as BMP.
    static IWICMetadataQueryReader? Notes(IWICBitmapFrameDecode frame)
    {
        try
        {
            return frame.MetadataQueryReader;
        }
        catch (SharpGenException)
        {
            return null;
        }
    }

    // WIC tells that a file does not state a value by failing.
    static object? Stated(IWICMetadataQueryReader? notes, string name)
    {
        if (notes is null) return null;

        try
        {
            return ((Variant)notes.GetMetadataByName(name)).Value;
        }
        catch (SharpGenException)
        {
            return null;
        }
    }
}
