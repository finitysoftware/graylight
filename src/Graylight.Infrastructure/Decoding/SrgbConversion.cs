using Graylight.Domain.Colour;
using Graylight.Domain.Pixels;
using Vortice.WIC;

namespace Graylight.Infrastructure.Decoding;

// Converts a picture's pixels to sRGB. A colour space described by primaries and curves, as nearly all are, uses the
// viewer's own arithmetic; any other is left to WIC, which is slower and off by up to a tenth of the range in dark
// saturated colours. Either way the conversion runs in parallel row bands.
sealed unsafe class SrgbConversion
{
    readonly SrgbTransform? _transform;
    readonly byte[] _profile; // What WIC converts from when there is no transform.

    SrgbConversion(SrgbTransform? transform, byte[] profile)
    {
        _transform = transform;
        _profile = profile;
    }

    public static SrgbConversion AdobeRgb { get; } = new(SrgbTransform.AdobeRgb, []); // Marked Adobe RGB, no profile.

    // Null when the pixels can be shown as they are: for sRGB, a profile for another kind of pixel, or bytes that are
    // not a profile.
    public static SrgbConversion? For(byte[] profile)
        => IccProfile.NeedsConversionToSrgb(profile) ? new SrgbConversion(SrgbTransform.From(profile), profile) : null;

    // Converts packed BGRA into rows at the given pitch. A profile nothing can use must not lose the picture, so its
    // pixels are then copied unconverted.
    public void ConvertInto(byte[] pixels, int width, int height, IntPtr destination, uint rowPitch)
    {
        fixed (byte* source = pixels)
        {
            if (!TryConvert((IntPtr)source, width, height, destination, rowPitch))
                BgraRows.Copy(pixels, width, height, destination, rowPitch);
        }
    }

    // With a profile nothing can use, the pixels stay as they are.
    public void ConvertInPlace(byte[] pixels, int width, int height)
    {
        fixed (byte* memory = pixels) TryConvert((IntPtr)memory, width, height, (IntPtr)memory, (uint)(width * 4));
    }

    // False when neither the viewer nor WIC can use the profile; anything written by then is unusable. The destination
    // may be the source memory when the pitch matches.
    bool TryConvert(IntPtr pixels, int width, int height, IntPtr destination, uint rowPitch)
    {
        int stride = width * 4;
        if (_transform is not { } transform) return TryConvertThroughWic(pixels, width, height, destination, rowPitch);

        RowBands.Run(height, (firstRow, rows) =>
        {
            for (int y = firstRow; y < firstRow + rows; y++)
            {
                transform.Convert(new ReadOnlySpan<byte>((byte*)pixels + y * (long)stride, stride),
                                  new Span<byte>((byte*)destination + y * (long)rowPitch, stride));
            }
        });
        return true;
    }

    // WIC objects are not thread-safe, so each band makes its own. A band is copied into a bitmap before its result
    // is written, which lets the destination be the source memory.
    bool TryConvertThroughWic(IntPtr pixels, int width, int height, IntPtr destination, uint rowPitch)
    {
        uint stride = (uint)(width * 4);
        try
        {
            RowBands.Run(height, (firstRow, rows) =>
            {
                using var factory = new IWICImagingFactory();
                using IWICBitmap bitmap = factory.CreateBitmapFromMemory(
                    (uint)width, (uint)rows, PixelFormat.Format32bppBGRA, stride, stride * (uint)rows,
                    pixels + firstRow * (nint)stride);

                using IWICColorContext source = factory.CreateColorContext();
                fixed (byte* bytes = _profile) source.InitializeFromMemory(bytes, (uint)_profile.Length);
                using IWICColorContext srgb = factory.CreateColorContext();
                srgb.InitializeFromExifColorSpace(1); // the number EXIF gives sRGB

                using IWICColorTransform transform = factory.CreateColorTransformer();
                transform.Initialize(bitmap, source, srgb, PixelFormat.Format32bppBGRA);
                transform.CopyPixels(rowPitch, rowPitch * (uint)rows, destination + firstRow * (nint)rowPitch);
            });
            return true;
        }
        catch (AggregateException)
        {
            return false;
        }
    }
}
