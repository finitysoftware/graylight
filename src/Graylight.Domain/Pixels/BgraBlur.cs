namespace Graylight.Domain.Pixels;

// A Gaussian blur of tightly packed 32-bit pixels, each channel on its own. Beyond an edge the image continues with
// its outermost pixels, so the blur does not darken towards the borders.
public static class BgraBlur
{
    // Sigma is in pixels. A Gaussian separates: rows then columns equal the full 2D blur at a fraction of the work.
    public static byte[] Gaussian(ReadOnlySpan<byte> pixels, int width, int height, float sigma)
    {
        float[] kernel = Kernel(sigma);
        int radius = kernel.Length / 2;

        float[] across = new float[pixels.Length];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                for (int k = -radius; k <= radius; k++)
                {
                    int source = (y * width + Math.Clamp(x + k, 0, width - 1)) * 4;
                    int target = (y * width + x) * 4;
                    for (int channel = 0; channel < 4; channel++)
                        across[target + channel] += kernel[k + radius] * pixels[source + channel];
                }
            }
        }

        byte[] blurred = new byte[pixels.Length];
        Span<float> sum = stackalloc float[4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                sum.Clear();
                for (int k = -radius; k <= radius; k++)
                {
                    int source = (Math.Clamp(y + k, 0, height - 1) * width + x) * 4;
                    for (int channel = 0; channel < 4; channel++)
                        sum[channel] += kernel[k + radius] * across[source + channel];
                }

                int target = (y * width + x) * 4;
                for (int channel = 0; channel < 4; channel++)
                    blurred[target + channel] = (byte)MathF.Round(sum[channel]);
            }
        }
        return blurred;
    }

    // Normalised weights out to three sigma either side, where the curve has all but run out.
    static float[] Kernel(float sigma)
    {
        int radius = (int)MathF.Ceiling(sigma * 3f);
        float[] kernel = new float[radius * 2 + 1];
        float total = 0f;
        for (int k = -radius; k <= radius; k++)
            total += kernel[k + radius] = MathF.Exp(-k * k / (2f * sigma * sigma));
        for (int i = 0; i < kernel.Length; i++) kernel[i] /= total;
        return kernel;
    }
}
