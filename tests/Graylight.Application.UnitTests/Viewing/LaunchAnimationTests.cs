using Graylight.Application.Viewing;
using Xunit;

namespace Graylight.Application.UnitTests.Viewing;

public sealed class LaunchAnimationTests
{
    [Fact]
    public void FirstFrame_ShowsTheContentAtNinetyPercentAroundTheCentre()
    {
        var launch = new LaunchAnimation();

        var (x, y, width, height) = launch.Advance(nowSeconds: 5.0, clientWidth: 1000, clientHeight: 500);

        Assert.InRange(width, 899, 900);
        Assert.InRange(height, 449, 450);
        Assert.Equal(((1000 - width) / 2, (500 - height) / 2), (x, y));
        Assert.True(launch.IsRunning);
    }

    [Fact]
    public void Growth_IsFastestAtTheStart()
    {
        var launch = new LaunchAnimation();
        launch.Advance(5.0, 1000, 500);

        int halfway = launch.Advance(5.11, 1000, 500).Width;

        Assert.InRange(halfway, 960, 999); // linear growth would be at 950 by now
    }

    [Fact]
    public void AfterItsDuration_TheContentCoversTheWindowAndTheAnimationIsOver()
    {
        var launch = new LaunchAnimation();
        launch.Advance(5.0, 1000, 500);

        Assert.Equal((0, 0, 1000, 500), launch.Advance(5.22, 1000, 500));
        Assert.False(launch.IsRunning);
    }

    // A window has no client area for a moment while it is being created; the content still has a size to draw at.
    [Fact]
    public void WindowWithoutAClientArea_StillGivesTheContentAPixel()
    {
        var launch = new LaunchAnimation();

        var (_, _, width, height) = launch.Advance(5.0, 0, 0);

        Assert.Equal((1, 1), (width, height));
    }

    [Fact]
    public void Stop_EndsTheAnimationEarly()
    {
        var launch = new LaunchAnimation();
        launch.Advance(5.0, 1000, 500);

        launch.Stop();

        Assert.False(launch.IsRunning);
    }
}
