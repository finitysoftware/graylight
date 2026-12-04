using Graylight.Domain.Colour;
using Graylight.Domain.Orientation;
using Vortice.Mathematics;
using Vortice.WIC;

using WicPixelFormat = Vortice.WIC.PixelFormat;

namespace Graylight.Infrastructure.Decoding;

// Decoding through WIC. Every call creates its own factory: WIC objects are not thread-safe, decodes run concurrently,
// and a factory is cheap next to a decode. Output is converted to sRGB and turned upright by EXIF orientation, which
// WIC does not do by itself.
static unsafe class WicDecoder
{
    // The format converter writes rows sequentially into the caller's mapped upload buffer, the access pattern it
    // wants. A picture that must be turned or colour-converted is decoded into its own array first, because the
    // upload buffer is write-only; an upright one is converted on its way out, a turned one in place.
    public static void DecodeToBgraDestination(string path, BgraDestinationProvider getDestination,
                                               out int width, out int height)
    {
        using var factory = new IWICImagingFactory();
        using var decoder = factory.CreateDecoderFromFileName(path, FileAccess.Read, DecodeOptions.CacheOnDemand);
        using var frame = MainFrame(decoder);
        using var converter = ToBgra(factory, frame);

        var (orientation, markedAdobeRgb) = ReadNotes(path);
        SrgbConversion? conversion = ConversionFor(factory, frame, markedAdobeRgb);
        int decodedWidth = frame.Size.Width, decodedHeight = frame.Size.Height;
        (width, height) = PixelOrientation.TurnedSize(decodedWidth, decodedHeight, orientation);
        var (destination, rowPitch) = getDestination(width, height);

        if (orientation == 1 && conversion is null)
        {
            converter.CopyPixels(rowPitch, (uint)((long)rowPitch * height), destination);
            return;
        }

        byte[] pixels = GC.AllocateUninitializedArray<byte>(decodedWidth * 4 * decodedHeight);
        converter.CopyPixels((uint)(decodedWidth * 4), pixels);

        if (orientation == 1)
        {
            conversion!.ConvertInto(pixels, width, height, destination, rowPitch);
            return;
        }

        conversion?.ConvertInPlace(pixels, decodedWidth, decodedHeight);
        RowBands.Run(height, (firstRow, rows) => PixelOrientation.WriteRows(
            pixels, decodedWidth, decodedHeight, orientation, firstRow, rows, destination, rowPitch));
    }

    // Used for a RAW file's JPEG preview, an animated PNG frame, and the AVIF probe for an installed codec.
    public static byte[] DecodeToBgra(byte[] data)
    {
        using var factory = new IWICImagingFactory();
        using var stream = new MemoryStream(data, writable: false);
        using var decoder = factory.CreateDecoderFromStream(stream, DecodeOptions.CacheOnDemand);
        using var frame = decoder.GetFrame(0);
        using var converter = ToBgra(factory, frame);

        int width = frame.Size.Width, height = frame.Size.Height;
        byte[] pixels = new byte[width * 4 * height];
        converter.CopyPixels((uint)(width * 4), pixels);
        ConversionFor(factory, frame, ExifColourSpace.NamesAdobeRgb(data))?.ConvertInPlace(pixels, width, height);
        return pixels;
    }

    // Reads only the header; no pixel is decoded.
    public static bool TryGetImageSize(byte[] data, out int width, out int height)
    {
        width = height = 0;
        try
        {
            using var factory = new IWICImagingFactory();
            using var stream = new MemoryStream(data, writable: false);
            using var decoder = factory.CreateDecoderFromStream(stream, DecodeOptions.CacheOnDemand);
            using var frame = decoder.GetFrame(0);
            width = frame.Size.Width;
            height = frame.Size.Height;
            return width > 0 && height > 0;
        }
        catch
        {
            return false;
        }
    }

    // The square is turned after the centered crop, which gives the same result as turning the whole picture first.
    public static byte[] DecodeSquareBgra(string path, int size)
    {
        using var factory = new IWICImagingFactory();
        using var decoder = factory.CreateDecoderFromFileName(path, FileAccess.Read, DecodeOptions.CacheOnDemand);
        using var frame = MainFrame(decoder);
        var (orientation, markedAdobeRgb) = ReadNotes(path);
        byte[] square = Square(factory, frame, size, ConversionFor(factory, frame, markedAdobeRgb));
        return PixelOrientation.Apply(square, size, size, orientation);
    }

    const int JpegStartBytes = 128 * 1024; // EXIF sits in one of a JPEG's first segments, none longer than 64 KB.

    // The EXIF orientation of a JPEG or TIFF (1 when none is stated or the file is another kind), and whether a camera
    // marked the JPEG as Adobe RGB.
    static (int Orientation, bool MarkedAdobeRgb) ReadNotes(string path)
    {
        using FileStream file = ImageFile.Open(path);
        byte[] start = new byte[Math.Min(file.Length, JpegStartBytes)];
        file.ReadExactly(start);

        bool markedAdobeRgb = ExifColourSpace.NamesAdobeRgb(start);
        int orientation = JpegOrientation.Read(start);
        if (orientation != 1) return (orientation, markedAdobeRgb);

        return (TiffOrientation.Read(file), markedAdobeRgb);
    }

