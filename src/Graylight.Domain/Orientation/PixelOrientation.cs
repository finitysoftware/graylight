namespace Graylight.Domain.Orientation;

// Turns tightly packed 32-bit BGRA pixels upright according to an EXIF orientation, 1 to 8.
public static unsafe class PixelOrientation
{
    // Orientation 1 and any value out of range return the input array itself.
    public static byte[] Apply(byte[] bgra, int width, int height, int orientation)
    {
        if (orientation <= 1 || orientation > 8) return bgra;

        var (turnedWidth, turnedHeight) = TurnedSize(width, height, orientation);
        byte[] result = new byte[bgra.Length];
        fixed (byte* turned = result)
            WriteRows(bgra, width, height, orientation, 0, turnedHeight, (IntPtr)turned, (uint)(turnedWidth * 4));
        return result;
    }

    // The quarter turns, 5 to 8, swap width and height.
    public static (int Width, int Height) TurnedSize(int width, int height, int orientation)
        => orientation is >= 5 and <= 8 ? (height, width) : (width, height);

    // Writes rows of the turned picture, counted from its top, into memory with the given pitch. Rows are independent,
    // so pieces can be turned at once. The per-pixel switch is on a loop-invariant value; the pass is memory-bound.
    public static void WriteRows(byte[] bgra, int width, int height, int orientation, int firstRow, int rowCount,
                                 IntPtr destination, uint rowPitch)
    {
        int w = width, h = height;
        int turnedWidth = TurnedSize(width, height, orientation).Width;

        fixed (byte* sourceBytes = bgra)
        {
            uint* src = (uint*)sourceBytes;
            for (int y = firstRow; y < firstRow + rowCount; y++)
            {
                uint* row = (uint*)((byte*)destination + y * (long)rowPitch);
                for (int x = 0; x < turnedWidth; x++)
                {
                    int sx, sy;
                    switch (orientation)
                    {
                        case 2: sx = w - 1 - x; sy = y;         break; // mirror horizontal
                        case 3: sx = w - 1 - x; sy = h - 1 - y; break; // rotate 180
                        case 4: sx = x;         sy = h - 1 - y; break; // mirror vertical
                        case 5: sx = y;         sy = x;         break; // transpose
                        case 6: sx = y;         sy = h - 1 - x; break; // rotate 90 CW
                        case 7: sx = w - 1 - y; sy = h - 1 - x; break; // transverse
                        default: sx = w - 1 - y; sy = x;        break; // 8: rotate 90 CCW
                    }
                    row[x] = src[(long)sy * w + sx];
                }
            }
        }
    }
}
