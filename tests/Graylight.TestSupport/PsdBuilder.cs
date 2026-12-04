using System.Buffers.Binary;
using System.Text;

namespace Graylight.TestSupport;

// Builds small Photoshop files by hand: a header, three sections the viewer steps over (colour mode data, image
// resources, layers) and the merged picture, one channel after another.
public sealed class PsdBuilder(int width, int height)
{
    public const int Grayscale = 1, Rgb = 3, Cmyk = 4, Duotone = 8, Lab = 9;

    int _mode = Rgb, _depth = 8, _compression;
    bool _large;
    byte[] _colourModeData = [], _layers = [];
    readonly MemoryStream _resources = new();

    public PsdBuilder Mode(int mode) { _mode = mode; return this; }
    public PsdBuilder Depth(int bits) { _depth = bits; return this; }

    // The large document format, PSB.
    public PsdBuilder Large() { _large = true; return this; }

    // 1 packs every row with PackBits; 0, the default, stores the samples as they are.
    public PsdBuilder Compression(int compression) { _compression = compression; return this; }

    // Filler for the reader to step over.
    public PsdBuilder Sections(int colourModeBytes, int layerBytes)
    {
        _colourModeData = new byte[colourModeBytes];
        _layers = new byte[layerBytes];
        return this;
    }

    // An image resource. Its name and its data are each padded to an even length, as the format requires.
    public PsdBuilder Resource(ushort id, byte[] data, string name = "")
    {
        _resources.Write("8BIM"u8);
        WriteU16(_resources, id);
        byte[] pascal = [(byte)name.Length, .. Encoding.ASCII.GetBytes(name)];
        _resources.Write(pascal);
        if (pascal.Length % 2 != 0) _resources.WriteByte(0);
        WriteU32(_resources, (uint)data.Length);
        _resources.Write(data);
        if (data.Length % 2 != 0) _resources.WriteByte(0);
        return this;
    }

    // The thumbnail Photoshop stores: 28 bytes that describe it, then a JPEG.
    public PsdBuilder Thumbnail(byte[] jpeg) => Resource(1036, [.. new byte[28], .. jpeg]);

    // The channels in file order, each holding its samples row by row; 16-bit samples are big-endian. Packed, the
    // length of every row of every channel comes first (four bytes each in PSB, two in PSD), then the rows.
    public byte[] Build(params byte[][] channels)
    {
        using var file = new MemoryStream();
        file.Write("8BPS"u8);
        WriteU16(file, (ushort)(_large ? 2 : 1));
        file.Write(new byte[6]);
        WriteU16(file, (ushort)channels.Length);
        WriteU32(file, (uint)height);
        WriteU32(file, (uint)width);
        WriteU16(file, (ushort)_depth);
        WriteU16(file, (ushort)_mode);

        WriteU32(file, (uint)_colourModeData.Length);
        file.Write(_colourModeData);
        WriteU32(file, (uint)_resources.Length);
        _resources.WriteTo(file);
        if (_large) WriteU32(file, 0); // the upper half of a 64-bit length
        WriteU32(file, (uint)_layers.Length);
        file.Write(_layers);

        WriteU16(file, (ushort)_compression);
        if (_compression != 1)
        {
            foreach (byte[] channel in channels) file.Write(channel);
            return file.ToArray();
        }

        int rowBytes = width * (_depth / 8);
        var rows = new List<byte[]>();
        foreach (byte[] channel in channels)
            for (int y = 0; y < height; y++)
                rows.Add(Pack(channel.AsSpan(y * rowBytes, rowBytes)));

        foreach (byte[] row in rows)
        {
            if (_large) WriteU32(file, (uint)row.Length);
            else WriteU16(file, (ushort)row.Length);
        }
        foreach (byte[] row in rows) file.Write(row);
        return file.ToArray();
    }

    // PackBits: a run of three or more equal bytes becomes a count and the byte, everything else goes in as it is.
    public static byte[] Pack(ReadOnlySpan<byte> row)
    {
        var packed = new List<byte>();
        for (int i = 0; i < row.Length;)
        {
            int run = 1;
            while (i + run < row.Length && run < 128 && row[i + run] == row[i]) run++;
            if (run >= 3)
            {
                packed.Add((byte)(1 - run));
                packed.Add(row[i]);
                i += run;
                continue;
            }

            int start = i;
            while (i < row.Length && i - start < 128
                   && !(i + 2 < row.Length && row[i] == row[i + 1] && row[i] == row[i + 2]))
            {
                i++;
            }
            packed.Add((byte)(i - start - 1));
            packed.AddRange(row[start..i]);
        }
        return [.. packed];
    }

    static void WriteU16(Stream stream, ushort value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        stream.Write(bytes);
    }

    static void WriteU32(Stream stream, uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        stream.Write(bytes);
    }
}
