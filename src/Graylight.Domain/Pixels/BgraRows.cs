namespace Graylight.Domain.Pixels;

// Tightly packed 32-bit BGRA rows written into memory whose rows start rowPitch bytes apart, the layout of a GPU upload
// buffer. The destination is only ever written, front to back: upload memory is write-combined and slow to read.
public static unsafe class BgraRows
{
    public static void Copy(ReadOnlySpan<byte> pixels, int width, int height, IntPtr destination, uint rowPitch)
    {
        int rowBytes = width * 4;
        for (int y = 0; y < height; y++)
        {
            pixels.Slice(y * rowBytes, rowBytes)
                .CopyTo(new Span<byte>((byte*)destination + y * (long)rowPitch, rowBytes));
        }
    }
}
