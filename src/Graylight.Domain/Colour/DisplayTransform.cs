namespace Graylight.Domain.Colour;

// The numbers that make sRGB pixels look right on a monitor with wider primaries, where unchanged they come out too
// saturated: sRGB to linear light, a matrix to the monitor's primaries, then backwards through the monitor's curves.
// Worked out once per monitor profile; the pixel shader does the arithmetic.
public sealed class DisplayTransform
{
    public const int Steps = 256; // Per curve, even in cube root of light; interpolated, off by under 1/100 of a byte.

    public float[] Mix { get; } // Row by row, linear sRGB red, green and blue into the monitor's linear ones.

    public float[] Stored { get; } // Per step, what the monitor stores for that much light of its red, green and blue.

    DisplayTransform(float[] mix, float[] stored) => (Mix, Stored) = (mix, stored);

    // Null for an sRGB monitor, which needs nothing done, and for a profile not described by three primaries and
    // curves read here; its pixels are then left as they are.
    public static DisplayTransform? From(ReadOnlySpan<byte> profile)
    {
        if (!IccProfile.NeedsConversionToSrgb(profile) || IccProfile.Primaries(profile) is not { } primaries)
            return null;

        float[] stored = new float[Steps * 3];
        for (int channel = 0; channel < 3; channel++)
        {
            ReadOnlySpan<byte> curve = IccProfile.Tag(profile, channel == 0 ? "rTRC"u8 : channel == 1 ? "gTRC"u8 : "bTRC"u8);
            if (double.IsNaN(IccCurve.Evaluate(curve, 1))) return null;

            for (int step = 0; step < Steps; step++)
            {
                double root = step / (Steps - 1.0);
                stored[step * 3 + channel] = (float)Backwards(curve, root * root * root);
            }
        }

        double[][] mix = ColourMatrix.Multiply(ColourMatrix.Inverse(ColourMatrix.Columns(primaries)),
                                               ColourMatrix.Columns(Srgb.Primaries));
        return new DisplayTransform([.. mix.SelectMany(row => row).Select(value => (float)value)], stored);
    }

    // The value the curve turns into the given light, found by bisection since a curve only rises; 24 halvings are
    // finer than a float can tell apart.
    static double Backwards(ReadOnlySpan<byte> curve, double light)
    {
        double low = 0, high = 1;
        for (int i = 0; i < 24; i++)
        {
            double middle = (low + high) / 2;
            if (IccCurve.Evaluate(curve, middle) < light) low = middle;
            else high = middle;
        }
        return (low + high) / 2;
    }
}
