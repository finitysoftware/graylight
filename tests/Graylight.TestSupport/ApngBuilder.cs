using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Graylight.TestSupport;

// Builds small still and animated PNGs by hand. Pixels are given as 0xAARRGGBB and stored as eight-bit RGBA; with a
// palette the file is indexed and a pixel is given as its index.
public sealed class ApngBuilder(int width, int height, uint[]? palette = null, byte[]? profile = null)
{
    static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    readonly List<byte[]> _chunks = [];
    int _frames, _sequence;
    bool _hasPicture;

    public static byte[] Still(int width, int height, uint[] pixels, uint[]? palette = null, byte[]? profile = null)
        => new ApngBuilder(width, height, palette, profile).Picture(pixels).Build();

    // The picture a viewer without animation shows. Without this call that is the first frame.
    public ApngBuilder Picture(uint[] pixels)
    {
        _chunks.Add(Chunk("IDAT", Packed(width, pixels)));
        _hasPicture = true;
        return this;
    }

    // Shown for delay / delayPer seconds; disposal and blend are the spec's numbers. The first picture of a file lies
    // in IDAT chunks, every later one in numbered fdAT chunks, and the pixels can be spread over several of them.
    public ApngBuilder Frame(int left, int top, int frameWidth, int frameHeight, uint[] pixels,
                             int delay = 0, int delayPer = 100, int disposal = 0, int blend = 0, int dataChunks = 1)
    {
        byte[] control = new byte[26];
        BinaryPrimitives.WriteInt32BigEndian(control, _sequence++);
        BinaryPrimitives.WriteInt32BigEndian(control.AsSpan(4), frameWidth);
        BinaryPrimitives.WriteInt32BigEndian(control.AsSpan(8), frameHeight);
        BinaryPrimitives.WriteInt32BigEndian(control.AsSpan(12), left);
        BinaryPrimitives.WriteInt32BigEndian(control.AsSpan(16), top);
        BinaryPrimitives.WriteUInt16BigEndian(control.AsSpan(20), (ushort)delay);
        BinaryPrimitives.WriteUInt16BigEndian(control.AsSpan(22), (ushort)delayPer);
        control[24] = (byte)disposal;
        control[25] = (byte)blend;
        _chunks.Add(Chunk("fcTL", control));

        byte[] data = Packed(frameWidth, pixels);
        int pieceLength = (data.Length + dataChunks - 1) / dataChunks;
        for (int offset = 0; offset < data.Length; offset += pieceLength)
        {
            byte[] piece = data[offset..Math.Min(data.Length, offset + pieceLength)];
            _chunks.Add(_hasPicture ? Chunk("fdAT", [.. BigEndian(_sequence++), .. piece]) : Chunk("IDAT", piece));
        }

        _hasPicture = true;
        _frames++;
        return this;
    }

    public byte[] Build()
    {
        using var file = new MemoryStream();
        file.Write(Signature);
        file.Write(Chunk("IHDR", [.. BigEndian(width), .. BigEndian(height), 8, (byte)(palette is null ? 6 : 3), 0, 0, 0]));
        if (_frames > 0) file.Write(Chunk("acTL", [.. BigEndian(_frames), .. BigEndian(0)]));
        if (profile is not null) file.Write(Chunk("iCCP", [.. "icc\0"u8, 0, .. Deflated(profile)])); // name, deflate
        if (palette is not null)
        {
            file.Write(Chunk("PLTE", palette.SelectMany(c => new[] { (byte)(c >> 16), (byte)(c >> 8), (byte)c }).ToArray()));
            file.Write(Chunk("tRNS", palette.Select(c => (byte)(c >> 24)).ToArray()));
        }
        foreach (byte[] chunk in _chunks) file.Write(chunk);
        file.Write(Chunk("IEND", []));
        return file.ToArray();
    }

    public static IReadOnlyList<(string Type, byte[] Data)> Chunks(byte[] png)
    {
        var chunks = new List<(string, byte[])>();
        for (int position = Signature.Length; position < png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(position));
            chunks.Add((Encoding.ASCII.GetString(png, position + 4, 4), png[(position + 8)..(position + 8 + length)]));
            position += 12 + length;
        }
        return chunks;
    }

    // Each row starts with filter type 0 (stored as it is), and the whole is zlib-compressed.
    byte[] Packed(int rowWidth, uint[] pixels)
    {
        using var rows = new MemoryStream();
        for (int i = 0; i < pixels.Length; i++)
        {
            if (i % rowWidth == 0) rows.WriteByte(0);
            uint p = pixels[i];
            if (palette is null) rows.Write([(byte)(p >> 16), (byte)(p >> 8), (byte)p, (byte)(p >> 24)]);
            else rows.WriteByte((byte)p);
        }
        return Deflated(rows.ToArray());
    }

    static byte[] Deflated(byte[] data)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(data);
        return packed.ToArray();
    }

    static byte[] Chunk(string type, byte[] data)
    {
        byte[] typeAndData = [.. Encoding.ASCII.GetBytes(type), .. data];
        return [.. BigEndian(data.Length), .. typeAndData, .. BigEndian((int)Crc(typeAndData))];
    }

    static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    // CRC-32 as PNG defines it, worked out bit by bit.
    static uint Crc(byte[] bytes)
    {
        uint crc = ~0u;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }
}
