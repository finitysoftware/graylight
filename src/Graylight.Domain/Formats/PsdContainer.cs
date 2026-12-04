using System.Buffers.Binary;

namespace Graylight.Domain.Formats;

// How the channels of a Photoshop file make up a colour.
public enum PsdColour { Grayscale, Rgb, Cmyk }

// What showing a Photoshop file's merged picture needs. Channels beyond the colour's are alpha and spot channels.
public sealed record PsdLayout(
    int Width, int Height, int Channels, int BytesPerSample, PsdColour Colour,
    bool IsLarge, bool IsPacked, long DataOffset, byte[]? Thumbnail, byte[]? Profile)
{
    public int ColourChannels => Colour switch
    {
        PsdColour.Grayscale => 1,
        PsdColour.Rgb => 3,
        _ => 4,
    };
}

// Reads a PSD or PSB: a header, three length-prefixed sections (colour mode data, image resources, layers and masks),
// then the merged picture, channel after channel. Only that picture is shown, so the layers are skipped. Big-endian.
public static class PsdContainer
{
    const int ThumbnailResource = 1036, ProfileResource = 1039;
    const int ThumbnailHeaderBytes = 28; // The description ahead of the thumbnail's JPEG data.

    // Null when the stream is no Photoshop file or one not decoded here: 32-bit samples, Lab, indexed or bitmap colour,
    // a zip-compressed merged picture. Needs a seekable stream. The header is "8BPS", version, six reserved bytes,
    // channels, height, width, depth, colour mode. PSB widens only the layer section's length ahead of the picture.
    // Compression 0 stores the samples as they are, 1 packs each row with PackBits.
    public static PsdLayout? Read(Stream stream)
    {
        try
        {
            Span<byte> header = stackalloc byte[26];
            stream.Position = 0;
            stream.ReadExactly(header);
            if (!header.StartsWith("8BPS"u8)) return null;

            int version = BinaryPrimitives.ReadUInt16BigEndian(header[4..]);
            int channels = BinaryPrimitives.ReadUInt16BigEndian(header[12..]);
            uint height = BinaryPrimitives.ReadUInt32BigEndian(header[14..]);
            uint width = BinaryPrimitives.ReadUInt32BigEndian(header[18..]);
            int depth = BinaryPrimitives.ReadUInt16BigEndian(header[22..]);
            PsdColour? colour = BinaryPrimitives.ReadUInt16BigEndian(header[24..]) switch
            {
                1 or 8 => PsdColour.Grayscale, // grayscale, and a duotone by its one plate
                3 => PsdColour.Rgb,
                4 => PsdColour.Cmyk,
                _ => null,
            };
            if (version is not (1 or 2) || colour is null || depth is not (8 or 16)
                || width is 0 or > int.MaxValue || height is 0 or > int.MaxValue)
            {
                return null;
            }
            bool large = version == 2;

            long colourModeEnd = U32(stream) + stream.Position;
            if (colourModeEnd > stream.Length) return null;
            stream.Position = colourModeEnd;

            long resourcesEnd = U32(stream) + stream.Position;
            if (resourcesEnd > stream.Length) return null;
            ReadResources(stream, resourcesEnd, out byte[]? thumbnail, out byte[]? profile);
            stream.Position = resourcesEnd;

            ulong layers = large ? U64(stream) : U32(stream);
            if (layers > (ulong)(stream.Length - stream.Position)) return null;
            stream.Position += (long)layers;

            int compression = U16(stream);
            var layout = new PsdLayout((int)width, (int)height, channels, depth / 8, colour.Value,
                                       large, compression == 1, stream.Position, thumbnail, profile);
            return compression <= 1 && channels >= layout.ColourChannels ? layout : null;
        }
        catch (EndOfStreamException)
        {
            return null;
        }
    }

    // Resource blocks are "8BIM", an id, a Pascal name and length-prefixed data, name and data each padded to even
    // length. The thumbnail's JPEG lies behind a description; the profile is the whole data.
    static void ReadResources(Stream stream, long end, out byte[]? thumbnail, out byte[]? profile)
    {
        thumbnail = profile = null;

        Span<byte> signature = stackalloc byte[4];
        while (stream.Position + 12 <= end)
        {
            stream.ReadExactly(signature);
            if (!signature.SequenceEqual("8BIM"u8)) return;

            int id = U16(stream);
            int nameLength = stream.ReadByte();
            stream.Position += nameLength + (nameLength + 1) % 2;
            long size = U32(stream);
            long next = stream.Position + size + size % 2;
            if (next > end) return; // a damaged file

            if (id == ThumbnailResource && size > ThumbnailHeaderBytes)
            {
                thumbnail = new byte[size - ThumbnailHeaderBytes];
                stream.Position += ThumbnailHeaderBytes;
                stream.ReadExactly(thumbnail);
            }
            else if (id == ProfileResource)
            {
                profile = new byte[size];
                stream.ReadExactly(profile);
            }
            stream.Position = next;
        }
    }

    static int U16(Stream stream)
    {
        Span<byte> bytes = stackalloc byte[2];
        stream.ReadExactly(bytes);
        return BinaryPrimitives.ReadUInt16BigEndian(bytes);
    }

    static uint U32(Stream stream)
    {
        Span<byte> bytes = stackalloc byte[4];
        stream.ReadExactly(bytes);
        return BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }

    static ulong U64(Stream stream)
    {
        Span<byte> bytes = stackalloc byte[8];
        stream.ReadExactly(bytes);
        return BinaryPrimitives.ReadUInt64BigEndian(bytes);
    }
}
