namespace Graylight.Domain.Formats;

// What becomes of a frame's pixels before the next frame is drawn.
public enum FrameDisposal { Keep, RestoreBackground, RestorePrevious }

// Over lets the canvas show through a frame's transparent pixels; Replace overwrites it, transparency and all.
public enum FrameBlend { Over, Replace }

// One frame of an animation composed on a canvas: the rectangle it covers, its delay, disposal and blend.
public readonly record struct CanvasFrame(int Left, int Top, int Width, int Height, int DelayMs, FrameDisposal Disposal,
                                          FrameBlend Blend = FrameBlend.Over)
{
    // The numbers come from a file, so the sums are avoided: they could overflow.
    public bool FitsOn(int width, int height)
        => Left >= 0 && Top >= 0 && Width >= 0 && Height >= 0 && Left <= width - Width && Top <= height - Height;
}

// The canvas a GIF or animated PNG is composed on, since each frame holds only what changed. Pixels are tightly
// packed BGRA with straight alpha; frames have to lie within the canvas.
public sealed class FrameCanvas(int width, int height)
{
    readonly byte[] _pixels = new byte[checked(width * height * 4)];

    CanvasFrame? _shown; // The frame still to be disposed of; _underShown keeps what it covered if it asks for that back.
    byte[]? _underShown;

    public ReadOnlySpan<byte> Pixels => _pixels;

    // Disposes of the frame shown so far the way it asked, then draws the next one.
    public void Show(CanvasFrame frame, ReadOnlySpan<byte> bgra)
    {
        DisposeOfShown();

        _underShown = frame.Disposal == FrameDisposal.RestorePrevious ? new byte[frame.Width * frame.Height * 4] : null;
        for (int row = 0; row < frame.Height; row++)
        {
            Span<byte> target = Row(frame, row);
            ReadOnlySpan<byte> source = bgra.Slice(row * frame.Width * 4, target.Length);
            if (_underShown is not null) target.CopyTo(_underShown.AsSpan(row * frame.Width * 4));

            if (frame.Blend == FrameBlend.Replace) source.CopyTo(target);
            else LayOver(source, target);
        }
        _shown = frame;
    }

    void DisposeOfShown()
    {
        if (_shown is not { Disposal: not FrameDisposal.Keep } shown) return;

        for (int row = 0; row < shown.Height; row++)
        {
            Span<byte> target = Row(shown, row);
            if (shown.Disposal == FrameDisposal.RestoreBackground) target.Clear();
            else _underShown.AsSpan(row * shown.Width * 4, target.Length).CopyTo(target);
        }
    }

    // Lays a row of pixels over the canvas. Where nothing shows through (an opaque pixel, every one of a GIF's, or an
    // empty canvas under it) the pixel is copied as it is; that is also the only case where the total would be zero.
    static void LayOver(ReadOnlySpan<byte> source, Span<byte> target)
    {
        for (int i = 0; i < source.Length; i += 4)
        {
            int alpha = source[i + 3];
            int under = target[i + 3] * (255 - alpha); // what shows through, out of 255 × 255
            if (under == 0)
            {
                source.Slice(i, 4).CopyTo(target.Slice(i));
                continue;
            }

            int total = alpha * 255 + under;
            for (int c = 0; c < 3; c++)
                target[i + c] = (byte)((source[i + c] * alpha * 255 + target[i + c] * under + total / 2) / total);
            target[i + 3] = (byte)((total + 127) / 255);
        }
    }

    // An empty canvas with no frame on it: the start of a cycle.
    public void Clear()
    {
        Array.Clear(_pixels);
        _shown = null;
        _underShown = null;
    }

    Span<byte> Row(CanvasFrame frame, int row)
        => _pixels.AsSpan(((frame.Top + row) * width + frame.Left) * 4, frame.Width * 4);
}
