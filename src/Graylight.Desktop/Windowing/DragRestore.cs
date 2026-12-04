using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Windowing;

// Restores the maximized window under the cursor when its top bar is dragged, which the system does not do for a
// frameless window. A press only arms it; past the drag threshold the window is restored and handed to the system's
// move loop for moving and snapping. A plain click does nothing; a double-click is left to the system.
sealed class DragRestore
{
    POINT _pressedAt;
    bool _armed;

    public void Arm()
    {
        GetCursorPos(out _pressedAt);
        _armed = true;
    }

    public void Disarm() => _armed = false;

    // Called on every mouse move; true when the drag began and that move is spent. The system move loop entered here
    // is modal and blocks the render loop, so `renderAtSize` draws the restored frame first, and the press is re-sent
    // so it reaches the move loop now that the window is no longer maximized.
    public bool TryStart(IntPtr hwnd, Action<int, int>? renderAtSize)
    {
        if (!_armed) return false;

        if (GetKeyState(VK_LBUTTON) >= 0)
        {
            _armed = false; // released without dragging: a plain click
            return false;
        }

        GetCursorPos(out POINT cursor);
        if (Math.Abs(cursor.X - _pressedAt.X) <= Math.Max(GetSystemMetrics(SM_CXDRAG), 2)
            && Math.Abs(cursor.Y - _pressedAt.Y) <= Math.Max(GetSystemMetrics(SM_CYDRAG), 2))
        {
            return false; // not a drag yet
        }

        _armed = false;
        RestoreUnder(hwnd, cursor);

        GetClientRect(hwnd, out RECT client);
        renderAtSize?.Invoke(client.Width, client.Height);

        SendMessage(hwnd, WM_NCLBUTTONDOWN, HTCaption, PackPoint(cursor));
        return true;
    }

    // The cursor keeps its horizontal proportion along the top bar and its distance from the top edge, so the grabbed
    // point stays under it.
    static void RestoreUnder(IntPtr hwnd, POINT cursor)
    {
        GetWindowRect(hwnd, out RECT maximized);

        RECT restored = FullMonitorMaximize.RestoredBounds(hwnd);
        int width = restored.Width, height = restored.Height;

        double fractionX = Math.Clamp((cursor.X - maximized.Left) / (double)maximized.Width, 0.0, 1.0);
        int offsetY = Math.Clamp(cursor.Y - maximized.Top, 0, 64);

        ShowWindow(hwnd, SW_RESTORE);
        SetWindowPos(hwnd, IntPtr.Zero, cursor.X - (int)(width * fractionX), cursor.Y - offsetY, width, height,
                     SWP_NOZORDER | SWP_NOACTIVATE);
    }

    // A screen point the way mouse messages carry it in lParam.
    static nint PackPoint(POINT point) => unchecked((nint)(uint)(((point.Y & 0xFFFF) << 16) | (point.X & 0xFFFF)));
}
