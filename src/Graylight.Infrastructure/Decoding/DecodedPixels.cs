using System.Runtime.InteropServices;

namespace Graylight.Infrastructure.Decoding;

// A destination of the viewer's own for pictures that must be read again after decoding (colour conversion, thumbnail
// cropping); the caller's memory is a mapped upload buffer, which is write-only.
sealed class DecodedPixels
{
    public byte[] Pixels { get; private set; } = []; // Tightly packed BGRA; empty until a decoder has asked for the memory.

    // The array is pinned so a decoder can write into it through a pointer like any other destination.
    public (IntPtr Destination, uint RowPitch) Provide(int width, int height)
    {
        Pixels = GC.AllocateUninitializedArray<byte>(checked(width * height * 4), pinned: true);
        return (Marshal.UnsafeAddrOfPinnedArrayElement(Pixels, 0), (uint)(width * 4));
    }
}
