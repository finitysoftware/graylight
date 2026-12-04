using Graylight.Desktop.Graphics;
using Graylight.Infrastructure.Decoding.Animations;

namespace Graylight.Desktop.Loading;

// Staged pixels, or the finished texture when the prefetch cache held the image. An animated file brings the
// decoder for its remaining frames. A file that did not decode delivers neither, and no size.
sealed record LoadedImage(
    string Path, StagingTexture? Staging, GpuImage? Ready, int Generation, Animation? Animation = null)
{
    public int Width => Staging?.Width ?? Ready?.Width ?? 0;
    public int Height => Staging?.Height ?? Ready?.Height ?? 0;
}
