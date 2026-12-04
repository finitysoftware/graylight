using System.Runtime.InteropServices;
using Graylight.Infrastructure.Decoding;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Platform;

// A picture as a clipboard bitmap (CF_DIBV5): 32-bit BGRA with alpha in sRGB, the rows from the bottom up as every
// reader of a DIB expects. It is decoded straight into the clipboard's memory, so a large picture is never held twice.
static unsafe class ClipboardBitmap
{
    public const uint Format = 17; // CF_DIBV5

    const uint BI_BITFIELDS = 3;
    const uint LCS_sRGB = 0x73524742;

    // Movable memory for the clipboard to own; zero when the file does not decode or the memory is not there, so a
    // paste gets nothing rather than ending the program. A decoder that fails after asking for the memory hands over
    // to the next one, which asks again.
    public static IntPtr Decode(string path)
    {
        IntPtr block = IntPtr.Zero, header = IntPtr.Zero;
        try
        {
            ImageDecoder.DecodeToBgraDestination(path, (width, height) =>
            {
                Free(block);
                (block, header) = Allocate(width, height);
                return (header + sizeof(BITMAPV5HEADER), (uint)width * 4);
            }, out int width, out int height);

            FlipRows((byte*)header + sizeof(BITMAPV5HEADER), width * 4, height);
            GlobalUnlock(block);
            return block;
        }
        catch (Exception)
        {
            Free(block);
            return IntPtr.Zero;
        }
    }

    // Locked, with the header written.
    static (IntPtr Block, IntPtr Header) Allocate(int width, int height)
    {
        nuint pixelBytes = checked((nuint)width * 4 * (nuint)height);
        IntPtr block = GlobalAlloc(GMEM_MOVEABLE, checked((nuint)sizeof(BITMAPV5HEADER) + pixelBytes));
        if (block == IntPtr.Zero) throw new OutOfMemoryException();

        IntPtr header = GlobalLock(block);
        *(BITMAPV5HEADER*)header = new BITMAPV5HEADER
        {
            Size = (uint)sizeof(BITMAPV5HEADER),
            Width = width,
            Height = height, // positive: from the bottom up
            Planes = 1,
            BitCount = 32,
            Compression = BI_BITFIELDS,
            SizeImage = checked((uint)pixelBytes),
            RedMask = 0x00FF0000,
            GreenMask = 0x0000FF00,
            BlueMask = 0x000000FF,
            AlphaMask = 0xFF000000,
            ColourSpace = LCS_sRGB,
        };
        return (block, header);
    }

    static void Free(IntPtr block)
    {
        if (block == IntPtr.Zero) return;

        GlobalUnlock(block);
        GlobalFree(block);
    }

    // The decoders write from the top down.
    static void FlipRows(byte* pixels, int rowBytes, int height)
    {
        byte[] swap = new byte[rowBytes];
        for (int top = 0, bottom = height - 1; top < bottom; top++, bottom--)
        {
            var upper = new Span<byte>(pixels + (long)top * rowBytes, rowBytes);
            var lower = new Span<byte>(pixels + (long)bottom * rowBytes, rowBytes);
            upper.CopyTo(swap);
            lower.CopyTo(upper);
            swap.CopyTo(lower);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPV5HEADER
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
        public uint RedMask;
        public uint GreenMask;
        public uint BlueMask;
        public uint AlphaMask;
        public uint ColourSpace;
        public fixed int Endpoints[9];
        public uint GammaRed;
        public uint GammaGreen;
        public uint GammaBlue;
        public uint Intent;
        public uint ProfileData;
        public uint ProfileSize;
        public uint Reserved;
    }
}
