using System.Runtime.InteropServices;

namespace Graylight.TestSupport;

// Unmanaged memory handed to a decoder the way the renderer hands out an upload buffer: rows may be wider than the
// pixels they hold. Pixels() reads the rows back at that pitch, so it only matches when the decoder honoured it.
public sealed class PixelDestination(int rowPadding = 0) : IDisposable
{
    IntPtr _memory;
    int _width, _height;

    int Pitch => _width * 4 + rowPadding;

    public (IntPtr Destination, uint RowPitch) Provide(int width, int height)
    {
        Marshal.FreeHGlobal(_memory);
        _width = width;
        _height = height;
        _memory = Marshal.AllocHGlobal(Pitch * height);
        return (_memory, (uint)Pitch);
    }

    public byte[] Pixels()
    {
        byte[] pixels = new byte[_width * 4 * _height];
        for (int y = 0; y < _height; y++)
            Marshal.Copy(_memory + y * Pitch, pixels, y * _width * 4, _width * 4);
        return pixels;
    }

    public void Dispose() => Marshal.FreeHGlobal(_memory);
}
