using System.Buffers.Binary;
using Graylight.Domain.Formats;

namespace Graylight.Infrastructure.Decoding;

// Shows a PSD or PSB by the merged picture at its end; layers are not read. The file stores whole channels one after
// another, so each colour channel gets its own stream moving front to back, and only one row per channel is in memory
// whatever the file size. A document with a non-sRGB profile is decoded into memory first and converted from there.
static unsafe class PsdDecoder
{
    public static IReadOnlyList<string> Extensions { get; } = [".psd", ".psb"];

    public static bool HandlesExtension(string extension)
        => Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);

    public static void DecodeToBgraDestination(string path, BgraDestinationProvider getDestination,
                                               out int width, out int height)
    {
        PsdLayout layout = ReadLayout(path);
        width = layout.Width;
        height = layout.Height;
        if (ConversionFor(layout) is not { } conversion)
        {
            DecodeAsStored(path, layout, getDestination);
            return;
        }

        var decoded = new DecodedPixels();
        DecodeAsStored(path, layout, decoded.Provide);
        var (destination, rowPitch) = getDestination(width, height);
        conversion.ConvertInto(decoded.Pixels, width, height, destination, rowPitch);
    }

    // Without colour conversion. Each stream starts behind all rows of the channels before it; if the last channel's
    // rows would end past the file's end, the file is damaged.
    static void DecodeAsStored(string path, PsdLayout layout, BgraDestinationProvider getDestination)
    {
        int width = layout.Width, height = layout.Height;
        int rowBytes = width * layout.BytesPerSample;
        int[] packedLengths = layout.IsPacked ? ReadPackedLengths(path, layout) : [];

        var channels = new FileStream[layout.ColourChannels];
        try
        {
            long position = layout.DataOffset + PackedLengthsBytes(layout);
            for (int c = 0; c < channels.Length; c++)
            {
                channels[c] = Open(path);
                channels[c].Position = position;
                for (int y = 0; y < height; y++)
                    position += layout.IsPacked ? packedLengths[c * height + y] : rowBytes;
            }
            if (position > channels[0].Length) throw new EndOfStreamException();

            var (destination, rowPitch) = getDestination(width, height);
            byte[] rows = new byte[channels.Length * rowBytes];
            byte[] packed = new byte[layout.IsPacked ? packedLengths.Max() : 0];

            for (int y = 0; y < height; y++)
            {
                for (int c = 0; c < channels.Length; c++)
                {
                    Span<byte> row = rows.AsSpan(c * rowBytes, rowBytes);
                    if (layout.IsPacked)
                    {
                        Span<byte> packedRow = packed.AsSpan(0, packedLengths[c * height + y]);
                        channels[c].ReadExactly(packedRow);
                        PackBits.Unpack(packedRow, row);
                    }
                    else
                    {
                        channels[c].ReadExactly(row);
                    }
                }
                PsdPixels.WriteBgraRow(layout, rows, new Span<byte>((byte*)destination + y * (long)rowPitch, width * 4));
            }
        }
        finally
        {
            foreach (FileStream? channel in channels) channel?.Dispose();
        }
    }

    // Cut from the small JPEG thumbnail Photoshop embeds; only a file without one is decoded in full. The JPEG is in
    // the document's colour space but carries no profile, so the document's profile is applied to it.
    public static byte[] DecodeSquareBgra(string path, int size)
    {
        PsdLayout layout = ReadLayout(path);
        if (layout.Thumbnail is not { } jpeg) return WicDecoder.SquareOfFullDecode(path, DecodeToBgraDestination, size);

        byte[] square = WicDecoder.DecodeSquareBgra(jpeg, size);
        ConversionFor(layout)?.ConvertInPlace(square, size, size);
        return square;
    }

    // Null when the colours are already sRGB.
    static SrgbConversion? ConversionFor(PsdLayout layout)
        => layout.Profile is { } profile ? SrgbConversion.For(profile) : null;

    static PsdLayout ReadLayout(string path)
    {
        using FileStream file = Open(path);
        return PsdContainer.Read(file) ?? throw new InvalidOperationException("Not a Photoshop file this viewer decodes.");
    }

    // A packed picture starts with a table of every channel's row lengths, 2 bytes each (4 in PSB); the colour
    // channels come first and are the only ones read. The table and its rows lie past DataOffset, so any length
    // larger than the rest of the file means damage.
    static int[] ReadPackedLengths(string path, PsdLayout layout)
    {
        using FileStream file = Open(path);
        long left = file.Length - layout.DataOffset;
        int entryBytes = PackedLengthBytes(layout);
        long tableBytes = (long)layout.ColourChannels * layout.Height * entryBytes;
        if (tableBytes > left) throw new EndOfStreamException();

        byte[] table = new byte[tableBytes];
        file.Position = layout.DataOffset;
        file.ReadExactly(table);

        int[] lengths = new int[table.Length / entryBytes];
        for (int i = 0; i < lengths.Length; i++)
        {
            ReadOnlySpan<byte> entry = table.AsSpan(i * entryBytes, entryBytes);
            long length = layout.IsLarge
                ? BinaryPrimitives.ReadUInt32BigEndian(entry)
                : BinaryPrimitives.ReadUInt16BigEndian(entry);
            lengths[i] = length <= Math.Min(left, int.MaxValue) ? (int)length : throw new EndOfStreamException();
        }
        return lengths;
    }

    static long PackedLengthsBytes(PsdLayout layout)
        => layout.IsPacked ? (long)layout.Channels * layout.Height * PackedLengthBytes(layout) : 0;

    static int PackedLengthBytes(PsdLayout layout) => layout.IsLarge ? 4 : 2;

    // A larger buffer, because each channel stream reads a row at a time.
    static FileStream Open(string path) => ImageFile.Open(path, bufferSize: 1 << 16);
}
