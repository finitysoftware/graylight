using Graylight.Infrastructure.Decoding.Animations;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Decoding.Animations;

static class AnimationFrames
{
    // Takes the next frame the way playback does, into rows that may be wider than the pixels, and returns its pixels
    // as packed 0xAARRGGBB values.
    public static uint[] NextFrame(Animation animation, int rowPadding = 0)
    {
        using var target = new PixelDestination(rowPadding);
        var (destination, pitch) = target.Provide(animation.Width, animation.Height);
        Assert.True(animation.TryCopyNextFrame(destination, pitch));

        uint[] pixels = new uint[animation.Width * animation.Height];
        Buffer.BlockCopy(target.Pixels(), 0, pixels, 0, pixels.Length * 4);
        return pixels;
    }
}
