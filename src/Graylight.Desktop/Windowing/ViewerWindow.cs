using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Graylight.Application.Viewing;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Windowing;

// The viewer's one window on raw Win32, without frame or title bar. The Direct3D top bar reports HTCaption, so
// Windows moves, snaps and maximizes it as by a real title bar. The window procedure finds the one instance through a
// static field.
sealed unsafe class ViewerWindow : IDisposable
{
    const string ClassName = "GraylightWindow";

    static ViewerWindow? s_instance; // set before CreateWindowEx, whose messages already need it

    IntPtr _hwnd;
    IntPtr _icon;
    bool _dragCursor;

    readonly DragRestore _dragRestore = new();

    const int MinTrackWidth = 640; // Enforced by WM_GETMINMAXINFO for system sizing, by the frozen resize for the mouse's.
    const int MinTrackHeight = 400;

    public IntPtr Handle => _hwnd;

    public MaximizeAndRestore MaximizeAndRestore { get; }

    public MinimizeAndReturn MinimizeAndReturn { get; }

    public FrozenResize Resize { get; } = new(MinTrackWidth, MinTrackHeight);

    public bool InSizeMove { get; private set; } // In the system's modal move or size loop, which blocks the render loop.
    public bool IsMinimized => IsIconic(_hwnd);
    public bool IsMaximized => IsZoomed(_hwnd);

    public InterfaceScale Scale => InterfaceScale.FromDpi((int)GetDpiForWindow(_hwnd)); // Applied by the app, not Windows.

    public Func<int, bool, bool>? KeyHandler; // Virtual key, auto-repeat; false leaves the key to the system, as Alt+F4.

    public Func<int, int, int>? HitTestHandler; // Gets a point in client pixels and returns a hit-test code.

    public Action? NonClientMouseMove; // Mouse moves over the top bar, which counts as caption and gets no ordinary ones.

    public Action<int, int>? MouseDown, MouseMove, MouseDoubleClick; // Left button only, in client pixels.
    public Action<int, int, int>? MouseWheel; // x and y in client pixels, then the wheel delta

    public Action? Resized;

    public Action<int, int>? LiveResize; // Each modal size step, before the window takes it; returns once its frame is done.

    public Action? CloseRequested; // The app decides whether to close; Dispose destroys the window.

    public Action? CaptureLost; // The press's capture ended, by release or to another window (Alt-Tab); a pan is over.

