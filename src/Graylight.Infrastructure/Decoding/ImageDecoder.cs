using System.Diagnostics;
using Graylight.Infrastructure.Decoding.Animations;

namespace Graylight.Infrastructure.Decoding;

// Decodes to 32-bit BGRA with straight alpha, the GPU texture layout, so pixels upload without conversion. RAW, WebP,
// Photoshop and TGA files try the viewer's own decoders first; everything else, and whatever those reject, goes to
// WIC. Safe to call from any thread.
public static class ImageDecoder
{
    internal static IReadOnlyList<string> BuiltInExtensions { get; } = // Opens on every machine, through WIC or the viewer.
    [
        ".png", ".apng", ".bmp", ".dib", ".gif", ".tif", ".tiff", ".ico",
        ".jpg", ".jpeg", ".jpe", ".jfif",
        ".mpo",         // a camera's JPEG with further pictures behind it; the first is shown
        ".jxr", ".wdp", // JPEG XR
        ".dds",         // only its block-compressed kinds, DXT1 to DXT5; WIC reads no others
        .. PsdDecoder.Extensions,
        .. TgaDecoder.Extensions,
    ];

    // Open once their extension from the Microsoft Store is installed in Windows.
    internal static IReadOnlyList<string> HeifExtensions { get; } = [".heic", ".heif", ".hif"];
    internal const string AvifExtension = ".avif", JpegXlExtension = ".jxl";

    public static IReadOnlySet<string> SupportedExtensions { get; } = FindSupportedExtensions(); // Only what opens on this machine.

    static HashSet<string> FindSupportedExtensions()
    {
        var extensions = new HashSet<string>(BuiltInExtensions, StringComparer.OrdinalIgnoreCase);
        if (WebpDecoder.IsAvailable || WicCodecs.HasWebp) extensions.UnionWith(WebpDecoder.Extensions);
        if (WicCodecs.HasHeif) extensions.UnionWith(HeifExtensions);
        if (WicCodecs.HasAvif) extensions.Add(AvifExtension);
        if (WicCodecs.HasJpegXl) extensions.Add(JpegXlExtension);
        if (RawDecoder.IsAvailable) extensions.UnionWith(RawDecoder.Extensions);
        return extensions;
    }

    sealed record OwnDecoder(
        string Name, Func<string, bool> Takes, AbandonableDecode Decode, Func<string, int, byte[]> DecodeSquare);

    static readonly OwnDecoder[] OwnDecoders =
    [
        new("LibRaw", extension => RawDecoder.IsAvailable && RawDecoder.HandlesExtension(extension),
            RawDecoder.DecodeToBgraDestination, RawDecoder.DecodeSquareBgra),
        new("libwebp", extension => WebpDecoder.IsAvailable && WebpDecoder.HandlesExtension(extension),
            NeverGivenUp(WebpDecoder.DecodeToBgraDestination), WebpDecoder.DecodeSquareBgra),
        new("The Photoshop decoder", PsdDecoder.HandlesExtension,
            NeverGivenUp(PsdDecoder.DecodeToBgraDestination), PsdDecoder.DecodeSquareBgra),
        new("The TGA decoder", TgaDecoder.HandlesExtension,
            NeverGivenUp(TgaDecoder.DecodeToBgraDestination), TgaDecoder.DecodeSquareBgra),
    ];

    // Only a demosaic takes long enough to be worth giving up; the other decoders are not asked to.
    static AbandonableDecode NeverGivenUp(FullDecode decode)
        => (string path, BgraDestinationProvider to, out int width, out int height, Func<bool>? _)
            => decode(path, to, out width, out height);

    static OwnDecoder? OwnDecoderFor(string path)
    {
        string extension = Path.GetExtension(path);
        return Array.Find(OwnDecoders, decoder => decoder.Takes(extension));
    }

    // Decodes at full size straight into the caller's memory, in practice a mapped GPU upload buffer. A long decode
    // polls `abandoned` and ends with an OperationCanceledException, which is not a failure, so WIC does not retry it.
    public static void DecodeToBgraDestination(string path, BgraDestinationProvider getDestination,
                                               out int width, out int height, Func<bool>? abandoned = null)
    {
        if (OwnDecoderFor(path) is { } own)
        {
            try
            {
                own.Decode(path, getDestination, out width, out height, abandoned);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { LogFallback(own.Name, path, ex); }
        }

        WicDecoder.DecodeToBgraDestination(path, getDestination, out width, out height);
    }

    // A size × size square covering the image's center, the shape of a strip thumbnail.
    public static byte[] DecodeSquareBgra(string path, int size)
    {
        if (OwnDecoderFor(path) is { } own)
        {
            try { return own.DecodeSquare(path, size); }
            catch (Exception ex) { LogFallback(own.Name, path, ex); }
        }

        return WicDecoder.DecodeSquareBgra(path, size);
    }

    public static byte[] DecodeSquareBgra(byte[] data, int size) => WicDecoder.DecodeSquareBgra(data, size);

    // An animated WebP, GIF or PNG. Never throws.
    public static bool IsAnimation(string path)
        => WebpDecoder.IsAnimatedWebpFile(path) || AnimatedGif.Is(path) || AnimatedPng.Is(path);

    // Null for a still image.
    public static Animation? TryOpenAnimation(string path)
        => WebpDecoder.TryOpenAnimation(path) ?? AnimatedGif.TryOpen(path) ?? AnimatedPng.TryOpen(path);

    static void LogFallback(string decoder, string path, Exception ex)
        => Debug.WriteLine($"[ImageDecoder] {decoder} failed for '{path}', falling back: {ex.Message}");
}
