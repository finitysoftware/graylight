using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;

namespace Graylight.TestSupport;

// Builds small DNG files for the bundled LibRaw: an uncompressed 8-bit Bayer frame, with or without a preview. With a
// preview the layout is the standard one: the preview in IFD0, the sensor data in a SubIFD.
public static class DngBuilder
{
    public abstract record Preview(int Width, int Height, byte[] Data);
    public sealed record JpegPreview(int Width, int Height, byte[] Data) : Preview(Width, Height, Data);
    public sealed record RgbPreview(int Width, int Height, byte[] Data) : Preview(Width, Height, Data);

    // The sensor is an even grey, or what `sensorRow` says for each of its rows.
    public static byte[] Build(int sensorWidth, int sensorHeight, Preview? preview = null, ushort orientation = 1,
                               Func<int, byte>? sensorRow = null)
    {
        var tiff = new TiffWriter();

        byte[] sensor = new byte[sensorWidth * sensorHeight];
        for (int y = 0; y < sensorHeight; y++)
            sensor.AsSpan(y * sensorWidth, sensorWidth).Fill(sensorRow?.Invoke(y) ?? 128);
        uint sensorOffset = tiff.Blob(sensor);

        Entry[] rawImage =
        [
            Long(254, 0),                       // NewSubFileType: full-resolution image
            Long(256, (uint)sensorWidth),
            Long(257, (uint)sensorHeight),
            Short(258, 8),                      // BitsPerSample
            Short(259, 1),                      // Compression: none
            Short(262, 32803),                  // Photometric: colour filter array
            Long(273, sensorOffset),
            Short(277, 1),                      // SamplesPerPixel
            Long(278, (uint)sensorHeight),
            Long(279, (uint)sensor.Length),
            Short(33421, 2, 2),                 // CFARepeatPatternDim
            Bytes(33422, 0, 1, 1, 2),           // CFAPattern: RGGB
            Long(50717, 255),                   // WhiteLevel
        ];
        Entry[] camera =
        [
            Ascii(271, "Graylight"),
            Ascii(272, "Test"),
            Short(274, orientation),
            Bytes(50706, 1, 4, 0, 0),           // DNGVersion
            Ascii(50708, "Graylight Test"),
            Rationals(50721, TypeSRational, 1, 0, 0, 0, 1, 0, 0, 0, 1), // ColorMatrix1
            Rationals(50728, TypeRational, 1, 1, 1),                    // AsShotNeutral
            Short(50778, 21),                   // CalibrationIlluminant1: D65
        ];

        if (preview is null)
            return tiff.Finish(tiff.Ifd(rawImage.Concat(camera)));

        uint previewOffset = tiff.Blob(preview.Data);
        uint rawIfd = tiff.Ifd(rawImage);
        bool jpeg = preview is JpegPreview;
        Entry[] previewImage =
        [
            Long(254, 1),                       // NewSubFileType: reduced-resolution image
            Long(256, (uint)preview.Width),
            Long(257, (uint)preview.Height),
            Short(258, 8, 8, 8),
            Short(259, (ushort)(jpeg ? 7 : 1)),
            Short(262, (ushort)(jpeg ? 6 : 2)), // Photometric: YCbCr or RGB
            Long(273, previewOffset),
            Short(277, 3),
            Long(278, (uint)preview.Height),
            Long(279, (uint)preview.Data.Length),
            Long(330, rawIfd),                  // SubIFDs
        ];
        return tiff.Finish(tiff.Ifd(previewImage.Concat(camera)));
    }

    public static JpegPreview Jpeg(int width, int height, Func<int, int, Color> pixel)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                bitmap.SetPixel(x, y, pixel(x, y));
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Jpeg);
        return new JpegPreview(width, height, stream.ToArray());
    }

    const ushort TypeByte = 1, TypeAscii = 2, TypeShort = 3, TypeLong = 4,
                 TypeRational = 5, TypeSRational = 10;

    readonly record struct Entry(ushort Tag, ushort Type, byte[] Data);

    static Entry Bytes(ushort tag, params byte[] values) => new(tag, TypeByte, values);

    static Entry Ascii(ushort tag, string text)
        => new(tag, TypeAscii, Encoding.ASCII.GetBytes(text + "\0"));

    static Entry Short(ushort tag, params ushort[] values)
    {
        byte[] data = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(i * 2), values[i]);
        return new(tag, TypeShort, data);
    }

    static Entry Long(ushort tag, params uint[] values)
    {
        byte[] data = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(i * 4), values[i]);
        return new(tag, TypeLong, data);
    }

    // Whole numbers as n/1 rationals.
    static Entry Rationals(ushort tag, ushort type, params int[] numerators)
    {
        byte[] data = new byte[numerators.Length * 8];
        for (int i = 0; i < numerators.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(i * 8), numerators[i]);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(i * 8 + 4), 1);
        }
        return new(tag, type, data);
    }

    // Writes a little-endian TIFF. Blobs and IFDs are appended in the order of the calls, and Finish points the
    // header at IFD0.
    sealed class TiffWriter
    {
        readonly MemoryStream _buffer = new();

        public TiffWriter() => _buffer.Write([(byte)'I', (byte)'I', 42, 0, 0, 0, 0, 0]);

        public uint Blob(byte[] data)
        {
            if (_buffer.Length % 2 != 0) _buffer.WriteByte(0);
            uint offset = (uint)_buffer.Length;
            _buffer.Write(data);
            return offset;
        }

        public uint Ifd(IEnumerable<Entry> entries)
        {
            var fields = new List<byte[]>();
            foreach (Entry entry in entries.OrderBy(e => e.Tag))
            {
                int unit = entry.Type is TypeShort ? 2
                         : entry.Type is TypeLong ? 4
                         : entry.Type is TypeRational or TypeSRational ? 8 : 1;
                byte[] field = new byte[12];
                BinaryPrimitives.WriteUInt16LittleEndian(field, entry.Tag);
                BinaryPrimitives.WriteUInt16LittleEndian(field.AsSpan(2), entry.Type);
                BinaryPrimitives.WriteUInt32LittleEndian(field.AsSpan(4), (uint)(entry.Data.Length / unit));
                if (entry.Data.Length <= 4)
                    entry.Data.CopyTo(field, 8);
                else
                    BinaryPrimitives.WriteUInt32LittleEndian(field.AsSpan(8), Blob(entry.Data));
                fields.Add(field);
            }

            if (_buffer.Length % 2 != 0) _buffer.WriteByte(0);
            uint offset = (uint)_buffer.Length;
            byte[] count = new byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(count, (ushort)fields.Count);
            _buffer.Write(count);
            foreach (byte[] field in fields) _buffer.Write(field);
            _buffer.Write([0, 0, 0, 0]); // no next IFD
            return offset;
        }

        public byte[] Finish(uint ifd0)
        {
            byte[] file = _buffer.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), ifd0);
            return file;
        }
    }
}
