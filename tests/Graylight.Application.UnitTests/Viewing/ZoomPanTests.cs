using Graylight.Application.Viewing;
using Xunit;

namespace Graylight.Application.UnitTests.Viewing;

public sealed class ZoomPanTests
{
    [Fact]
    public void Fit_UsesTheSmallerScaleAxis_AndResetsPan()
    {
        var view = new ZoomPan();
        view.Pan(50f, -30f);

        view.Fit(2000, 1000, 1000f, 1000f); // the width is the tighter axis: 1000 / 2000
        view.SnapToTargets();

        Assert.Equal(0.5f, view.Zoom, 3);
        Assert.Equal(0f, view.PanX);
        Assert.Equal(0f, view.PanY);
    }

    [Fact]
    public void SetOneToOne_SetsZoomToExactlyOne()
    {
        var view = new ZoomPan();
        view.Fit(4000, 3000, 1400f, 750f);
        view.SetOneToOne();
        view.SnapToTargets();

        Assert.Equal(1f, view.Zoom);
        Assert.True(view.IsOneToOne);
    }

    [Fact]
    public void ZoomIn_ClampsAtMaxZoom()
    {
        var view = new ZoomPan();
        for (int i = 0; i < 200; i++) view.ZoomIn();
        view.SnapToTargets();

        Assert.Equal(500f, view.Zoom);
    }

    [Fact]
    public void ZoomOut_ClampsAtMinZoom()
    {
        var view = new ZoomPan();
        for (int i = 0; i < 200; i++) view.ZoomOut();
        view.SnapToTargets();

        Assert.Equal(0.005f, view.Zoom);
    }

    [Fact]
    public void ZoomAt_KeepsTheImagePointUnderTheCursorFixed()
    {
        var view = new ZoomPan();
        view.Pan(37f, -12f);

        const float viewW = 800f, viewH = 600f;
        const float mouseX = 610f, mouseY = 145f;
        float mx = mouseX - viewW * 0.5f;
        float my = mouseY - viewH * 0.5f;

        float beforeX = (mx - view.PanX) / view.Zoom; // the image point under the cursor
        float beforeY = (my - view.PanY) / view.Zoom;

        view.ZoomAt(+120f, mouseX, mouseY, viewW, viewH);
        view.SnapToTargets();

        float afterX = (mx - view.PanX) / view.Zoom;
        float afterY = (my - view.PanY) / view.Zoom;

        Assert.Equal(beforeX, afterX, 2);
        Assert.Equal(beforeY, afterY, 2);
    }

    [Fact]
    public void Update_ConvergesTowardTheTargets()
    {
        var view = new ZoomPan();
        view.ZoomIn(); // one ZoomStep, to 1.12

        for (int i = 0; i < 200; i++)
            view.Update(0.016f);

        Assert.Equal(1.12f, view.Zoom, 2);
    }

    // One step in, 210 right of the view's center and 155 above it: the zoom and both pans have somewhere to go.
    [Fact]
    public void SnapToTargets_ArrivesAtOnce()
    {
        var view = new ZoomPan();
        view.ZoomAt(+120f, 610f, 145f, 800f, 600f);
        view.SnapToTargets();

        Assert.Equal(1.12f, view.Zoom, 3);
        Assert.Equal(-25.2f, view.PanX, 3);
        Assert.Equal(18.6f, view.PanY, 3);
        Assert.True(view.IsSettled);
    }

    // A target left behind would pull the picture back on the next frame.
    [Fact]
    public void Pan_MovesThePictureAtOnceAndItStaysThere()
    {
        var view = new ZoomPan();
        view.Pan(10f, 20f);

        Assert.Equal(10f, view.PanX);
        Assert.Equal(20f, view.PanY);

        view.Update(0.016f);

        Assert.Equal(10f, view.PanX);
        Assert.Equal(20f, view.PanY);
    }

    [Fact]
    public void IsSettled_IsFalseWhileAnimatingAndTrueOnceTheTargetsAreReached()
    {
        var view = new ZoomPan();
        Assert.True(view.IsSettled);

        view.Fit(1000, 1000, 500f, 500f);
        Assert.False(view.IsSettled);

        for (int i = 0; i < 200; i++) view.Update(0.016f);
        Assert.True(view.IsSettled);
    }

    [Fact]
    public void IsOneToOne_ReflectsTheTargetZoom()
    {
        var view = new ZoomPan();
        Assert.True(view.IsOneToOne);

        view.Fit(1000, 1000, 500f, 500f);
        Assert.False(view.IsOneToOne);

        view.SetOneToOne();
        Assert.True(view.IsOneToOne);
    }
}
