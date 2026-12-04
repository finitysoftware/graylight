using System.Buffers.Binary;

namespace Graylight.Domain.Colour;

// The tone curve of an ICC profile: how a stored value becomes linear light, stored as samples or as a formula.
public static class IccCurve
{
    // The curve at an input between 0 and 1; NaN for a kind of curve not read here or one whose bytes end early.
    // "curv": no entry is a straight line, one is a power with eight bits behind the point, more are evenly spaced
    // samples read between the nearest two. "para": kind 0 is x^g; kind 3 is (a·x + b)^g from d up and c·x below,
    // which is how sRGB is defined; kind 4 adds offsets e and f to the two parts.
    public static double Evaluate(ReadOnlySpan<byte> curve, double input)
    {
        if (curve.StartsWith("curv"u8) && curve.Length >= 12)
        {
            long entries = BinaryPrimitives.ReadUInt32BigEndian(curve[8..]);
            if (curve.Length < 12 + entries * 2) return double.NaN;

            if (entries == 0) return input;
            if (entries == 1) return Math.Pow(input, U16(curve, 12) / 256.0);

            double position = input * (entries - 1);
            int below = Math.Min((int)position, (int)entries - 2);
            double low = U16(curve, 12 + below * 2), high = U16(curve, 14 + below * 2);
            return (low + (high - low) * (position - below)) / 65535;
        }

        if (curve.StartsWith("para"u8) && curve.Length >= 12)
        {
            int kind = U16(curve, 8);
            int parameters = kind switch { 0 => 1, 3 => 5, 4 => 7, _ => 0 };
            if (parameters == 0 || curve.Length < 12 + parameters * 4) return double.NaN;

            double g = IccProfile.Fixed(curve, 12);
            if (kind == 0) return Math.Pow(input, g);

            double a = IccProfile.Fixed(curve, 16), b = IccProfile.Fixed(curve, 20);
            double c = IccProfile.Fixed(curve, 24), d = IccProfile.Fixed(curve, 28);
            double e = kind == 4 ? IccProfile.Fixed(curve, 32) : 0, f = kind == 4 ? IccProfile.Fixed(curve, 36) : 0;
            return input >= d ? Math.Pow(a * input + b, g) + e : c * input + f;
        }

        return double.NaN;
    }

    static int U16(ReadOnlySpan<byte> bytes, int position) => BinaryPrimitives.ReadUInt16BigEndian(bytes[position..]);
}
