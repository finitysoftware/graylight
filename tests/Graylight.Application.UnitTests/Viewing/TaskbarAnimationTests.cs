using Graylight.Application.Viewing;
using Xunit;

namespace Graylight.Application.UnitTests.Viewing;

// A window that covers a 2000 × 1000 monitor, on its way down to the taskbar and back up.
public sealed class TaskbarAnimationTests
{
    static TaskbarAnimation Down() => TaskbarAnimation.Down(2000, 1000);
    static TaskbarAnimation Up() => TaskbarAnimation.Up(2000, 1000);

    [Fact]
    public void Down_FirstFrame_ShowsTheContentOverTheWholeViewAndSolid()
    {
        var down = Down();

        Assert.Equal((0, 0, 2000, 1000, 1f), down.Advance(nowSeconds: 5.0));
        Assert.True(down.IsRunning);
    }

    [Fact]
    public void Down_OnTheWay_TheContentShrinksTowardsTheBottomEdgeAndFades()
    {
        var down = Down();
        down.Advance(5.0);

        var (x, y, width, height, opacity) = down.Advance(5.1);

        Assert.InRange(width, 401, 1999);
        Assert.Equal(2000 - width, x * 2, 2.0);    // centered between the sides
        Assert.Equal(1000, y + height);            // standing on the bottom edge
        Assert.InRange(opacity, 0.01f, 0.49f);     // fading fastest at the start, as it shrinks
    }

    [Fact]
    public void Down_AfterItsDuration_TheContentIsSmallAtTheBottomEdgeAndGone()
    {
        var down = Down();
        down.Advance(5.0);

        Assert.Equal((800, 800, 400, 200, 0f), down.Advance(5.2));
        Assert.False(down.IsRunning);
    }

    // The way back up begins where the way down ended.
    [Fact]
    public void Up_FirstFrame_ShowsTheContentSmallAtTheBottomEdgeAndNotYetVisible()
    {
        var up = Up();

        Assert.Equal((800, 800, 400, 200, 0f), up.Advance(nowSeconds: 5.0));
        Assert.True(up.IsRunning);
    }

    [Fact]
    public void Up_OnTheWay_TheContentGrowsFromTheBottomEdgeAndFadesIn()
    {
        var up = Up();
        up.Advance(5.0);

        var (x, y, width, height, opacity) = up.Advance(5.1);

        Assert.InRange(width, 401, 1999);
        Assert.Equal(2000 - width, x * 2, 2.0);
        Assert.Equal(1000, y + height);
        Assert.InRange(opacity, 0.51f, 0.99f);     // appearing fastest at the start, as it grows
    }

    [Fact]
    public void Up_AfterItsDuration_TheContentCoversTheViewAndIsSolid()
    {
        var up = Up();
        up.Advance(5.0);

        Assert.Equal((0, 0, 2000, 1000, 1f), up.Advance(5.2));
        Assert.False(up.IsRunning);
    }
}
