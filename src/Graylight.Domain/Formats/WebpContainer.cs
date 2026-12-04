using System.Buffers.Binary;

namespace Graylight.Domain.Formats;

// Sniffs a WebP before decoding and finds its colour profile. The container (RFC 9649) is "RIFF", a 32-bit size and
// "WEBP", then the first chunk; "VP8 " or "VP8L" is a still image, and only an extended "VP8X" can hold an animation.
// Bytes that do not parse answer false; nothing here throws.
public static class WebpContainer
{
    public const int SniffLength = 21; // Reaches through the VP8X flags byte at offset 20.

    const int ProfileChunk = 12 + 8 + 10; // "ICCP", when present, directly follows the header and the fixed-size "VP8X".

    // Null when the file has none or ends before the profile does. A chunk is a four-letter name, a little-endian
    // length and that many bytes.
    public static byte[]? Profile(ReadOnlySpan<byte> file)
    {
        if (file.Length < ProfileChunk + 8 || !file[ProfileChunk..].StartsWith("ICCP"u8)) return null;

        long length = BinaryPrimitives.ReadUInt32LittleEndian(file[(ProfileChunk + 4)..]);
        return ProfileChunk + 8 + length <= file.Length ? file.Slice(ProfileChunk + 8, (int)length).ToArray() : null;
    }

    // Bit 1 of the VP8X flags marks an animation. Bytes 4 to 7 are the payload size and 16 to 19 the first chunk's.
    public static bool IsAnimated(ReadOnlySpan<byte> header)
    {
        const byte AnimationFlag = 0x02;
        return header.Length >= SniffLength && header.StartsWith("RIFF"u8) && header.Slice(8, 4).SequenceEqual("WEBP"u8)
            && header.Slice(12, 4).SequenceEqual("VP8X"u8) && (header[20] & AnimationFlag) != 0;
    }
}
