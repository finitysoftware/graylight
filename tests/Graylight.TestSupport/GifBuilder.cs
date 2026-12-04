using System.Text;

namespace Graylight.TestSupport;

// Builds small four-colour GIFs by hand. Pixel data is written the simplest valid way, one code per pixel with the
// code table cleared before it can grow, which any decoder has to accept.
public sealed class GifBuilder(int width, int height)
{
    public const byte Red = 0, Green = 1, Blue = 2, White = 3;

    static readonly byte[] Colours = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255];

    readonly MemoryStream _blocks = new();

    // Pixels row by row as colour indices; the delay is in hundredths of a second and the disposal is the format's
    // number, 0 to 3, both written in a graphic control extension ahead of the frame. A damaged frame states an LZW
    // minimum code size no decoder accepts; a sound one states two bits.
    public GifBuilder Frame(int left, int top, int frameWidth, int frameHeight, byte[] pixels,
                            int delay = 0, int disposal = 0, byte? transparent = null, bool ownColours = false,
                            bool damaged = false)
    {
        _blocks.Write([0x21, 0xF9, 4, (byte)(disposal << 2 | (transparent is null ? 0 : 1))]);
        WriteU16(delay);
        _blocks.Write([transparent ?? 0, 0]);

        _blocks.WriteByte(0x2C);
        WriteU16(left);
        WriteU16(top);
        WriteU16(frameWidth);
        WriteU16(frameHeight);
        _blocks.WriteByte((byte)(ownColours ? 0x81 : 0)); // a local colour table of four entries
        if (ownColours) _blocks.Write(Colours);

        _blocks.WriteByte((byte)(damaged ? 60 : 2));
        WriteSubBlocks(Codes(pixels));
        return this;
    }

    // The NETSCAPE2.0 application extension, which asks for looping.
    public GifBuilder Loop()
    {
        _blocks.Write([0x21, 0xFF, 11]);
        _blocks.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
        _blocks.Write([3, 1, 0, 0, 0]);
        return this;
    }

    public GifBuilder Comment(string text)
    {
        _blocks.Write([0x21, 0xFE]);
        WriteSubBlocks(Encoding.ASCII.GetBytes(text));
        return this;
    }

    public byte[] Build()
    {
        using var file = new MemoryStream();
        file.Write(Encoding.ASCII.GetBytes("GIF89a"));
        file.Write([(byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8)]);
        file.Write([0x81, 0, 0]); // a global colour table of four entries
        file.Write(Colours);
        _blocks.WriteTo(file);
        file.WriteByte(0x3B);
        return file.ToArray();
    }

    void WriteU16(int value) => _blocks.Write([(byte)value, (byte)(value >> 8)]);

    void WriteSubBlocks(byte[] data)
    {
        for (int offset = 0; offset < data.Length; offset += 255)
        {
            int length = Math.Min(255, data.Length - offset);
            _blocks.WriteByte((byte)length);
            _blocks.Write(data, offset, length);
        }
        _blocks.WriteByte(0);
    }

    // Three-bit codes, least significant bit first: a clear code, then two pixels, and so on, and the end code. With
    // two-bit colours the table would outgrow three bits at its third entry, so it is cleared after every second.
    static byte[] Codes(byte[] pixels)
    {
        const int clear = 4, end = 5, bitsPerCode = 3;
        var codes = new List<int>();
        for (int i = 0; i < pixels.Length; i++)
        {
            if (i % 2 == 0) codes.Add(clear);
            codes.Add(pixels[i]);
        }
        codes.Add(end);

        byte[] packed = new byte[(codes.Count * bitsPerCode + 7) / 8];
        for (int i = 0; i < codes.Count; i++)
        {
            for (int bit = 0; bit < bitsPerCode; bit++)
            {
                int position = i * bitsPerCode + bit;
                if ((codes[i] >> bit & 1) != 0) packed[position / 8] |= (byte)(1 << position % 8);
            }
        }
        return packed;
    }
}
