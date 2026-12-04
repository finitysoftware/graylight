using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Windowing;

// Maximize and restore transitions drawn by the app instead of DWM. DWM shows none out of a window that covers the
// monitor, and on the way in it resizes before the frame for that size exists, so the old frame shows at high refresh.
// MaximizeFromRestored therefore presents the frame for the monitor and returns once it is complete; only then is the
// window put over the monitor.
sealed unsafe class MaximizeAndRestore
{
    readonly IntPtr _hwnd;

    public MaximizeAndRestore(IntPtr hwnd)
    {
        _hwnd = hwnd;
        Stage = new Stage(hwnd);
    }

    public Stage Stage { get; } // Shows the picture while the window changes its rectangle.

    public bool IsRestoring { get; private set; } // CompleteRestore moves the maximized window, else held on its monitor.

    public Action<int, int, int, int>? RestoreFromMaximized; // Restored rect in client pixels; draw, then CompleteRestore.

    public Action<int, int, int, int, int, int>? MaximizeFromRestored; // Window rect within its monitor, monitor size.

    public Action<int, int>? PictureToStage; // At the window's corner, in stage coordinates, while the window changes.
    public Action? PictureToWindow;

    // The first show goes straight over the whole monitor, which happens without the caption. DWM holds back geometry
    // changes during its launch animation, so a later correction from the work area would show as a jump.
    public void ShowMaximized() => ChangeState(maximized: true);

    // False leaves the maximize to Windows, as for a minimized window, which has no rectangle on screen to grow from.
    public bool TryMaximize()
    {
        if (IsZoomed(_hwnd) || IsIconic(_hwnd) || MaximizeFromRestored is not { } grow) return false;

        GetWindowRect(_hwnd, out RECT window);
        RECT monitor = FullMonitorMaximize.MonitorOf(window);
        ChangeWithThePictureInTheStage(
            () => grow(window.Left - monitor.Left, window.Top - monitor.Top, window.Width, window.Height,
                       monitor.Width, monitor.Height),
            () => CoverAndMaximize(monitor));
        return true;
    }

    // False leaves the restore to Windows.
    public bool TryRestore()
    {
        if (!IsZoomed(_hwnd) || IsIconic(_hwnd) || RestoreFromMaximized is not { } animate) return false;

        RECT restored = FullMonitorMaximize.RestoredBounds(_hwnd);
        animate(restored.Left, restored.Top, restored.Width, restored.Height);
        return true;
    }

    // For the app to call once the screen shows the scene where the restored window will be. `presentRestored`
    // presents the restored window's frame, shifted to where the scene is now.
    public void CompleteRestore(Action presentRestored)
    {
        GetWindowRect(_hwnd, out RECT maximized);
        RECT restored = FullMonitorMaximize.RestoredBounds(_hwnd);

        ChangeWithThePictureInTheStage(presentRestored, () =>
        {
            IsRestoring = true;
            Place(maximized.Left + restored.Left, maximized.Top + restored.Top, restored.Width, restored.Height,
                  maximized: false);
            IsRestoring = false;
        });
    }

    // The stage does not move, so the window's change does not touch the picture in it, and no step changes what the
    // screen shows whenever it lands. Each step waits until the previous one is on screen; a window change reaches the
    // screen later than a picture, so it gets more compositions.
    void ChangeWithThePictureInTheStage(Action presentAhead, Action change)
    {
        GetWindowRect(_hwnd, out RECT window);
        Stage.Show();
        var corner = new POINT { X = window.Left, Y = window.Top };
        ScreenToClient(Stage.Handle, ref corner);

        presentAhead();
        AwaitCompositions(3);

        PictureToStage?.Invoke(corner.X, corner.Y);
        AwaitCompositions(1);

        change();
        AwaitCompositions(3);

        PictureToWindow?.Invoke();
        AwaitCompositions(1);
        Stage.Hide();
    }

    static void AwaitCompositions(int count)
    {
        for (int i = 0; i < count; i++) DwmFlush();
    }

    // Moving a window that is not maximized also moves where it restores to, so the placement is put back afterwards.
    void CoverAndMaximize(RECT monitor)
    {
        var placement = new WINDOWPLACEMENT { Length = (uint)sizeof(WINDOWPLACEMENT) };
        GetWindowPlacement(_hwnd, ref placement);

        Place(monitor.Left, monitor.Top, monitor.Width, monitor.Height, maximized: true);

        placement.ShowCmd = SW_SHOWMAXIMIZED;
        SetWindowPlacement(_hwnd, ref placement);
    }

    // The rectangle is set one row short and the state change adds that row: DWM takes a state change in with its
    // geometry change, and a restore that moved nothing stayed pending until the next resize and was animated then.
    void Place(int left, int top, int width, int height, bool maximized)
    {
        SetWindowPos(_hwnd, IntPtr.Zero, left, top, width, height - 1, SWP_NOZORDER | SWP_NOACTIVATE);
        ChangeState(maximized);
    }

    // DWM's own transition is off for the change; the window turns it back on once the change has settled.
    void ChangeState(bool maximized)
    {
        SetTransitionsDisabled(_hwnd, true);
        FullMonitorMaximize.SetCaption(_hwnd, maximized);
        ShowWindow(_hwnd, maximized ? SW_SHOWMAXIMIZED : SW_RESTORE);
        PostMessage(_hwnd, WM_APP_RESTORE_TRANSITIONS, 0, 0);
    }
}
