using System.Buffers.Binary;

namespace Graylight.Domain.Formats;

// The canvas of a GIF and its frames in the order they are shown.
public sealed record GifLayout(int Width, int Height, IReadOnlyList<CanvasFrame> Frames);

// Reads a GIF's frames without their pixels: a header, the canvas with an optional colour table, then blocks. An image
// block is a frame, timed by the graphic control extension ahead of it; data comes in length-prefixed sub-blocks.
public static class GifContainer
{
    const byte Extension = 0x21, GraphicControl = 0xF9, Image = 0x2C;

    // Null when the bytes are not a GIF; a file cut off or damaged further on yields the frames that are whole.
    // The 13-byte header ends with width, height, flags, background index and aspect ratio. A graphic control
    // extension is one 4-byte sub-block: flags, delay in hundredths of a second, transparent index. An image block's
    // rectangle and flags are followed by an optional colour table of its own, the LZW code size and the data.
    public static GifLayout? Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < 13 || !file.StartsWith("GIF"u8)) return null;

        int position = 13 + ColourTableBytes(file[10]);
        var frames = new List<CanvasFrame>();
        int delayMs = 0;
        var disposal = FrameDisposal.Keep;

        while (position < file.Length)
        {
            byte block = file[position++];
            if (block == Extension && position < file.Length)
            {
                if (file[position++] == GraphicControl && position + 4 <= file.Length && file[position] == 4)
                {
                    disposal = (file[position + 1] >> 2 & 7) switch
                    {
                        2 => FrameDisposal.RestoreBackground,
                        3 => FrameDisposal.RestorePrevious,
                        _ => FrameDisposal.Keep,
                    };
                    delayMs = U16(file, position + 2) * 10;
                }
                if (!SkipSubBlocks(file, ref position)) break;
            }
            else if (block == Image && position + 9 <= file.Length)
            {
                var frame = new CanvasFrame(U16(file, position), U16(file, position + 2), U16(file, position + 4),
                                         U16(file, position + 6), delayMs, disposal);

                position += 9 + ColourTableBytes(file[position + 8]) + 1;
                if (!SkipSubBlocks(file, ref position)) break;

                frames.Add(frame);
                delayMs = 0;
                disposal = FrameDisposal.Keep;
            }
            else
            {
                break; // the trailer, or bytes that are no block
            }
        }

        return new GifLayout(U16(file, 6), U16(file, 8), frames);
    }

    // A colour table is present when the top bit of the flags is set, and holds 2^(n+1) entries of three bytes.
    static int ColourTableBytes(byte flags) => (flags & 0x80) != 0 ? 3 << ((flags & 7) + 1) : 0;

    // False when the file ends before the chain does.
    static bool SkipSubBlocks(ReadOnlySpan<byte> file, ref int position)
    {
        while (position < file.Length)
        {
            int length = file[position++];
            if (length == 0) return true;
            position += length;
        }
        return false;
    }

    static int U16(ReadOnlySpan<byte> file, int position) => BinaryPrimitives.ReadUInt16LittleEndian(file[position..]);
}
