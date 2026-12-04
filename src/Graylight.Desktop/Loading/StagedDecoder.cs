using System.Diagnostics;
using Graylight.Desktop.Graphics;
using Graylight.Infrastructure.Decoding;
using Graylight.Infrastructure.Decoding.Animations;

namespace Graylight.Desktop.Loading;

// Stateless, so any number of decodes may run at once.
sealed class StagedDecoder(GraphicsDevice graphics)
{
    // An animation is tried first: a still decoder would show only one frame, and the animation must arrive with its
    // first frame. Its texture is refilled per frame and has no mips; a still's has. A file that does not decode comes
    // back without pixels. A decoder that fails after asking for memory is followed by another asking again, so the
    // old texture is abandoned before the new one, which may fail too, is made. A long decode asks `abandoned` now and
    // then; on yes it throws OperationCanceledException, which is not a failure and reaches the caller.
    public LoadedImage Decode(string path, Func<bool>? abandoned = null)
    {
        Animation? animation = null;
        StagingTexture? first = null;
        try
        {
            animation = ImageDecoder.TryOpenAnimation(path);
            if (animation is not null)
            {
                first = new StagingTexture(graphics, animation.Width, animation.Height);
                if (animation.TryCopyNextFrame(first.Mapped, first.RowPitch))
                    return new LoadedImage(path, first, null, 0, animation);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[StagedDecoder] Animation open failed for '{path}': {ex.Message}");
        }
        first?.Abandon();
        animation?.Dispose();

        StagingTexture? staging = null;
        try
        {
            ImageDecoder.DecodeToBgraDestination(path, (width, height) =>
            {
                staging?.Abandon();
                staging = null;
                staging = new StagingTexture(graphics, width, height, mipmapped: true);
                return (staging.Mapped, staging.RowPitch);
            }, out _, out _, abandoned);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Debug.WriteLine($"[StagedDecoder] Failed to decode '{path}': {ex.Message}");
            staging?.Abandon();
            staging = null;
        }
        return new LoadedImage(path, staging, null, 0);
    }
}
