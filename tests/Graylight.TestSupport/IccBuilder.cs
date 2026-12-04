using System.Text;

namespace Graylight.TestSupport;

// Builds small RGB ICC profiles by hand (three primaries and a tone curve), so a test knows exactly what one says.
// Primaries are red, green and blue as XYZ under the D50 profile white.
public static class IccBuilder
{
    public static readonly double[][] Srgb = [[0.4360, 0.2225, 0.0139], [0.3851, 0.7169, 0.0971], [0.1431, 0.0606, 0.7141]];
    public static readonly double[][] AdobeRgb = [[0.6097, 0.3111, 0.0195], [0.2053, 0.6257, 0.0609], [0.1492, 0.0632, 0.7446]];

    public static readonly double[][] RedAndGreenSwapped = [Srgb[1], Srgb[0], Srgb[2]]; // Its conversion cannot be missed.

    // The colour space is the header's data colour space field. Parametric curves came with ICC version 4, and WIC
    // accepts them only in a profile that claims it. Without a description given, the profile is named "test".
    public static byte[] Profile(double[][] primaries, byte[] curve, string colourSpace = "RGB ", int version = 2,
                                 byte[]? description = null)
        => Profile(primaries, [curve, curve, curve], colourSpace, version, description);

    public static byte[] Profile(double[][] primaries, byte[][] curves, string colourSpace = "RGB ", int version = 2,
                                 byte[]? description = null)
    {
        description ??= [.. "desc"u8, 0, 0, 0, 0, .. BigEndian(5), .. "test\0"u8, .. new byte[4 + 4 + 2 + 1 + 67]];
        byte[] copyright = [.. "text"u8, 0, 0, 0, 0, .. "none\0"u8];

        return Assemble(colourSpace, version,
        [
            ("desc", description), ("cprt", copyright), ("wtpt", Xyz([0.9642, 1.0, 0.8249])),
            ("rXYZ", Xyz(primaries[0])), ("gXYZ", Xyz(primaries[1])), ("bXYZ", Xyz(primaries[2])),
            ("rTRC", curves[0]), ("gTRC", curves[1]), ("bTRC", curves[2]),
        ]);
    }

    // A version 4 description: a record per text, each naming its language and where its UTF-16 text lies.
    public static byte[] MultiLanguage(params string[] texts)
    {
        using var tag = new MemoryStream();
        tag.Write([.. "mluc"u8, 0, 0, 0, 0, .. BigEndian(texts.Length), .. BigEndian(12)]);
        int offset = 16 + 12 * texts.Length;
        foreach (string text in texts)
        {
            tag.Write([.. "enUS"u8, .. BigEndian(text.Length * 2), .. BigEndian(offset)]);
            offset += text.Length * 2;
        }
        foreach (string text in texts) tag.Write(Encoding.BigEndianUnicode.GetBytes(text));
        return tag.ToArray();
    }

    // A valid header with an empty tag table.
    public static byte[] WithoutTags() => Assemble("RGB ", 2, []);

    // A curv tag with one entry is a plain power, stored as 8.8 fixed point.
    public static byte[] Gamma(double gamma)
    {
        int fixedPoint = (int)Math.Round(gamma * 256);
        return [.. "curv"u8, 0, 0, 0, 0, .. BigEndian(1), (byte)(fixedPoint >> 8), (byte)fixedPoint];
    }

    // A curv tag with no entries stands for the identity.
    public static byte[] Straight() => Table();

    // A curve given by its values, from 0 to 1, at evenly spaced inputs.
    public static byte[] Table(params double[] values)
    {
        var curve = new List<byte>([.. "curv"u8, 0, 0, 0, 0, .. BigEndian(values.Length)]);
        foreach (double value in values)
        {
            int stored = (int)Math.Round(value * 65535);
            curve.AddRange([(byte)(stored >> 8), (byte)stored]);
        }
        return curve.ToArray();
    }

    // The sRGB curve as a table, the way older profiles store it; one entry can be given a false value.
    public static byte[] SrgbTable(int entries, int? falseEntry = null)
        => Table(Enumerable.Range(0, entries)
            .Select(i => i == falseEntry ? 1.0 : SrgbToLinear(i / (entries - 1.0))).ToArray());

    // A para tag: the spec's function type number and its parameters.
    public static byte[] Formula(int kind, params double[] parameters)
        => [.. "para"u8, 0, 0, 0, 0, 0, (byte)kind, 0, 0, .. parameters.SelectMany(Fixed)];

    // The sRGB curve as newer profiles store it: a power above a threshold, a straight line below.
    public static byte[] SrgbFormula() => Formula(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045);

    // Inserts an APP2 ICC_PROFILE segment behind the first segment, which begins at byte 2 and states its length at 4.
    public static byte[] InJpeg(byte[] jpeg, byte[] profile)
    {
        int behindFirstSegment = 4 + (jpeg[4] << 8 | jpeg[5]);
        int length = 2 + 12 + 2 + profile.Length;
        byte[] segment = [0xFF, 0xE2, (byte)(length >> 8), (byte)length, .. "ICC_PROFILE\0"u8, 1, 1, .. profile];
        return [.. jpeg[..behindFirstSegment], .. segment, .. jpeg[behindFirstSegment..]];
    }

    static double SrgbToLinear(double value)
        => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    // A header of 128 bytes, a table that says where each tag lies, and the tags, each padded to four bytes.
    static byte[] Assemble(string colourSpace, int version, (string Name, byte[] Data)[] tags)
    {
        int tagsStart = 128 + 4 + 12 * tags.Length;
        using var table = new MemoryStream();
        using var data = new MemoryStream();
        table.Write(BigEndian(tags.Length));
        foreach (var (name, bytes) in tags)
        {
            table.Write(Encoding.ASCII.GetBytes(name));
            table.Write(BigEndian(tagsStart + (int)data.Length));
            table.Write(BigEndian(bytes.Length));
            data.Write(bytes);
            data.Write(new byte[(4 - bytes.Length % 4) % 4]);
        }

        byte[] header = new byte[128];
        BigEndian(tagsStart + (int)data.Length).CopyTo(header, 0);
        header[8] = (byte)version;
        Encoding.ASCII.GetBytes("mntr" + colourSpace + "XYZ ").CopyTo(header, 12);
        new byte[] { 0x07, 0xD0, 0, 1, 0, 1 }.CopyTo(header, 24);       // made on 1 January 2000
        "acsp"u8.CopyTo(header.AsSpan(36));
        Xyz([0.9642, 1.0, 0.8249]).AsSpan(8).CopyTo(header.AsSpan(68)); // the white all profiles are stated under
        return [.. header, .. table.ToArray(), .. data.ToArray()];
    }

    static byte[] Xyz(double[] xyz) => [.. "XYZ "u8, 0, 0, 0, 0, .. Fixed(xyz[0]), .. Fixed(xyz[1]), .. Fixed(xyz[2])];

    // s15Fixed16: sixteen bits behind the point.
    static byte[] Fixed(double value) => BigEndian((int)Math.Round(value * 65536));

    static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
}
