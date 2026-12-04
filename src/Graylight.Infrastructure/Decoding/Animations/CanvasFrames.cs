using Graylight.Domain.Formats;
using Graylight.Domain.Pixels;

namespace Graylight.Infrastructure.Decoding.Animations;

// Frames of a format that stores only what changes per frame, as GIF and APNG do. The format decodes a frame's own
// rectangle; its placement, delay and disposal come from the file's layout, and the canvas composites them.
sealed class CanvasFrames(int width, int height, IReadOnlyList<CanvasFrame> frames, Func<int, byte[]> decodePixels,
                          Action? release = null) : IFrameSource
{
    readonly FrameCanvas _canvas = new(width, height);
    int _next;

    public bool TryDecodeNext(IntPtr destination, uint rowPitch, out int statedDurationMs)
    {
        CanvasFrame frame = frames[_next];
        statedDurationMs = frame.DelayMs;

        byte[] pixels;
        try
        {
            pixels = decodePixels(_next);
        }
        catch (Exception)
        {
            return false; // a damaged frame: playback ends on the last good one
        }

        _canvas.Show(frame, pixels);
        BgraRows.Copy(_canvas.Pixels, width, height, destination, rowPitch);
        _next++;
        return true;
    }

    public void Rewind()
    {
        _next = 0;
        _canvas.Clear();
    }

    public void Dispose() => release?.Invoke();
}
