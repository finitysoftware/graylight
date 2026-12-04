using Graylight.Domain.Formats;

namespace Graylight.Infrastructure.Decoding;

// TGA (Truevision Targa), which WIC has no decoder for. The file is read whole and a run-length packed picture is
// unpacked before its rows go into the caller's memory.
static unsafe class TgaDecoder
{
    public static IReadOnlyList<string> Extensions { get; } = [".tga"];

    public static bool HandlesExtension(string extension)
        => Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);

    public static void DecodeToBgraDestination(string path, BgraDestinationProvider getDestination,
                                               out int width, out int height)
    {
        byte[] file = ImageFile.ReadAllBytes(path);
        TgaLayout layout = TgaContainer.Read(file)
            ?? throw new InvalidOperationException("Not a TGA file this viewer decodes.");

        width = layout.Width;
        height = layout.Height;
        int rowBytes = width * layout.BytesPerPixel;

        ReadOnlySpan<byte> pixels = file.AsSpan(layout.DataOffset);
        if (layout.IsPacked)
        {
            byte[] unpacked = new byte[rowBytes * height];
            TgaRuns.Unpack(pixels, layout.BytesPerPixel, unpacked);
            pixels = unpacked;
        }

        var (destination, rowPitch) = getDestination(width, height);
        for (int y = 0; y < height; y++)
        {
            int row = layout.IsTopDown ? y : height - 1 - y; // TGA rows run bottom-up by default
            TgaPixels.WriteBgraRow(layout, pixels.Slice(row * rowBytes, rowBytes),
                                   new Span<byte>((byte*)destination + y * (long)rowPitch, width * 4));
        }
    }

    // Decoded in full: a TGA file holds no reliable small version of itself.
    public static byte[] DecodeSquareBgra(string path, int size)
        => WicDecoder.SquareOfFullDecode(path, DecodeToBgraDestination, size);
}
