using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Graylight.Domain.Colour;

// Converts pixels from an RGB colour space given by three primaries and a tone curve each (Adobe RGB, ProPhoto,
// Display P3) to sRGB: curve to linear light, matrix to sRGB's primaries, sRGB curve back to a byte. Colours outside
// sRGB are clipped per channel. Built once per profile; converting is then safe from several threads at once.
public sealed class SrgbTransform
{
    static readonly byte[] Encoded = EncodingTable(); // sRGB byte per 1/65535 of linear light; a step is at most 1/20 byte.

    static readonly double[][] FromXyz = ColourMatrix.Inverse(ColourMatrix.Columns(Srgb.Primaries)); // XYZ to linear sRGB.

    public static SrgbTransform AdobeRgb { get; } = new( // For an Adobe RGB picture without a profile; curve power 2 + 51/256.
        [Power(563 / 256.0), Power(563 / 256.0), Power(563 / 256.0)],
        ColourMatrix.Multiply(FromXyz, ColourMatrix.Columns(
            [[0.60974, 0.31111, 0.01947], [0.20528, 0.62567, 0.06087], [0.14919, 0.06322, 0.74457]])));

    readonly float[] _red, _green, _blue; // Linear light for each of the 256 values a channel can store.

    readonly Vector128<float> _fromRed, _fromGreen, _fromBlue; // Each primary's share of sRGB blue, green, red.

    SrgbTransform(float[][] linear, double[][] matrix)
    {
        (_red, _green, _blue) = (linear[0], linear[1], linear[2]);
        _fromRed = Column(matrix, 0);
        _fromGreen = Column(matrix, 1);
        _fromBlue = Column(matrix, 2);
    }

    static Vector128<float> Column(double[][] matrix, int column)
        => Vector128.Create((float)matrix[2][column], (float)matrix[1][column], (float)matrix[0][column], 0f);

    // Null when the profile does not describe its colour space this way, or by a curve that is not read here.
    public static SrgbTransform? From(ReadOnlySpan<byte> profile)
    {
        if (IccProfile.Primaries(profile) is not { } primaries
            || Linear(IccProfile.Tag(profile, "rTRC"u8)) is not { } redCurve
            || Linear(IccProfile.Tag(profile, "gTRC"u8)) is not { } greenCurve
            || Linear(IccProfile.Tag(profile, "bTRC"u8)) is not { } blueCurve)
        {
            return null;
        }

        return new SrgbTransform([redCurve, greenCurve, blueCurve],
                                 ColourMatrix.Multiply(FromXyz, ColourMatrix.Columns(primaries)));
    }

    // Converts tightly packed BGRA pixels, alpha unchanged; the destination may be the source's own memory. Tables are
    // read without bounds checks: an index is a byte into 256 entries, or light clamped to 0..1 into 65536. On 24
    // megapixels this takes 85 ms on one thread where the plain loop took 240.
    public void Convert(ReadOnlySpan<byte> bgra, Span<byte> destination)
    {
        ref byte source = ref MemoryMarshal.GetReference(bgra);
        ref byte target = ref MemoryMarshal.GetReference(destination[..bgra.Length]);
        ref float red = ref MemoryMarshal.GetArrayDataReference(_red);
        ref float green = ref MemoryMarshal.GetArrayDataReference(_green);
        ref float blue = ref MemoryMarshal.GetArrayDataReference(_blue);
        ref byte encoded = ref MemoryMarshal.GetArrayDataReference(Encoded);
        Vector128<float> steps = Vector128.Create(65535f);

        for (nint i = 0; i + 4 <= bgra.Length; i += 4)
        {
            Vector128<float> light = _fromBlue * Unsafe.Add(ref blue, Unsafe.Add(ref source, i))
                                   + _fromGreen * Unsafe.Add(ref green, Unsafe.Add(ref source, i + 1))
                                   + _fromRed * Unsafe.Add(ref red, Unsafe.Add(ref source, i + 2));
            Vector128<int> step = Vector128.ConvertToInt32(
                Vector128.Min(Vector128.Max(light, Vector128<float>.Zero), Vector128<float>.One) * steps);

            Unsafe.Add(ref target, i) = Unsafe.Add(ref encoded, step.GetElement(0));
            Unsafe.Add(ref target, i + 1) = Unsafe.Add(ref encoded, step.GetElement(1));
            Unsafe.Add(ref target, i + 2) = Unsafe.Add(ref encoded, step.GetElement(2));
            Unsafe.Add(ref target, i + 3) = Unsafe.Add(ref source, i + 3);
        }
    }

    static byte[] EncodingTable()
    {
        byte[] table = new byte[65536];
        for (int i = 0; i < table.Length; i++) table[i] = (byte)Math.Round(Srgb.FromLinear(i / 65535.0) * 255);
        return table;
    }

    static float[] Power(double exponent)
    {
        float[] linear = new float[256];
        for (int value = 0; value < linear.Length; value++) linear[value] = (float)Math.Pow(value / 255.0, exponent);
        return linear;
    }

    // The curve at each of the 256 stored values; null when the curve cannot be evaluated.
    static float[]? Linear(ReadOnlySpan<byte> curve)
    {
        float[] linear = new float[256];
        for (int value = 0; value < linear.Length; value++)
        {
            linear[value] = (float)IccCurve.Evaluate(curve, value / 255.0);
            if (float.IsNaN(linear[value])) return null;
        }
        return linear;
    }
}
