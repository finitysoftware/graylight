using Graylight.Desktop.Platform;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Windowing;

// An owned window over every monitor that shows the picture while the viewer's window changes its rectangle. It is
// shown only for that long, because a window over everything takes the mouse from everything.
sealed class Stage
{
    public Stage(IntPtr owner)
    {
        Handle = CreateWindowEx(WS_EX_NOREDIRECTIONBITMAP, "STATIC", "", WS_POPUP, 0, 0, 0, 0,
                                owner, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
    }

    public IntPtr Handle { get; }

    public void Show()
    {
        RECT screen = Monitors.VirtualScreen();
        SetWindowPos(Handle, IntPtr.Zero, screen.Left, screen.Top, screen.Width, screen.Height,
                     SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    public void Hide() => ShowWindow(Handle, SW_HIDE);
}
