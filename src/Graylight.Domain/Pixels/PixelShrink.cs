namespace Graylight.Domain.Pixels;

// Shrinks a 32-bit picture to fit a box, keeping its shape; each result pixel averages the source pixels it covers,
// at least one row and column since the result is smaller. A picture that fits already comes back as a copy.
public static class PixelShrink
{
    public static byte[] ToFit(ReadOnlySpan<byte> pixels, int width, int height, int maxWidth, int maxHeight,
                               out int fittedWidth, out int fittedHeight)
    {
        double scale = Math.Min(1.0, Math.Min((double)maxWidth / width, (double)maxHeight / height));
        fittedWidth = Math.Max(1, (int)(width * scale));
        fittedHeight = Math.Max(1, (int)(height * scale));
        if (scale == 1.0) return pixels.ToArray();

        byte[] fitted = new byte[fittedWidth * fittedHeight * 4];
        Span<int> sums = stackalloc int[4];
        for (int y = 0; y < fittedHeight; y++)
        {
            int top = y * height / fittedHeight, bottom = (y + 1) * height / fittedHeight;
            for (int x = 0; x < fittedWidth; x++)
            {
                int left = x * width / fittedWidth, right = (x + 1) * width / fittedWidth;

                sums.Clear();
                for (int sourceY = top; sourceY < bottom; sourceY++)
                {
                    ReadOnlySpan<byte> row = pixels.Slice((sourceY * width + left) * 4, (right - left) * 4);
                    for (int i = 0; i < row.Length; i++) sums[i & 3] += row[i];
                }

                int count = (bottom - top) * (right - left);
                for (int channel = 0; channel < 4; channel++)
                    fitted[(y * fittedWidth + x) * 4 + channel] = (byte)((sums[channel] + count / 2) / count);
            }
        }
        return fitted;
    }
}
