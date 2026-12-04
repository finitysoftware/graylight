using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Platform;

static unsafe class Monitors
{
    // The window opens on the monitor the cursor is on.
    public static RECT BoundsAtCursor()
    {
        GetCursorPos(out POINT cursor);
        return Bounds(cursor);
    }

    // Asked for every time, because monitors come and go.
    public static RECT VirtualScreen()
    {
        int left = GetSystemMetrics(SM_XVIRTUALSCREEN), top = GetSystemMetrics(SM_YVIRTUALSCREEN);
        return new RECT
        {
            Left = left,
            Top = top,
            Right = left + GetSystemMetrics(SM_CXVIRTUALSCREEN),
            Bottom = top + GetSystemMetrics(SM_CYVIRTUALSCREEN),
        };
    }

    // The whole monitor nearest the point, taskbar included.
    public static RECT Bounds(POINT point)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        GetMonitorInfo(MonitorFromPoint(point, MONITOR_DEFAULTTONEAREST), ref info);
        return info.rcMonitor;
    }
}
