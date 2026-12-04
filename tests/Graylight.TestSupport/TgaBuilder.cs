namespace Graylight.TestSupport;

// Builds small TGA files by hand. Pixels are given top row first; the file stores them as the options ask.
public static class TgaBuilder
{
    // Pixels of 16, 24 or 32 bits, given as 0xAARRGGBB. alphaBits is what the header claims about a pixel's fourth
    // byte, whatever that byte holds.
    public static byte[] Colour(int width, int height, uint[] pixels, int depth = 24, int alphaBits = 0,
                                bool topDown = false, bool packed = false, string id = "")
        => Build(2, width, height, depth, alphaBits, topDown, packed, id, [], 0,
                 pixels.Select(pixel => Stored(pixel, depth)));

    // One byte of grey a pixel; with alphas, a second byte of opacity follows each.
    public static byte[] Gray(int width, int height, byte[] values, byte[]? alphas = null, bool topDown = false,
                              bool packed = false)
        => alphas is null
            ? Build(3, width, height, 8, 0, topDown, packed, "", [], 0, values.Select(value => new[] { value }))
            : Build(3, width, height, 16, 8, topDown, packed, "", [], 0, values.Zip(alphas, (value, alpha) => new[] { value, alpha }));

    // One-byte indices into a palette whose entries are stored like colour pixels of the given depth.
    public static byte[] Mapped(int width, int height, uint[] palette, byte[] indices, int paletteDepth = 24,
                                bool topDown = false, bool packed = false)
        => Build(1, width, height, 8, 0, topDown, packed, "", palette, paletteDepth,
                 indices.Select(index => new[] { index }));

    // Unless the descriptor's bit 0x20 says top-down, the first row in the file is the bottom one. Run-length coded
    // types are the plain type plus 8.
    static byte[] Build(int type, int width, int height, int depth, int alphaBits, bool topDown, bool packed, string id,
                        uint[] palette, int paletteDepth, IEnumerable<byte[]> pixels)
    {
        byte[][] rows = pixels.ToArray();
        if (!topDown) rows = rows.Chunk(width).Reverse().SelectMany(row => row).ToArray();

        using var file = new MemoryStream();
        file.Write(
        [
            (byte)id.Length, (byte)(palette.Length > 0 ? 1 : 0), (byte)(packed ? type + 8 : type),
            0, 0, (byte)palette.Length, (byte)(palette.Length >> 8), (byte)paletteDepth,
            0, 0, 0, 0, // where the picture lies on a screen
            (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8),
            (byte)depth, (byte)(alphaBits | (topDown ? 0x20 : 0)),
        ]);
        file.Write(System.Text.Encoding.ASCII.GetBytes(id));
        foreach (uint colour in palette) file.Write(Stored(colour, paletteDepth));
        file.Write(packed ? Runs(rows) : rows.SelectMany(pixel => pixel).ToArray());
        return file.ToArray();
    }

    // A colour as the format stores it: blue first. Sixteen bits hold five of each colour, with red on top.
    static byte[] Stored(uint argb, int depth)
    {
        byte alpha = (byte)(argb >> 24), red = (byte)(argb >> 16), green = (byte)(argb >> 8), blue = (byte)argb;
        if (depth == 32) return [blue, green, red, alpha];
        if (depth == 24) return [blue, green, red];

        int packed = red >> 3 << 10 | green >> 3 << 5 | blue >> 3;
        return [(byte)packed, (byte)(packed >> 8)];
    }

    // TGA run-length coding over the pixels in file order, ignoring row ends: a repeated pixel becomes one run packet
    // (high bit set), pixels that do not repeat go into a raw packet as they are.
    static byte[] Runs(byte[][] pixels)
    {
        var packed = new List<byte>();
        for (int i = 0; i < pixels.Length;)
        {
            int run = 1;
            while (i + run < pixels.Length && run < 128 && pixels[i + run].SequenceEqual(pixels[i])) run++;

            if (run > 1)
            {
                packed.Add((byte)(0x80 | run - 1));
                packed.AddRange(pixels[i]);
                i += run;
                continue;
            }

            int count = 1;
            while (i + count < pixels.Length && count < 128
                   && (i + count + 1 == pixels.Length || !pixels[i + count].SequenceEqual(pixels[i + count + 1])))
            {
                count++;
            }
            packed.Add((byte)(count - 1));
            for (int k = 0; k < count; k++) packed.AddRange(pixels[i + k]);
            i += count;
        }
        return packed.ToArray();
    }
}
