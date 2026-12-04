namespace Graylight.Application.Viewing;

// The window animations the viewer draws in place of the system's: the launch entrance, into and out of maximized,
// and down to the taskbar and back. Each frame it says where in the window the scene is drawn, and when one ends.
public sealed class WindowAnimations
{
    readonly LaunchAnimation _launch = new();
    RectangleAnimation? _restore;
    TaskbarAnimation? _minimize;
    TaskbarAnimation? _raise;
    RectangleAnimation? _maximize;

    public bool IsRunning => _launch.IsRunning || _restore is not null || _minimize is not null || _raise is not null
                          || _maximize is not null;

    // Ends the entrance without the way-in ending that Advance would report.
    public void StopLaunch() => _launch.Stop();

    // Shrinks the scene to the restored window's rectangle, taking over from a running maximize. A second request
    // while the first is running changes nothing.
    public void BeginRestore(int fromX, int fromY, int fromWidth, int fromHeight, int x, int y, int width, int height)
    {
        _maximize = null;
        _restore ??= new RectangleAnimation(fromX, fromY, fromWidth, fromHeight, x, y, width, height);
    }

    // Takes over from a raise that is still running.
    public void BeginMinimize(int viewWidth, int viewHeight)
    {
        _raise = null;
        _minimize ??= TaskbarAnimation.Down(viewWidth, viewHeight);
    }

    // A second request while the first is running changes nothing.
    public void BeginRaise(int viewWidth, int viewHeight) => _raise ??= TaskbarAnimation.Up(viewWidth, viewHeight);

    // Grows the view from the window's former rectangle within it to the whole view.
    public void BeginMaximize(int x, int y, int width, int height, int viewWidth, int viewHeight)
        => _maximize = new RectangleAnimation(x, y, width, height, 0, 0, viewWidth, viewHeight);

    // Where the scene is drawn in the client area now and how opaque, or null when no animation places it.
    // `wayInEnded` is set by the one call in which the entrance, the raise or the maximize reaches full size; from
    // then on the scene covers the window again.
    public (int X, int Y, int Width, int Height, float Opacity)? Advance(double nowSeconds, int clientWidth,
                                                                         int clientHeight, out bool wayInEnded)
    {
        (int, int, int, int, float)? placed = null;
        wayInEnded = false;

        if (_launch.IsRunning)
        {
            var (x, y, width, height) = _launch.Advance(nowSeconds, clientWidth, clientHeight);
            wayInEnded = !_launch.IsRunning;
            if (!wayInEnded) placed = (x, y, width, height, 1f);
        }

        if (_raise is not null)
        {
            var frame = _raise.Advance(nowSeconds);
            if (_raise.IsRunning)
            {
                placed = frame;
            }
            else
            {
                _raise = null;
                wayInEnded = true;
            }
        }

        if (_maximize is not null)
        {
            var (x, y, width, height) = _maximize.Advance(nowSeconds);
            if (_maximize.IsRunning)
            {
                placed = (x, y, width, height, 1f);
            }
            else
            {
                _maximize = null;
                wayInEnded = true;
            }
        }

        if (_restore is not null)
        {
            var (x, y, width, height) = _restore.Advance(nowSeconds);
            placed = (x, y, width, height, 1f);
        }

        if (_minimize is not null) placed = _minimize.Advance(nowSeconds);

        return placed;
    }

    // True once the restore has placed its last frame, where the restored window will be; asking clears it, so the
    // answer comes once.
    public bool TakeEndedRestore()
    {
        if (_restore is not { IsRunning: false }) return false;

        _restore = null;
        return true;
    }

    // The same for the minimize, whose last frame shows nothing.
    public bool TakeEndedMinimize()
    {
        if (_minimize is not { IsRunning: false }) return false;

        _minimize = null;
        return true;
    }
}