    // The first frame, except in an icon, which holds one picture at several sizes in no fixed order: there the
    // largest.
    static IWICBitmapFrameDecode MainFrame(IWICBitmapDecoder decoder)
    {
        IWICBitmapFrameDecode main = decoder.GetFrame(0);
        if (decoder.ContainerFormat != ContainerFormatGuids.Ico) return main;

        for (uint i = 1; i < decoder.FrameCount; i++)
        {
            IWICBitmapFrameDecode frame = decoder.GetFrame(i);
            bool larger = frame.Size.Width > main.Size.Width;
            (larger ? main : frame).Dispose();
            if (larger) main = frame;
        }
        return main;
    }

    public static byte[] DecodeSquareBgra(byte[] data, int size)
    {
        using var factory = new IWICImagingFactory();
        using var stream = new MemoryStream(data, writable: false);
        using var decoder = factory.CreateDecoderFromStream(stream, DecodeOptions.CacheOnDemand);
        using var frame = MainFrame(decoder);
        return Square(factory, frame, size, ConversionFor(factory, frame, ExifColourSpace.NamesAdobeRgb(data)));
    }

    // For a format that cannot be decoded at a reduced size: decoded in full, then squared.
    public static byte[] SquareOfFullDecode(string path, FullDecode decode, int size)
    {
        var decoded = new DecodedPixels();
        decode(path, decoded.Provide, out int width, out int height);

        return SquareFromBgraPixels(decoded.Pixels, width, height, size);
    }

    public static byte[] SquareFromBgraPixels(byte[] bgra, int width, int height, int size)
    {
        using var factory = new IWICImagingFactory();
        using var bitmap = factory.CreateBitmapFromMemory(
            (uint)width, (uint)height, WicPixelFormat.Format32bppBGRA, bgra, (uint)(width * 4));
        return Square(factory, bitmap, size, conversion: null);
    }

    // Scales the shorter side to `size` and cuts the centered square. The scaler sits directly on the frame, ahead of
    // the format converter, so a JPEG codec decodes at reduced size instead of in full. Fant filtering keeps a large
    // reduction from aliasing. Colours are converted last, on the square only.
    static byte[] Square(IWICImagingFactory factory, IWICBitmapSource source, int size, SrgbConversion? conversion)
    {
        int width = source.Size.Width;
        int height = source.Size.Height;
        float scale = Math.Max((float)size / width, (float)size / height);
        int scaledWidth = Math.Max(size, (int)MathF.Round(width * scale));
        int scaledHeight = Math.Max(size, (int)MathF.Round(height * scale));

        using var scaler = factory.CreateBitmapScaler();
        scaler.Initialize(source, (uint)scaledWidth, (uint)scaledHeight, BitmapInterpolationMode.Fant);

        using var clipper = factory.CreateBitmapClipper();
        clipper.Initialize(scaler, new RectI((scaledWidth - size) / 2, (scaledHeight - size) / 2, size, size));

        using var converter = ToBgra(factory, clipper);
        byte[] pixels = new byte[size * 4 * size];
        converter.CopyPixels((uint)(size * 4), pixels);
        conversion?.ConvertInPlace(pixels, size, size);
        return pixels;
    }

    // Null when the colours are already sRGB. An embedded profile decides; only without one does a camera's Adobe RGB
    // mark count.
    static SrgbConversion? ConversionFor(IWICImagingFactory factory, IWICBitmapFrameDecode frame, bool markedAdobeRgb)
    {
        byte[] profile = EmbeddedProfile(factory, frame);
        if (profile.Length > 0) return SrgbConversion.For(profile);

        return markedAdobeRgb ? SrgbConversion.AdobeRgb : null;
    }

    // Empty when the frame has no profile. A colour space named only by an EXIF number yields none either, unless it
    // is Adobe RGB's: WIC then supplies a profile itself.
    internal static byte[] EmbeddedProfile(IWICImagingFactory factory, IWICBitmapFrameDecode frame)
    {
        if (frame.TryGetColorContexts(factory, out IWICColorContext[]? contexts).Failure || contexts is not { Length: > 0 })
            return [];

        try
        {
            contexts[0].GetProfileBytes(0, null, out uint length);
            byte[] profile = new byte[length];
            fixed (byte* bytes = profile) contexts[0].GetProfileBytes(length, bytes, out _);
            return profile;
        }
        finally
        {
            foreach (IWICColorContext context in contexts) context.Dispose();
        }
    }

    public static IWICFormatConverter ToBgra(IWICImagingFactory factory, IWICBitmapSource source)
    {
        IWICFormatConverter converter = factory.CreateFormatConverter();
        converter.Initialize(source, WicPixelFormat.Format32bppBGRA,
                             BitmapDitherType.None, null, 0.0, BitmapPaletteType.Custom);
        return converter;
    }
}
