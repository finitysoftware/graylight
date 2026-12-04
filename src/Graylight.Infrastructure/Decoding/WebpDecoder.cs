using Graylight.Domain.Formats;
using Graylight.Infrastructure.Decoding.Animations;
using Graylight.Infrastructure.Decoding.Native;

namespace Graylight.Infrastructure.Decoding;

// Decodes WebP through the bundled libwebp, so it opens without a codec extension. Where only one picture of an
// animated file is wanted, that is its first composited frame.
static unsafe class WebpDecoder
{
    public static bool IsAvailable { get; } = Probe(); // False without the libwebp dlls or VC++ runtime; .webp then goes to WIC.

    static bool Probe()
    {
        try
        {
            _ = LibWebpNative.GetDecoderVersion();
            _ = LibWebpNative.GetDemuxVersion();
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return false;
        }
    }

    public static IReadOnlyList<string> Extensions { get; } = [".webp"];

    public static bool HandlesExtension(string extension)
        => Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);

    // The extension is checked first, so no other format pays for reading the file. Never throws.
    public static bool IsAnimatedWebpFile(string path)
        => IsAvailable && HandlesExtension(Path.GetExtension(path)) && StartsAsAnimation(path);

    // Null for a still image or a file that will not open, which the caller then shows as a still.
    public static Animation? TryOpenAnimation(string path)
        => IsAnimatedWebpFile(path) ? WebpFrames.TryOpen(ImageFile.ReadAllBytes(path)) : null;

    // libwebp honours the destination's row pitch. A still with a non-sRGB profile is decoded into the viewer's own
    // memory first and converted from there; animation frames keep the file's colours.
    public static void DecodeToBgraDestination(string path, BgraDestinationProvider getDestination,
                                               out int width, out int height)
    {
        byte[] data = ImageFile.ReadAllBytes(path);

        if (WebpContainer.IsAnimated(data))
        {
            using Animation animation = OpenAnimation(data);
            width = animation.Width;
            height = animation.Height;
            var (frame, framePitch) = getDestination(width, height);
            CopyFirstFrame(animation, frame, framePitch);
            return;
        }

        if (WebpContainer.Profile(data) is not { } profile || SrgbConversion.For(profile) is not { } conversion)
        {
            DecodeStill(data, getDestination, out width, out height);
            return;
        }

        var decoded = new DecodedPixels();
        DecodeStill(data, decoded.Provide, out width, out height);
        var (converted, convertedPitch) = getDestination(width, height);
        conversion.ConvertInto(decoded.Pixels, width, height, converted, convertedPitch);
    }

    static void DecodeStill(byte[] data, BgraDestinationProvider getDestination,
                            out int width, out int height)
    {
        fixed (byte* source = data)
        {
            ReadSize(source, data.Length, out width, out height);
            var (destination, rowPitch) = getDestination(width, height);
            Decode(source, data.Length, (byte*)destination, (nuint)rowPitch * (uint)height, (int)rowPitch);
        }
    }

    // The simple libwebp API cannot crop or scale, so the image is decoded in full.
    public static byte[] DecodeSquareBgra(string path, int size)
        => WicDecoder.SquareOfFullDecode(path, DecodeToBgraDestination, size);

    // False for a missing, locked or cut-off file.
    static bool StartsAsAnimation(string path)
    {
        try
        {
            Span<byte> header = stackalloc byte[WebpContainer.SniffLength];
            using FileStream stream = ImageFile.Open(path);
            int read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            return WebpContainer.IsAnimated(header[..read]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    static Animation OpenAnimation(byte[] data)
        => WebpFrames.TryOpen(data) ?? throw new InvalidOperationException("Animated WebP could not be opened.");

    static void CopyFirstFrame(Animation animation, IntPtr destination, uint rowPitch)
    {
        if (!animation.TryCopyNextFrame(destination, rowPitch))
            throw new InvalidOperationException("Animated WebP first frame failed to decode.");
    }

    static void ReadSize(byte* data, int length, out int width, out int height)
    {
        if (LibWebpNative.GetInfo(data, (nuint)length, out width, out height) == 0 || width <= 0 || height <= 0)
            throw new InvalidOperationException("Not a decodable WebP header.");
    }

    static void Decode(byte* data, int length, byte* destination, nuint destinationSize, int rowPitch)
    {
        if (LibWebpNative.DecodeBgraInto(data, (nuint)length, destination, destinationSize, rowPitch) == null)
            throw new InvalidOperationException("WebP decode failed.");
    }
}
