using Graylight.Application.Viewing;
using Xunit;

namespace Graylight.Application.UnitTests.Viewing;

public sealed class RectangleAnimationTests
{
    // Content of 1600 × 900 at (100, 60) that is to end as 800 × 600 at (300, 200).
    static RectangleAnimation Animation() => new(100, 60, 1600, 900, 300, 200, 800, 600);

    [Fact]
    public void FirstFrame_ShowsTheContentWhereItStarts()
    {
        var animation = Animation();

        Assert.Equal((100, 60, 1600, 900), animation.Advance(nowSeconds: 5.0));
        Assert.True(animation.IsRunning);
    }

    // Linear movement would be half way by now: at (200, 130) and 1200 × 750.
    [Fact]
    public void TheContent_MovesFastestAtTheStart()
    {
        var animation = Animation();
        animation.Advance(5.0);

        var (x, y, width, height) = animation.Advance(5.1);

        Assert.InRange(x, 260, 299);
        Assert.InRange(y, 172, 199);
        Assert.InRange(width, 801, 960);
        Assert.InRange(height, 601, 660);
    }

    [Fact]
    public void AfterItsDuration_TheContentIsWhereItEndsAndTheAnimationIsOver()
    {
        var animation = Animation();
        animation.Advance(5.0);

        Assert.Equal((300, 200, 800, 600), animation.Advance(5.2));
        Assert.False(animation.IsRunning);
    }

    // A whole monitor down to a window in its middle, frame by frame: what is centred in the content, such as the
    // empty window's words, must stand on the same pixels throughout rather than step back and forth.
    [Fact]
    public void ContentShrinkingEvenly_KeepsItsMiddleOnTheSamePixelsInEveryFrame()
    {
        var animation = new RectangleAnimation(0, 0, 1920, 1080, 260, 90, 1400, 900);

        for (double now = 5.0; now <= 5.2; now += 0.001)
        {
            var (x, y, width, height) = animation.Advance(now);
            Assert.Equal((1920, 1080), (x * 2 + width, y * 2 + height));
        }
    }
}
