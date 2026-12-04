namespace Graylight.Infrastructure.Decoding.Animations;

// Every frame is composited at the full canvas size, so playback can refill one texture in place. The format supplies
// the frames; the cycle's clock is kept here. Not thread-safe: the load worker decodes the first frame, the render
// thread every later one.
public sealed class Animation : IDisposable
{
    const int ShortestStatedDurationMs = 10; // Browsers show 10 ms or less as 100 ms (GIF convention); zero durations exist.
    const int DefaultDurationMs = 100;

    readonly IFrameSource _frames;
    int _delivered;
    bool _disposed;

    public int Width { get; }
    public int Height { get; }
    public int FrameCount { get; }

    public int CurrentFrameEndMs { get; private set; } // Last delivered frame's end, ms from cycle start; 0 before one or after Reset.

    public bool HasMoreFrames => _delivered < FrameCount;

    internal Animation(int width, int height, int frameCount, IFrameSource frames)
    {
        Width = width;
        Height = height;
        FrameCount = frameCount;
        _frames = frames;
    }

    // False when no frame is left or the frame does not decode.
    public bool TryCopyNextFrame(IntPtr destination, uint rowPitch)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!HasMoreFrames || !_frames.TryDecodeNext(destination, rowPitch, out int statedDurationMs)) return false;

        _delivered++;
        CurrentFrameEndMs += statedDurationMs <= ShortestStatedDurationMs ? DefaultDurationMs : statedDurationMs;
        return true;
    }

    public void Reset()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _frames.Rewind();
        _delivered = 0;
        CurrentFrameEndMs = 0;
    }

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _frames.Dispose();
    }
}
