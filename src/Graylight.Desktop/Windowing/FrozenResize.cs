using Graylight.Desktop.Platform;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Windowing;

// Resizing with the mouse. DWM applies a window's geometry and its swap chain's frames independently, so a window
// resized on every mouse move can be composed with a frame of the previous size. During the gesture the window is
// parked once at the largest rectangle it can reach and only the drawn, apparent window follows the captured mouse.
sealed class FrozenResize(int minWidth, int minHeight)
{
    ResizeGesture _gesture;
    POINT _pressedAt;

    public bool IsActive { get; private set; }

    public RECT Apparent { get; private set; } // The window as it appears during the gesture, in screen coordinates.

    public Action<int, int, int, int, int, int>? Began; // Parked size, then apparent offset and size; returns after a frame.

    public Action<int, int, int, int>? Moved; // New apparent offset and size, drawn at the render loop's usual pace.

    public Action<int, int>? Ended; // The final size; returns once a frame without an offset is complete.

    // Content first, geometry second: the frame for the parked buffer is presented before the parked rectangle is
    // applied, so the first composition to see it has matching pixels. Shadow and border are left alone: the parked
    // edges sit on the edge of the virtual screen, so theirs fall off it.
    public void Begin(IntPtr hwnd, int edge)
    {
        GetWindowRect(hwnd, out RECT start);
        GetCursorPos(out _pressedAt);

        _gesture = new ResizeGesture(edge, start, Monitors.VirtualScreen());
        Apparent = start;

        IsActive = true;
        SetCapture(hwnd);
        ShowResizeCursor(edge);

        RECT parked = _gesture.Bounds;
        Began?.Invoke(parked.Width, parked.Height,
                      start.Left - parked.Left, start.Top - parked.Top, start.Width, start.Height);
        SetWindowPos(hwnd, IntPtr.Zero, parked.Left, parked.Top, parked.Width, parked.Height,
                     SWP_NOZORDER | SWP_NOACTIVATE);
    }

    public void Track()
    {
        GetCursorPos(out POINT cursor);
        Apparent = _gesture.Apparent(cursor.X - _pressedAt.X, cursor.Y - _pressedAt.Y, minWidth, minHeight);

        ShowResizeCursor(_gesture.Edge); // no WM_SETCURSOR is sent while the mouse is captured
        Moved?.Invoke(Apparent.Left - _gesture.Bounds.Left, Apparent.Top - _gesture.Bounds.Top,
                      Apparent.Width, Apparent.Height);
    }

    // Ends the gesture where the window appears to be. The capture is gone by now: losing it is what ends the gesture.
    public void Finish(IntPtr hwnd)
    {
        IsActive = false;
        Settle(hwnd, Apparent);
    }

    // Gives the gesture up: the window goes back to where it was when the gesture began, and the capture is let go.
    public void Cancel(IntPtr hwnd)
    {
        IsActive = false; // first, so that the capture's loss is not taken for the gesture's end
        ReleaseCapture();
        Settle(hwnd, _gesture.Start);
    }

    // As in Begin, the frame is complete before the rectangle that goes with it is applied.
    void Settle(IntPtr hwnd, RECT final)
    {
        Ended?.Invoke(final.Width, final.Height);
        SetWindowPos(hwnd, IntPtr.Zero, final.Left, final.Top, final.Width, final.Height,
                     SWP_NOZORDER | SWP_NOACTIVATE);
        ShowSystemCursor(IDC_ARROW);
    }

    static void ShowResizeCursor(int edge) => ShowSystemCursor(edge switch
    {
        HTLeft or HTRight => IDC_SIZEWE,
        HTTop or HTBottom => IDC_SIZENS,
        HTTopLeft or HTBottomRight => IDC_SIZENWSE,
        _ => IDC_SIZENESW,
    });
}
