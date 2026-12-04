using Vortice.Direct3D12;

namespace Graylight.Desktop.Loading;

sealed record GpuImage(string Path, ID3D12Resource Texture, int SrvSlot, int Width, int Height)
{
    public long Bytes => BytesFor(Width, Height);

    // BGRA, plus mip levels that add a third.
    public static long BytesFor(int width, int height) => (long)width * height * 4 * 4 / 3;
}
