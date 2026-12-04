using System.Buffers.Binary;

namespace Graylight.Domain.Formats;

// A frame's placement on the canvas and the file offset of the first chunk of its compressed pixels.
public readonly record struct ApngFrame(CanvasFrame Placement, int DataOffset);

// The canvas of an animated PNG and its frames in the order they are shown.
public sealed record ApngLayout(int Width, int Height, IReadOnlyList<ApngFrame> Frames);

// An animated PNG has an "acTL" chunk ahead of its picture; each frame is an "fcTL" chunk followed by its pixels in
// "IDAT" chunks (when it is also the still picture) or "fdAT" chunks. Frame pixels are compressed like a whole PNG's,
// so a frame becomes a PNG of its own behind a header that states its size.
public static class ApngContainer
{
    const int HeaderEnd = 33; // The 8-byte signature and the 25-byte IHDR chunk every PNG begins with.
    const int FrameControlBytes = 26; // "fcTL" data: a sequence number and 22 bytes that place and time the frame.
    const int SequenceNumberBytes = 4; // In front of the pixels in an "fdAT" chunk.

    static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // Whether the file announces more than one frame. Only the chunk headers ahead of the picture are read, so the
    // cost does not grow with the file.
    public static bool IsAnimated(Stream file)
    {
        Span<byte> start = stackalloc byte[8];
        if (!Fill(file, start) || !start.SequenceEqual(Signature)) return false;

        while (Fill(file, start) && !start[4..].SequenceEqual("IDAT"u8))
        {
            if (start[4..].SequenceEqual("acTL"u8))
                return Fill(file, start[..4]) && BinaryPrimitives.ReadUInt32BigEndian(start) > 1;

            file.Seek(BinaryPrimitives.ReadUInt32BigEndian(start) + 4L, SeekOrigin.Current); // the data and its CRC
        }
        return false;
    }

    // Null when the bytes are not a PNG. A still PNG has no frames; a file that is cut off yields the frames that are
    // whole.
    public static ApngLayout? Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderEnd || !file.StartsWith(Signature)) return null;

        var frames = new List<ApngFrame>();
        CanvasFrame? announced = null;
        int position = HeaderEnd;
        for (int chunk = position; PngChunks.Next(file, ref position, out var type, out var data); chunk = position)
        {
            if (type.SequenceEqual("fcTL"u8))
            {
                if (data.Length < FrameControlBytes) break; // a damaged file: the frames so far are whole
                announced = Placement(data);
            }
            else if (announced is { } placement && (type.SequenceEqual("IDAT"u8) || type.SequenceEqual("fdAT"u8)))
            {
                if (type.SequenceEqual("fdAT"u8) && data.Length < SequenceNumberBytes) break; // damaged as well
                frames.Add(new ApngFrame(placement, chunk));
                announced = null;
            }
        }

        return new ApngLayout(S32(file, 16), S32(file, 20), frames);
    }

    // The frame as a PNG of its own: the header with the frame's size, the chunks ahead of the picture (palette,
    // transparency, colour profile), and the frame's pixels up to the next "fcTL" or the end of the file.
    public static byte[] FramePng(ReadOnlySpan<byte> file, ApngFrame frame)
    {
        using var png = new MemoryStream();
        png.Write(Signature);

        Span<byte> header = stackalloc byte[13];
        file.Slice(16, 13).CopyTo(header);
        BinaryPrimitives.WriteInt32BigEndian(header, frame.Placement.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], frame.Placement.Height);
        PngChunks.Write(png, "IHDR"u8, header);

        int position = HeaderEnd;
        for (int chunk = position;
             PngChunks.Next(file, ref position, out var type, out _) && !type.SequenceEqual("IDAT"u8);
             chunk = position)
        {
            if (!type.SequenceEqual("acTL"u8) && !type.SequenceEqual("fcTL"u8)) png.Write(file[chunk..position]);
        }

        position = frame.DataOffset;
        while (PngChunks.Next(file, ref position, out var type, out var data) && !type.SequenceEqual("fcTL"u8))
        {
            if (type.SequenceEqual("IDAT"u8)) PngChunks.Write(png, "IDAT"u8, data);
            else if (type.SequenceEqual("fdAT"u8)) PngChunks.Write(png, "IDAT"u8, data[SequenceNumberBytes..]);
        }

        PngChunks.Write(png, "IEND"u8, []);
        return png.ToArray();
    }

    // After the sequence number: width, height, left, top, delay as numerator and denominator, disposal, blend.
    static CanvasFrame Placement(ReadOnlySpan<byte> control)
    {
        int delay = BinaryPrimitives.ReadUInt16BigEndian(control[20..]);
        int delayPer = BinaryPrimitives.ReadUInt16BigEndian(control[22..]);

        return new CanvasFrame(
            S32(control, 12), S32(control, 16), S32(control, 4), S32(control, 8),
            delay * 1000 / (delayPer == 0 ? 100 : delayPer),
            control[24] switch
            {
                1 => FrameDisposal.RestoreBackground,
                2 => FrameDisposal.RestorePrevious,
                _ => FrameDisposal.Keep,
            },
            control[25] == 1 ? FrameBlend.Over : FrameBlend.Replace);
    }

    static bool Fill(Stream file, Span<byte> bytes)
        => file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false) == bytes.Length;

    static int S32(ReadOnlySpan<byte> bytes, int position) => BinaryPrimitives.ReadInt32BigEndian(bytes[position..]);
}
