namespace Graylight.Infrastructure.Decoding.Animations;

// What a format supplies for an Animation to play it: its frames in display order.
interface IFrameSource : IDisposable
{
    // Writes the next frame composited at full canvas size, with the duration the file states. False when the frame
    // does not decode.
    bool TryDecodeNext(IntPtr destination, uint rowPitch, out int statedDurationMs);

    void Rewind();
}
