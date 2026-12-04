namespace Graylight.Domain.Colour;

// The colour space the viewer shows.
static class Srgb
{
    public static readonly double[][] Primaries = // Red, green, blue as XYZ, adapted to D50 as sRGB profiles state them.
    [
        [0.43607, 0.22249, 0.01392],
        [0.38515, 0.71687, 0.09708],
        [0.14307, 0.06061, 0.71410],
    ];

    // From a stored value to linear light, both between 0 and 1: a straight line in the darks, a power above.
    public static double ToLinear(double stored)
        => stored <= 0.04045 ? stored / 12.92 : Math.Pow((stored + 0.055) / 1.055, 2.4);

    public static double FromLinear(double linear)
        => linear <= 0.0031308 ? linear * 12.92 : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
}
