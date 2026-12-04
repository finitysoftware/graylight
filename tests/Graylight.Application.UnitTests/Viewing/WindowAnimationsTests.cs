using Graylight.Application.Viewing;
using Xunit;

namespace Graylight.Application.UnitTests.Viewing;

// The window's client area is 2000 × 1000 throughout, and so is the view it is restored or minimized from.
public sealed class WindowAnimationsTests
{
    const double LongEnough = 0.3; // Every animation here is over in less than this.

    static (int, int, int, int, float)? Advance(WindowAnimations animations, double now, out bool wayInEnded)
        => animations.Advance(now, 2000, 1000, out wayInEnded);

    static (int, int, int, int, float)? Advance(WindowAnimations animations, double now)
        => Advance(animations, now, out _);

    static WindowAnimations AfterTheEntrance()
    {
        var animations = new WindowAnimations();
        Advance(animations, 1.0);
        Advance(animations, 1.0 + LongEnough);
        return animations;
    }

    [Fact]
    public void AtLaunch_TheSceneStartsAtNineTenthsAroundTheCentre()
    {
        var animations = new WindowAnimations();

        Assert.True(animations.IsRunning);
        Assert.Equal((100, 50, 1800, 900, 1f), Advance(animations, 5.0, out bool wayInEnded));
        Assert.False(wayInEnded);
    }

    [Fact]
    public void WhenTheEntranceReachesFullSize_ItSaysSoOnceAndPlacesTheSceneNoMore()
    {
        var animations = new WindowAnimations();
        Advance(animations, 5.0);

        Assert.Null(Advance(animations, 5.0 + LongEnough, out bool wayInEnded));
        Assert.True(wayInEnded);
        Assert.False(animations.IsRunning);

        Assert.Null(Advance(animations, 6.0, out wayInEnded));
        Assert.False(wayInEnded);
    }

    // A resize owns the view from then on: the entrance leaves it alone, and does not report an end to act on.
    [Fact]
    public void AStoppedEntrance_PlacesNothingAndReportsNoEnd()
    {
        var animations = new WindowAnimations();
        Advance(animations, 5.0);

        animations.StopLaunch();

        Assert.False(animations.IsRunning);
        Assert.Null(Advance(animations, 5.1, out bool wayInEnded));
        Assert.False(wayInEnded);
    }

    [Fact]
    public void ARaise_GrowsTheSceneFromTheBottomEdgeAndFadesItIn()
    {
        var animations = AfterTheEntrance();

        animations.BeginRaise(2000, 1000);

        Assert.True(animations.IsRunning);
        Assert.Equal((800, 800, 400, 200, 0f), Advance(animations, 10.0, out bool wayInEnded));
        Assert.False(wayInEnded);
        var (_, _, width, _, opacity) = Advance(animations, 10.1)!.Value;
        Assert.InRange(width, 401, 1999);
        Assert.InRange(opacity, 0.01f, 0.99f);
    }

    [Fact]
    public void WhenARaiseReachesFullSize_ItSaysSoOnceAndPlacesTheSceneNoMore()
    {
        var animations = AfterTheEntrance();
        animations.BeginRaise(2000, 1000);
        Advance(animations, 10.0);

        Assert.Null(Advance(animations, 10.0 + LongEnough, out bool wayInEnded));
        Assert.True(wayInEnded);
        Assert.False(animations.IsRunning);

        Assert.Null(Advance(animations, 11.0, out wayInEnded));
        Assert.False(wayInEnded);
    }

    [Fact]
    public void ASecondRaiseRequestWhileTheFirstIsDrawn_ChangesNothing()
    {
        var animations = AfterTheEntrance();
        animations.BeginRaise(2000, 1000);

        animations.BeginRaise(1000, 500);

        Assert.Equal((800, 800, 400, 200, 0f), Advance(animations, 10.0));
    }

    // The way down takes over the scene, and the way up ends without an end to act on.
    [Fact]
    public void AMinimizeDuringARaise_TakesTheSceneDownAgain()
    {
        var animations = AfterTheEntrance();
        animations.BeginRaise(2000, 1000);
        Advance(animations, 10.0);

        animations.BeginMinimize(2000, 1000);

        Assert.Equal((0, 0, 2000, 1000, 1f), Advance(animations, 10.05));
        Assert.Equal((800, 800, 400, 200, 0f), Advance(animations, 10.05 + LongEnough, out bool wayInEnded));
        Assert.False(wayInEnded);
        Assert.True(animations.TakeEndedMinimize());
        Assert.False(animations.IsRunning);
    }

    [Fact]
    public void AMaximize_GrowsTheSceneFromWhereTheWindowWasToTheWholeView()
    {
        var animations = AfterTheEntrance();

        animations.BeginMaximize(300, 200, 800, 600, 1920, 1080);

        Assert.True(animations.IsRunning);
        Assert.Equal((300, 200, 800, 600, 1f), Advance(animations, 10.0, out bool wayInEnded));
        Assert.False(wayInEnded);
        var (_, _, width, _, opacity) = Advance(animations, 10.1)!.Value;
        Assert.InRange(width, 801, 1919);
        Assert.Equal(1f, opacity);
        Assert.Equal((0, 0, 1920, 1080, 1f), Advance(animations, 10.199)); // just before the end, exact to the pixel
    }

