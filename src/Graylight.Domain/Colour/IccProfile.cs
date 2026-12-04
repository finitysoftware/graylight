using System.Buffers.Binary;
using System.Text;

namespace Graylight.Domain.Colour;

// Reads an ICC profile: a 128-byte header, a tag table of 12-byte entries (name, offset, size), and the tags. An RGB
// colour space is usually described by six tags: three primaries as XYZ coordinates and a tone curve for each.
public static class IccProfile
{
    const int HeaderBytes = 128;

    const double PrimaryTolerance = 0.002; // sRGB profiles differ in the fourth decimal; other spaces are hundredths away.
    const double CurveTolerance = 0.001;

    // True for an RGB colour space other than sRGB. False for sRGB (most profiles; converting changes nothing), for
    // CMYK or grey profiles, and for bytes that are no profile. Unrecognised sRGB counts as other: slower, never wrong.
    public static bool NeedsConversionToSrgb(ReadOnlySpan<byte> profile)
    {
        if (profile.Length < HeaderBytes + 4
            || !profile.Slice(36, 4).SequenceEqual("acsp"u8)
            || !profile.Slice(16, 4).SequenceEqual("RGB "u8))
        {
            return false;
        }

        bool isSrgb = HasPrimary(profile, "rXYZ"u8, Srgb.Primaries[0]) && HasSrgbCurve(profile, "rTRC"u8)
                   && HasPrimary(profile, "gXYZ"u8, Srgb.Primaries[1]) && HasSrgbCurve(profile, "gTRC"u8)
                   && HasPrimary(profile, "bXYZ"u8, Srgb.Primaries[2]) && HasSrgbCurve(profile, "bTRC"u8);
        return !isSrgb;
    }

    // The profile's name. Version 2 states it as "desc", four reserved bytes, the length and ASCII text ending in a
    // zero; version 4 as "mluc", four reserved bytes, a count and size of records, then records of a language, the
    // length and the offset of a UTF-16 text. Null when the profile names itself nowhere it can be read.
    public static string? Description(ReadOnlySpan<byte> profile)
    {
        ReadOnlySpan<byte> tag = Tag(profile, "desc"u8);

        if (tag.Length >= 12 && tag.StartsWith("desc"u8))
        {
            long length = U32(tag, 8);
            return 12 + length <= tag.Length ? Encoding.ASCII.GetString(tag.Slice(12, (int)length)).TrimEnd('\0') : null;
        }

        if (tag.Length >= 28 && tag.StartsWith("mluc"u8))
        {
            long length = U32(tag, 20), offset = U32(tag, 24);
            return offset + length <= tag.Length
                ? Encoding.BigEndianUnicode.GetString(tag.Slice((int)offset, (int)length))
                : null;
        }

        return null;
    }

    // The profile's red, green and blue primaries; null when it does not state all three.
    internal static double[][]? Primaries(ReadOnlySpan<byte> profile)
        => Primary(profile, "rXYZ"u8) is { } red && Primary(profile, "gXYZ"u8) is { } green
           && Primary(profile, "bXYZ"u8) is { } blue
            ? [red, green, blue]
            : null;

    // Null when the profile does not state it. Stored as "XYZ ", four reserved bytes, and three fixed-point numbers.
    static double[]? Primary(ReadOnlySpan<byte> profile, ReadOnlySpan<byte> name)
    {
        ReadOnlySpan<byte> primary = Tag(profile, name);
        return primary.Length < 20 ? null : [Fixed(primary, 8), Fixed(primary, 12), Fixed(primary, 16)];
    }

    // Empty when the profile has no such tag, or the table points outside it.
    internal static ReadOnlySpan<byte> Tag(ReadOnlySpan<byte> profile, ReadOnlySpan<byte> name)
    {
        if (profile.Length < HeaderBytes + 4) return default;

        long count = U32(profile, HeaderBytes);
        for (int entry = HeaderBytes + 4; count-- > 0 && entry + 12 <= profile.Length; entry += 12)
        {
            if (!profile.Slice(entry, 4).SequenceEqual(name)) continue;

            long offset = U32(profile, entry + 4), size = U32(profile, entry + 8);
            return offset + size <= profile.Length ? profile.Slice((int)offset, (int)size) : default;
        }
        return default;
    }

    static bool HasPrimary(ReadOnlySpan<byte> profile, ReadOnlySpan<byte> name, double[] expected)
    {
        if (Primary(profile, name) is not { } primary) return false;

        for (int i = 0; i < 3; i++)
        {
            if (Math.Abs(primary[i] - expected[i]) > PrimaryTolerance) return false;
        }
        return true;
    }

    // The curve is compared with sRGB's in the darks and in the middle: no other curve in use meets it in both.
    static bool HasSrgbCurve(ReadOnlySpan<byte> profile, ReadOnlySpan<byte> name)
    {
        ReadOnlySpan<byte> curve = Tag(profile, name);
        return IsSrgbAt(curve, 0.1) && IsSrgbAt(curve, 0.5);
    }

    static bool IsSrgbAt(ReadOnlySpan<byte> curve, double input)
        => Math.Abs(IccCurve.Evaluate(curve, input) - Srgb.ToLinear(input)) <= CurveTolerance;

    static long U32(ReadOnlySpan<byte> bytes, int position) => BinaryPrimitives.ReadUInt32BigEndian(bytes[position..]);

    // ICC s15Fixed16: a signed number with sixteen bits behind the point.
    internal static double Fixed(ReadOnlySpan<byte> bytes, int position)
        => BinaryPrimitives.ReadInt32BigEndian(bytes[position..]) / 65536.0;
}
