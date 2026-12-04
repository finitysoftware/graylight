namespace Graylight.Domain.Formats;

// TGA run-length packing: a packet's lead byte holds a count less one in its low seven bits. With the top bit set one
// pixel follows to be repeated that often, without it that many pixels as they are. Packets ignore where rows end.
public static class TgaRuns
{
    // Unpacks until `pixels` is full. Throws when the packed data ends before that.
    public static void Unpack(ReadOnlySpan<byte> packed, int bytesPerPixel, Span<byte> pixels)
    {
        int source = 0;
        for (int target = 0; target < pixels.Length;)
        {
            byte lead = packed[source++];
            int length = ((lead & 0x7F) + 1) * bytesPerPixel;

            if ((lead & 0x80) != 0)
            {
                ReadOnlySpan<byte> pixel = packed.Slice(source, bytesPerPixel);
                for (int i = 0; i < length; i += bytesPerPixel) pixel.CopyTo(pixels[(target + i)..]);
                source += bytesPerPixel;
            }
            else
            {
                packed.Slice(source, length).CopyTo(pixels[target..]);
                source += length;
            }
            target += length;
        }
    }
}