    // Created hidden at the restored bounds. The framed style bits stay although WM_NCCALCSIZE hides the frame:
    // WS_THICKFRAME lets the shell snap the window, and WS_CAPTION gives the native minimize and restore animations
    // and a taskbar button that minimizes and restores reliably.
    public ViewerWindow(int x, int y, int width, int height)
    {
        s_instance = this;

        IntPtr instance = GetModuleHandle(null);

        fixed (char* className = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                style = CS_DBLCLKS, // without it no WM_LBUTTONDBLCLK is sent
                lpfnWndProc = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, nuint, nint, nint>)&StaticWndProc,
                hInstance = instance,
                hCursor = LoadCursor(IntPtr.Zero, (IntPtr)IDC_ARROW),
                hbrBackground = IntPtr.Zero, // there is no GDI surface to erase
                lpszClassName = (IntPtr)className,
            };
            if (RegisterClassEx(ref wc) == 0)
                throw new InvalidOperationException($"RegisterClassEx failed ({Marshal.GetLastPInvokeError()}).");
        }

        _hwnd = CreateWindowEx(
            WS_EX_NOREDIRECTIONBITMAP | WS_EX_APPWINDOW,
            ClassName, "",
            WS_POPUP | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_THICKFRAME
                | WS_CLIPCHILDREN | WS_CLIPSIBLINGS,
            x, y, width, height,
            IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException($"CreateWindowEx failed ({Marshal.GetLastPInvokeError()}).");

        MaximizeAndRestore = new MaximizeAndRestore(_hwnd);
        MinimizeAndReturn = new MinimizeAndReturn(_hwnd);
        TrySetIconFromExe();
    }

    void TrySetIconFromExe()
    {
        string? exePath = Environment.ProcessPath;
        if (exePath is null) return;

        IntPtr icon = ExtractIcon(GetModuleHandle(null), exePath, 0);
        if (icon == IntPtr.Zero) return; // the executable has no icon

        _icon = icon;
        SendMessage(_hwnd, WM_SETICON, ICON_BIG, icon);
        SendMessage(_hwnd, WM_SETICON, ICON_SMALL, icon);
    }

    // The commands of the caption buttons, sent the way the system sends its own, so they take the same path as the
    // taskbar's and the system menu's.
    public void Minimize() => PostSystemCommand(SC_MINIMIZE);

    public void ToggleMaximized() => PostSystemCommand(IsMaximized ? SC_RESTORE : SC_MAXIMIZE);

    // The press that leads here holds the capture, and the system carries out no command while a window holds it.
    void PostSystemCommand(uint command)
    {
        ReleaseCapture();
        PostMessage(_hwnd, WM_SYSCOMMAND, (nint)command, 0);
    }

    public void Hide() => ShowWindow(_hwnd, SW_HIDE);

    public void SetTitle(string title) => SetWindowText(_hwnd, title);

    public void GetClientSize(out int width, out int height)
    {
        GetClientRect(_hwnd, out var rect);
        width = rect.Width;
        height = rect.Height;
    }

    // During a frozen resize the client area is the parked rectangle, but callers think in the apparent window.
    public void GetCursorClientPosition(out int x, out int y, out bool insideClient)
    {
        GetCursorPos(out var pt);

        if (Resize.IsActive)
        {
            RECT apparent = Resize.Apparent;
            x = pt.X - apparent.Left;
            y = pt.Y - apparent.Top;
            insideClient = x >= 0 && y >= 0 && x < apparent.Width && y < apparent.Height;
            return;
        }

        ScreenToClient(_hwnd, ref pt);
        x = pt.X;
        y = pt.Y;
        GetClientRect(_hwnd, out var rect);
        insideClient = x >= 0 && y >= 0 && x < rect.Width && y < rect.Height;
    }

    // WM_SETCURSOR applies the choice only from the next mouse move on, so it is also applied now.
    public void SetDragCursor(bool dragging)
    {
        _dragCursor = dragging;
        ShowSystemCursor(dragging ? IDC_SIZEALL : IDC_ARROW);
    }

    public void PumpMessages()
    {
        while (PeekMessage(out var msg, IntPtr.Zero, 0, 0, PM_REMOVE))
        {
            TranslateMessage(in msg);
            DispatchMessage(in msg);
        }
    }

    // An exception must not propagate into the unmanaged caller.
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    static nint StaticWndProc(IntPtr hwnd, uint msg, nuint wParam, nint lParam)
    {
        var self = s_instance!;

        try
        {
            return self.WndProc(hwnd, msg, wParam, lParam);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ViewerWindow] WndProc exception: {ex}");
            return DefWindowProc(hwnd, msg, wParam, lParam);
        }
    }

    // Signed: screen coordinates are negative on a monitor left of or above the primary one.
    static int LoWordX(nint lParam) => unchecked((short)((ulong)lParam & 0xFFFF));
    static int HiWordY(nint lParam) => unchecked((short)(((ulong)lParam >> 16) & 0xFFFF));

    // Returning 0 from WM_NCCALCSIZE with the rectangle untouched makes the whole window client area; in the size loop
    // the frame for the new size is rendered there, before the window takes it. WM_NCACTIVATE gets lParam -1 so that
    // DefWindowProc does not paint the caption WS_CAPTION asks for. The WM_SIZE after WM_DPICHANGED resizes the swap
    // chain. The On* helpers return null when DefWindowProc is to go on with the message.
    nint WndProc(IntPtr hwnd, uint msg, nuint wParam, nint lParam)
    {
        if (Resize.IsActive && OnMessageDuringResize(hwnd, msg, wParam, lParam) is { } handled) return handled;
        if (MinimizeAndReturn.OnMessage(msg, lParam) is { } answered) return answered;

        switch (msg)
        {
            case WM_WINDOWPOSCHANGING:
                if (IsZoomed(hwnd) && !MaximizeAndRestore.IsRestoring)
                    FullMonitorMaximize.HoldOnMonitor((WINDOWPOS*)lParam);
                break; // DefWindowProc goes on with the adjusted position

            case WM_SYSCOMMAND when OnSystemCommand(wParam) is { } answer:
                return answer;

            case WM_NCACTIVATE:
                return DefWindowProc(hwnd, msg, wParam, -1);

            case WM_NCCALCSIZE when wParam != 0:
            {
                var rect = (RECT*)lParam; // in: proposed window rectangle; out: client rectangle
                if (IsZoomed(hwnd)) FullMonitorMaximize.ClampToMonitor(rect);

                if (InSizeMove) LiveResize?.Invoke(rect->Width, rect->Height);
                return 0;
            }

            case WM_GETMINMAXINFO:
            {
                var mmi = (MINMAXINFO*)lParam;
                mmi->MinTrackSize.X = MinTrackWidth;
                mmi->MinTrackSize.Y = MinTrackHeight;
                return 0;
            }

            case WM_NCHITTEST when OnNonClientHitTest(hwnd, lParam) is { } answer:
                return answer;

            case WM_NCMOUSEMOVE:
                if (_dragRestore.TryStart(hwnd, LiveResize)) return 0;
                NonClientMouseMove?.Invoke();
                break;

            case WM_NCLBUTTONDOWN when OnNonClientButtonDown(hwnd, (int)wParam) is { } answer:
                return answer;

            case WM_NCLBUTTONUP:
            case WM_NCLBUTTONDBLCLK:
                _dragRestore.Disarm();
                break; // on a double-click DefWindowProc maximizes or restores

            case WM_KEYDOWN:
                if (KeyHandler?.Invoke((int)wParam, (lParam & KeyWasDown) != 0) == true) return 0;
                break; // DefWindowProc handles the rest, such as Alt+F4

            case WM_LBUTTONDOWN:
                SetCapture(hwnd); // moves keep arriving when a pan leaves the window
                MouseDown?.Invoke(LoWordX(lParam), HiWordY(lParam));
                return 0;

            case WM_LBUTTONUP:
                ReleaseCapture(); // WM_CAPTURECHANGED follows, and with it CaptureLost or the end of a resize
                return 0;

            case WM_LBUTTONDBLCLK:
                MouseDoubleClick?.Invoke(LoWordX(lParam), HiWordY(lParam));
                return 0;

            case WM_MOUSEMOVE:
                if (_dragRestore.TryStart(hwnd, LiveResize)) return 0; // a fast drag can leave the top bar early
                MouseMove?.Invoke(LoWordX(lParam), HiWordY(lParam));
                return 0;

            case WM_MOUSEWHEEL:
            {
                var pt = new POINT { X = LoWordX(lParam), Y = HiWordY(lParam) }; // screen coordinates, unlike the rest
                ScreenToClient(hwnd, ref pt);
                int delta = HiWordY((nint)wParam);
                MouseWheel?.Invoke(pt.X, pt.Y, delta);
                return 0;
            }

            case WM_CAPTURECHANGED:
                CaptureLost?.Invoke();
                break;

            case WM_SETCURSOR:
                if ((lParam & 0xFFFF) == HTClient)
                {
                    ShowSystemCursor(_dragCursor ? IDC_SIZEALL : IDC_ARROW);
                    return 1;
                }
                break;

            case WM_ENTERSIZEMOVE:
                InSizeMove = true;
                break;

            case WM_SIZE when OnSize(hwnd, wParam) is { } answer:
                return answer;

            case WM_APP_RESTORE_TRANSITIONS:
                SetTransitionsDisabled(hwnd, false);
                return 0;

            case WM_APP_ENFORCE_FULLSCREEN:
                if (IsZoomed(hwnd)) FullMonitorMaximize.CoverMonitor(hwnd);
                return 0;

            case WM_EXITSIZEMOVE:
                InSizeMove = false;
                Resized?.Invoke(); // one ordinary pass now that the render loop runs again
                break;

            case WM_DPICHANGED:
            {
                var suggested = *(RECT*)lParam; // the rectangle Windows suggests for the new DPI
                SetWindowPos(hwnd, IntPtr.Zero, suggested.Left, suggested.Top, suggested.Width, suggested.Height,
                             SWP_NOZORDER | SWP_NOACTIVATE);
                return 0;
            }

            case WM_ERASEBKGND:
                return 1; // there is no GDI surface to erase

            case WM_CLOSE:
                CloseRequested?.Invoke();
                return 0;
        }

        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    // During a mouse resize the gesture has mouse and keyboard to itself. Escape cancels it and other keys are ignored.
    // Losing the capture, by release or to another window, finishes it, and the app hears of no lost capture.
    nint? OnMessageDuringResize(IntPtr hwnd, uint msg, nuint wParam, nint lParam)
    {
        switch (msg)
        {
            case WM_MOUSEMOVE:
                Resize.Track();
                return 0;

            case WM_KEYDOWN:
                if ((int)wParam == VK_ESCAPE) Resize.Cancel(hwnd);
                return 0;

            case WM_MOUSEWHEEL:
                return 0; // the coordinates would be those of the parked window

            case WM_CAPTURECHANGED:
                Resize.Finish(hwnd);
                return DefWindowProc(hwnd, msg, wParam, lParam);

            default:
                return null;
        }
    }

    // Maximizing, and restoring or minimizing the maximized window, is the app's to draw when it has asked for that.
    nint? OnSystemCommand(nuint wParam)
    {
        uint command = (uint)wParam & 0xFFF0;
        if (command == SC_MAXIMIZE && MaximizeAndRestore.TryMaximize()) return 0;
        if (command == SC_RESTORE && MaximizeAndRestore.TryRestore()) return 0;
        if (command == SC_MINIMIZE && MinimizeAndReturn.TryMinimize()) return 0;
        return null; // DefWindowProc carries out the command
    }

    // The sizing band comes first, so along the top edge it wins over the top bar, as on a framed window.
    nint? OnNonClientHitTest(IntPtr hwnd, nint lParam)
    {
        var pt = new POINT { X = LoWordX(lParam), Y = HiWordY(lParam) };
        ScreenToClient(hwnd, ref pt);

        if (!IsZoomed(hwnd))
        {
            int edge = ResizeBorderHitTest(hwnd, pt.X, pt.Y);
            if (edge != 0) return edge;
        }

        return HitTestHandler?.Invoke(pt.X, pt.Y);
    }

    // A press on an edge or corner starts the frozen resize in place of the system's resize loop. A press on the
    // maximized window's top bar is swallowed and only arms the drag-restore.
    nint? OnNonClientButtonDown(IntPtr hwnd, int hit)
    {
        if (hit >= HTLeft && hit <= HTBottomRight && !IsZoomed(hwnd))
        {
            Resize.Begin(hwnd, hit);
            return 0;
        }
        if (hit == HTCaption && IsZoomed(hwnd))
        {
            _dragRestore.Arm();
            return 0;
        }
        return null; // to DefWindowProc, which runs the system's move loop for a press on the caption
    }

    // The maximized case comes before the early return, so it also covers a snap-maximize during a drag. Covering the
    // monitor is posted because a SetWindowPos inside WM_SIZE is undone when the system finishes maximizing; after
    // that WM_WINDOWPOSCHANGING holds the window there. In the size loop WM_NCCALCSIZE has already rendered this size.
    nint? OnSize(IntPtr hwnd, nuint how)
    {
        if (how == SIZE_MAXIMIZED)
        {
            FullMonitorMaximize.SetCaption(hwnd, maximized: true);
            PostMessage(hwnd, WM_APP_ENFORCE_FULLSCREEN, 0, 0);
        }
        else if (how == SIZE_RESTORED)
        {
            FullMonitorMaximize.SetCaption(hwnd, maximized: false);
        }
        if (InSizeMove && how != SIZE_MINIMIZED) return 0;
        Resized?.Invoke(); // maximize, restore or a DPI change, with the render loop running

        MinimizeAndReturn.OnSize(how);
        return null;
    }

    // The client area is the whole window, so the sizing band is measured from the client edges.
    static int ResizeBorderHitTest(IntPtr hwnd, int x, int y)
    {
        GetClientRect(hwnd, out var client);
        int bandX = Math.Max(4, GetSystemMetrics(SM_CXSIZEFRAME) + GetSystemMetrics(SM_CXPADDEDBORDER));
        int bandY = Math.Max(4, GetSystemMetrics(SM_CYSIZEFRAME) + GetSystemMetrics(SM_CXPADDEDBORDER));

        return ResizeGesture.EdgeAt(x, y, client.Width, client.Height, bandX, bandY);
    }

    public void Dispose()
    {
        DestroyWindow(_hwnd);
        if (_icon != IntPtr.Zero) DestroyIcon(_icon);
        s_instance = null;
    }
}
