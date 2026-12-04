using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Windowing;

// Minimize and return transitions drawn by the app, since DWM shows none out of a window that covers the monitor.
// The way down ends on an empty frame, so while minimized the taskbar is given the picture from before it.
sealed class MinimizeAndReturn(IntPtr hwnd)
{
    TaskbarPicture? _picture; // Set only while minimized by CompleteMinimize.

    public Action? MinimizeFromMaximized; // Instead of minimizing: draw the way down, then call CompleteMinimize.

    public Action? ReturnedFromMinimized; // Back from CompleteMinimize, showing nothing as DWM's way back is off; draw one.

    // False leaves the minimize to Windows.
    public bool TryMinimize()
    {
        if (!IsZoomed(hwnd) || IsIconic(hwnd) || MinimizeFromMaximized is not { } fade) return false;

        fade();
        return true;
    }

    // For the app to call after an empty frame, which stays visible until DWM takes the window off a moment later.
    // DWM's transitions stay off until the window is back. The caption stays off: with it Windows would move the
    // window to the work area now, and that resize would look like its return.
    public void CompleteMinimize(TaskbarPicture picture)
    {
        _picture = picture;
        SetProvidesTaskbarPicture(true);
        SetTransitionsDisabled(hwnd, true);
        ShowWindow(hwnd, SW_MINIMIZE);
    }

    // DWM asks for the picture small, for the taskbar button's thumbnail, and whole, for the live preview. Null for
    // any other message and while the window is not minimized.
    public nint? OnMessage(uint msg, nint lParam)
    {
        if (_picture is null) return null;

        switch (msg)
        {
            case WM_DWMSENDICONICTHUMBNAIL:
                _picture.SendSmall(hwnd, (int)(lParam >> 16) & 0xFFFF, (int)lParam & 0xFFFF);
                return 0;

            case WM_DWMSENDICONICLIVEPREVIEWBITMAP:
                _picture.SendWhole(hwnd);
                return 0;

            default:
                return null;
        }
    }

    // Any size but the minimized one means the window is back.
    public void OnSize(nuint how)
    {
        if (_picture is null || how == SIZE_MINIMIZED) return;

        _picture = null;
        SetProvidesTaskbarPicture(false);
        PostMessage(hwnd, WM_APP_RESTORE_TRANSITIONS, 0, 0);
        if (how == SIZE_MAXIMIZED) ReturnedFromMinimized?.Invoke();
    }

    // Whether DWM asks the window for its picture in the taskbar or takes it from what the window last showed.
    void SetProvidesTaskbarPicture(bool provides)
    {
        int value = provides ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_FORCE_ICONIC_REPRESENTATION, ref value, sizeof(int));
        DwmSetWindowAttribute(hwnd, DWMWA_HAS_ICONIC_BITMAP, ref value, sizeof(int));
        DwmInvalidateIconicBitmaps(hwnd);
    }
}