    [Fact]
    public void WhenAMaximizeReachesFullSize_ItSaysSoOnceAndPlacesTheSceneNoMore()
    {
        var animations = AfterTheEntrance();
        animations.BeginMaximize(300, 200, 800, 600, 1920, 1080);
        Advance(animations, 10.0);

        Assert.Null(Advance(animations, 10.0 + LongEnough, out bool wayInEnded));
        Assert.True(wayInEnded);
        Assert.False(animations.IsRunning);

        Assert.Null(Advance(animations, 11.0, out wayInEnded));
        Assert.False(wayInEnded);
    }

    [Fact]
    public void ARestore_ShrinksTheSceneToTheRectangleTheWindowIsRestoredTo()
    {
        var animations = AfterTheEntrance();

        animations.BeginRestore(0, 0, 2000, 1000, 300, 50, 1400, 900);

        Assert.True(animations.IsRunning);
        Assert.Equal((0, 0, 2000, 1000, 1f), Advance(animations, 10.0));
        Assert.Equal((300, 50, 1400, 900, 1f), Advance(animations, 10.0 + LongEnough));
    }

    [Fact]
    public void ARestore_HasEndedOnceItsLastFrameWasPlaced_AndIsThenGone()
    {
        var animations = AfterTheEntrance();
        animations.BeginRestore(0, 0, 2000, 1000, 300, 50, 1400, 900);
        Advance(animations, 10.0);
        Assert.False(animations.TakeEndedRestore());

        Advance(animations, 10.0 + LongEnough);

        Assert.True(animations.IsRunning); // until its end is taken: the frame that shows it is still owed
        Assert.True(animations.TakeEndedRestore());
        Assert.False(animations.TakeEndedRestore());
        Assert.False(animations.IsRunning);
        Assert.Null(Advance(animations, 11.0));
    }

    [Fact]
    public void ASecondRestoreRequestWhileTheFirstIsDrawn_ChangesNothing()
    {
        var animations = AfterTheEntrance();
        animations.BeginRestore(0, 0, 2000, 1000, 300, 50, 1400, 900);
        Advance(animations, 10.0);

        animations.BeginRestore(0, 0, 2000, 1000, 0, 0, 10, 10);

        Assert.Equal((300, 50, 1400, 900, 1f), Advance(animations, 10.0 + LongEnough));
    }

    [Fact]
    public void ARestoreDuringTheEntrance_PlacesTheSceneWhereTheRestoreHasIt()
    {
        var animations = new WindowAnimations();

        animations.BeginRestore(0, 0, 2000, 1000, 300, 50, 1400, 900);

        Assert.Equal((0, 0, 2000, 1000, 1f), Advance(animations, 5.0));
    }

    // Asked for before the scene reaches full size, with the window already covering its monitor: the scene turns
    // back from where it has got to.
    [Fact]
    public void ARestoreDuringAMaximize_ShrinksTheSceneFromWhereItHasGrownTo()
    {
        var animations = AfterTheEntrance();
        animations.BeginMaximize(300, 50, 1400, 900, 2000, 1000);
        Advance(animations, 10.0);
        var (x, y, width, height, _) = Advance(animations, 10.05)!.Value;

        animations.BeginRestore(x, y, width, height, 300, 50, 1400, 900);

        Assert.Equal((x, y, width, height, 1f), Advance(animations, 10.05, out bool wayInEnded));
        Assert.False(wayInEnded);
        Assert.NotNull(Advance(animations, 10.21, out wayInEnded)); // past the maximize's end, not the restore's
        Assert.False(wayInEnded);
        Assert.Equal((300, 50, 1400, 900, 1f), Advance(animations, 10.05 + LongEnough));
        Assert.True(animations.TakeEndedRestore());
        Assert.False(animations.IsRunning);
    }

    [Fact]
    public void AMinimize_ShrinksTheSceneTowardsTheBottomEdgeAndFadesIt()
    {
        var animations = AfterTheEntrance();

        animations.BeginMinimize(2000, 1000);

        Assert.True(animations.IsRunning);
        Assert.Equal((0, 0, 2000, 1000, 1f), Advance(animations, 10.0));
        Assert.Equal((800, 800, 400, 200, 0f), Advance(animations, 10.0 + LongEnough));
    }

    [Fact]
    public void AMinimize_HasEndedOnceItsLastFrameWasPlaced_AndIsThenGone()
    {
        var animations = AfterTheEntrance();
        animations.BeginMinimize(2000, 1000);
        Advance(animations, 10.0);
        Assert.False(animations.TakeEndedMinimize());

        Advance(animations, 10.0 + LongEnough);

        Assert.True(animations.TakeEndedMinimize());
        Assert.False(animations.TakeEndedMinimize());
        Assert.False(animations.IsRunning);
        Assert.Null(Advance(animations, 11.0));
    }

    [Fact]
    public void AMinimizeDuringARestore_PlacesTheSceneWhereTheMinimizeHasIt()
    {
        var animations = AfterTheEntrance();
        animations.BeginRestore(0, 0, 2000, 1000, 300, 50, 1400, 900);
        animations.BeginMinimize(2000, 1000);
        Advance(animations, 10.0);

        Assert.Equal((800, 800, 400, 200, 0f), Advance(animations, 10.0 + LongEnough));
    }

    [Fact]
    public void ASecondMinimizeRequestWhileTheFirstIsDrawn_ChangesNothing()
    {
        var animations = AfterTheEntrance();
        animations.BeginMinimize(2000, 1000);
        Advance(animations, 10.0);

        animations.BeginMinimize(1000, 500);

        Assert.Equal((800, 800, 400, 200, 0f), Advance(animations, 10.0 + LongEnough));
    }
}
