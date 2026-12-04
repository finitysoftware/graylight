using Graylight.Desktop.Platform;

using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Windowing;

// Maximized means the whole monitor, taskbar included, not the work area. The window manager keeps a captioned
// maximized window at the work area and the shell puts the taskbar behind a window only without a caption, so the
// caption comes off while maximized.
static unsafe class FullMonitorMaximize
{
    // For WM_WINDOWPOSCHANGING while maximized: replaces each size with the monitor the proposed one lands on.
    // WM_GETMINMAXINFO cannot do this dependably, because its values are relative to the primary monitor.
    public static void HoldOnMonitor(WINDOWPOS* pos)
    {
        if ((pos->Flags & SWP_NOSIZE) != 0 || pos->Cx <= 0 || pos->Cy <= 0) return;

        RECT monitor = Monitors.Bounds(new POINT { X = pos->X + pos->Cx / 2, Y = pos->Y + pos->Cy / 2 });

        pos->X = monitor.Left;
        pos->Y = monitor.Top;
        pos->Cx = monitor.Width;
        pos->Cy = monitor.Height;
    }

    // For WM_NCCALCSIZE while maximized, proposed larger than the monitor by the frame width: clamps the client area
    // to the monitor to keep the top bar and thumbnail strip on screen. The monitor comes from the proposed rectangle
    // because during a restore from minimized the window still sits at -32000. An empty intersection is not applied:
    // an invisible window is worse than a frame that overhangs the monitor.
    public static void ClampToMonitor(RECT* rect)
    {
        RECT monitor = MonitorOf(*rect);

        int left = Math.Max(rect->Left, monitor.Left);
        int top = Math.Max(rect->Top, monitor.Top);
        int right = Math.Min(rect->Right, monitor.Right);
        int bottom = Math.Min(rect->Bottom, monitor.Bottom);

        if (right <= left || bottom <= top) return;

        rect->Left = left;
        rect->Top = top;
        rect->Right = right;
        rect->Bottom = bottom;
    }

    // Nothing visible changes, because the window makes its whole area client area with either style.
    public static void SetCaption(IntPtr hwnd, bool maximized)
    {
        nint style = GetWindowLongPtr(hwnd, GWL_STYLE);
        bool hasCaption = (style & WS_CAPTION) == WS_CAPTION;
        if (maximized != hasCaption) return;

        SetWindowLongPtr(hwnd, GWL_STYLE, maximized ? style & ~(nint)WS_CAPTION : style | (nint)WS_CAPTION);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    // Where the window goes when restored, relative to where it is now. NormalPosition is in workspace coordinates,
    // which differ from screen coordinates with the taskbar along the top or the left edge.
    public static RECT RestoredBounds(IntPtr hwnd)
    {
        var placement = new WINDOWPLACEMENT { Length = (uint)sizeof(WINDOWPLACEMENT) };
        GetWindowPlacement(hwnd, ref placement);
        RECT restored = placement.NormalPosition;

        GetWindowRect(hwnd, out RECT window);
        var center = new POINT { X = (window.Left + window.Right) / 2, Y = (window.Top + window.Bottom) / 2 };
        var monitor = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        GetMonitorInfo(MonitorFromPoint(center, MONITOR_DEFAULTTONEAREST), ref monitor);

        int dx = monitor.rcWork.Left - monitor.rcMonitor.Left - window.Left;
        int dy = monitor.rcWork.Top - monitor.rcMonitor.Top - window.Top;
        return new RECT
        {
            Left = restored.Left + dx,
            Top = restored.Top + dy,
            Right = restored.Right + dx,
            Bottom = restored.Bottom + dy,
        };
    }

    // The monitor a window's centre is on, which is the one it is maximized onto.
    public static RECT MonitorOf(RECT window)
        => Monitors.Bounds(new POINT { X = (window.Left + window.Right) / 2, Y = (window.Top + window.Bottom) / 2 });

    public static void CoverMonitor(IntPtr hwnd)
    {
        GetWindowRect(hwnd, out RECT rect);
        RECT monitor = MonitorOf(rect);

        bool alreadyThere = rect.Left == monitor.Left && rect.Top == monitor.Top
                         && rect.Right == monitor.Right && rect.Bottom == monitor.Bottom;
        if (!alreadyThere)
            SetWindowPos(hwnd, IntPtr.Zero, monitor.Left, monitor.Top, monitor.Width, monitor.Height,
                         SWP_NOZORDER | SWP_NOACTIVATE);
    }
}
