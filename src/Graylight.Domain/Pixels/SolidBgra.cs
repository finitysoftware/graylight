namespace Graylight.Domain.Pixels;

// A frame's premultiplied RGBA as an opaque Windows BGRA bitmap: premultiplied colours already show see-through
// parts as they look over black, so alpha can simply become 255.
public static class SolidBgra
{
    public static byte[] FromFrame(ReadOnlySpan<byte> rgba)
    {
        byte[] bgra = new byte[rgba.Length];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            bgra[i] = rgba[i + 2];
            bgra[i + 1] = rgba[i + 1];
            bgra[i + 2] = rgba[i];
            bgra[i + 3] = 255;
        }
        return bgra;
    }
}
