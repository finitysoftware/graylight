using System.Runtime.InteropServices;
using Graylight.Desktop.Platform;
using Graylight.Desktop.Windowing;
using Xunit;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.UnitTests.Windowing;

// Real Windows messages sent to the real window procedure of the viewer's window, which is hidden except in the
// tests that need it on the screen.
[Collection(WindowCollection.Name)]
public sealed unsafe class ViewerWindowTests(WindowFixture fixture)
{
    const int Left = WindowFixture.Left, Top = WindowFixture.Top;
    const int Width = WindowFixture.Width, Height = WindowFixture.Height;

    ViewerWindow Window => fixture.Window;

    // A point the way mouse messages carry it in lParam.
    static nint Point(int x, int y) => unchecked((nint)(uint)(((y & 0xFFFF) << 16) | (x & 0xFFFF)));

    nint Send(uint message, nint wParam = 0, nint lParam = 0) => SendMessage(Window.Handle, message, wParam, lParam);

    // Runs a test body on the window's thread with the window's callbacks cleared before and after.
    void OnWindowThread(Action test) => fixture.Run(() =>
    {
        try { test(); }
        finally
        {
            Window.KeyHandler = null;
            Window.HitTestHandler = null;
            Window.MouseDown = Window.MouseMove = Window.MouseDoubleClick = null;
            Window.MouseWheel = null;
            Window.Resized = Window.CloseRequested = Window.CaptureLost = Window.NonClientMouseMove = null;
            Window.Resize.Began = null;
            Window.Resize.Moved = null;
            Window.Resize.Ended = null;
        }
    });

    [Fact]
    public void ClientArea_IsTheWholeWindow() => OnWindowThread(() =>
    {
        Window.GetClientSize(out int width, out int height);

        Assert.Equal((Width, Height), (width, height));
    });

    [Theory]
    [InlineData(1, 350, HTLeft)]
    [InlineData(Width - 2, 350, HTRight)]
    [InlineData(500, 1, HTTop)]
    [InlineData(500, Height - 2, HTBottom)]
    [InlineData(1, 1, HTTopLeft)]
    [InlineData(Width - 2, Height - 2, HTBottomRight)]
    public void HitTest_AlongTheEdges_ReportsTheSizingEdge(int clientX, int clientY, int expected) => OnWindowThread(() =>
    {
        Window.HitTestHandler = (_, _) => HTCaption; // the sizing band wins over whatever the app says

        Assert.Equal(expected, (int)Send(WM_NCHITTEST, 0, Point(Left + clientX, Top + clientY)));
    });

    [Fact]
    public void HitTest_InsideTheWindow_AsksTheAppWithClientCoordinates() => OnWindowThread(() =>
    {
        (int X, int Y) asked = default;
        Window.HitTestHandler = (x, y) =>
        {
            asked = (x, y);
            return HTCaption;
        };

        Assert.Equal(HTCaption, (int)Send(WM_NCHITTEST, 0, Point(Left + 500, Top + 20)));
        Assert.Equal((500, 20), asked);
    });

    [Fact]
    public void MinimumTrackSize_Is640By400() => OnWindowThread(() =>
    {
        MINMAXINFO info = default;

        Send(WM_GETMINMAXINFO, 0, (nint)(&info));

        Assert.Equal((640, 400), (info.MinTrackSize.X, info.MinTrackSize.Y));
    });

    [Fact]
    public void KeyDown_GoesToTheApp() => OnWindowThread(() =>
    {
        var keys = new List<(int Key, bool Repeated)>();
        Window.KeyHandler = (key, repeated) =>
        {
            keys.Add((key, repeated));
            return key == VK_LEFT;
        };

        Send(WM_KEYDOWN, VK_LEFT);
        Send(WM_KEYDOWN, VK_HOME);
        Send(WM_KEYDOWN, VK_LEFT, KeyWasDown); // the system is repeating it

        Assert.Equal([(VK_LEFT, false), (VK_HOME, false), (VK_LEFT, true)], keys);
    });

    [Fact]
    public void Minimize_FromAPressThatHoldsTheMouseCapture_MinimizesTheWindow() => OnWindowThread(() =>
    {
        Window.MouseDown = (_, _) => Window.Minimize();
        try
        {
            Send(WM_LBUTTONDOWN, 0, Point(30, 40)); // takes the capture, as a press on one of the bar's buttons does
            Window.PumpMessages();

            Assert.True(Window.IsMinimized);
        }
        finally
        {
            Send(WM_LBUTTONUP, 0, Point(30, 40));
            ShowWindow(Window.Handle, 4); // SW_SHOWNOACTIVATE: back to its bounds
            ShowWindow(Window.Handle, SW_HIDE);
        }
    });

    [Fact]
    public void LeftButton_ReportsClientPixelsAndHoldsTheCaptureWhileDown() => OnWindowThread(() =>
    {
        var events = new List<string>();
        Window.MouseDown = (x, y) => events.Add($"down {x},{y}");
        Window.MouseMove = (x, y) => events.Add($"move {x},{y}");
        Window.MouseDoubleClick = (x, y) => events.Add($"double {x},{y}");
        Window.CaptureLost = () => events.Add("capture lost");

        Send(WM_LBUTTONDOWN, 0, Point(30, 40));
        Send(WM_MOUSEMOVE, 0, Point(-5, 45)); // outside the window, as during a pan
        Send(WM_LBUTTONUP, 0, Point(31, 41));
        Send(WM_LBUTTONDBLCLK, 0, Point(32, 42));

        Assert.Equal(["down 30,40", "move -5,45", "capture lost", "double 32,42"], events);
    });

    // The wheel message carries screen coordinates, and the delta in the high word of wParam.
    [Theory]
    [InlineData(120)]
    [InlineData(-120)]
    public void MouseWheel_ReportsClientPixelsAndTheSignedDelta(int delta) => OnWindowThread(() =>
    {
        (int X, int Y, int Delta) wheel = default;
        Window.MouseWheel = (x, y, d) => wheel = (x, y, d);

        Send(WM_MOUSEWHEEL, (nint)(delta << 16), Point(Left + 30, Top + 50));

        Assert.Equal((30, 50, delta), wheel);
    });

    [Fact]
    public void Close_IsLeftToTheApp() => OnWindowThread(() =>
    {
        bool asked = false;
        Window.CloseRequested = () => asked = true;

        Send(WM_CLOSE);

        Assert.True(asked);
        Window.GetClientSize(out int width, out _);
        Assert.Equal(Width, width); // the window is still there
    });

    // The right edge is parked at the edge of the virtual screen; the others stay where they were.
    [Fact]
    public void PressOnAnEdge_ParksTheWindowAndEscapePutsItBack() => OnWindowThread(() =>
    {
        (int ParkedW, int ParkedH, int OffsetX, int OffsetY, int Width, int Height) began = default;
        (int Width, int Height) ended = default;
        int resized = 0, endings = 0;
        Window.Resize.Began = (pw, ph, ox, oy, w, h) => began = (pw, ph, ox, oy, w, h);
        Window.Resize.Ended = (w, h) =>
        {
            ended = (w, h);
            endings++;
        };
        Window.Resized = () => resized++;
        int virtualRight = GetSystemMetrics(SM_XVIRTUALSCREEN) + GetSystemMetrics(SM_CXVIRTUALSCREEN);

        Send(WM_NCLBUTTONDOWN, HTRight);

        Assert.True(Window.Resize.IsActive);
        Assert.Equal((virtualRight - Left, Height, 0, 0, Width, Height), began);
        Window.GetClientSize(out int parkedWidth, out _);
        Assert.Equal(virtualRight - Left, parkedWidth);

        Send(WM_KEYDOWN, VK_ESCAPE);

        Assert.False(Window.Resize.IsActive);
        Assert.Equal((Width, Height), ended);
        Assert.Equal(1, endings); // giving the capture up is not a second end
        Assert.True(resized > 0);
        Window.GetClientSize(out int width, out int height);
        Assert.Equal((Width, Height), (width, height));
    });

    // Ends by putting the window back where the other tests expect it.
    [Fact]
    public void DuringAResize_MouseMovesTrackTheGestureAndTheWheelIsIgnored() => OnWindowThread(() =>
    {
        int moved = 0, wheeled = 0, appMoves = 0;
        Window.Resize.Moved = (_, _, _, height) =>
        {
            moved++;
            Assert.Equal(Height, height); // a bottom-less drag never changes the height
        };
        Window.MouseWheel = (_, _, _) => wheeled++;
        Window.MouseMove = (_, _) => appMoves++;

        Send(WM_NCLBUTTONDOWN, HTLeft);
        Send(WM_MOUSEMOVE, 0, Point(10, 10));
        Send(WM_MOUSEWHEEL, (nint)(120 << 16), Point(Left + 30, Top + 50));
        Send(WM_LBUTTONUP);

        Assert.Equal((1, 0, 0), (moved, wheeled, appMoves));
        Assert.False(Window.Resize.IsActive);
        SetWindowPos(Window.Handle, IntPtr.Zero, Left, Top, Width, Height, SWP_NOZORDER | SWP_NOACTIVATE);
    });

    [Fact]
    public void DuringAResize_KeysOtherThanEscapeReachNobody() => OnWindowThread(() =>
    {
        var keys = new List<int>();
        Window.KeyHandler = (key, _) =>
        {
            keys.Add(key);
            return true;
        };

        Send(WM_NCLBUTTONDOWN, HTRight);
        Send(WM_KEYDOWN, VK_LEFT);

        Assert.Empty(keys);
        Assert.True(Window.Resize.IsActive); // and the gesture goes on

        Send(WM_KEYDOWN, VK_ESCAPE);
        Assert.Empty(keys);
        Assert.False(Window.Resize.IsActive);
    });

    // Another window took the capture, as on Alt-Tab. The app does not hear of a capture lost, which to it would be
    // the end of a pan. Nobody really took it here, so the test releases it and puts the window back.
    [Fact]
    public void DuringAResize_LosingTheCaptureEndsItWhereItIs() => OnWindowThread(() =>
    {
        (int Width, int Height) ended = default;
        int capturesLost = 0;
        Window.Resize.Ended = (w, h) => ended = (w, h);
        Window.CaptureLost = () => capturesLost++;

        Send(WM_NCLBUTTONDOWN, HTRight);
        Send(WM_CAPTURECHANGED);

        Assert.False(Window.Resize.IsActive);
        Assert.Equal((Width, Height), ended);
        Assert.Equal(0, capturesLost);

        ReleaseCapture();
        SetWindowPos(Window.Handle, IntPtr.Zero, Left, Top, Width, Height, SWP_NOZORDER | SWP_NOACTIVATE);
    });

    // A picture of one black pixel, for a window that the taskbar never shows.
    static TaskbarPicture AnyPicture() => new(new byte[4], 1, 1);

    // The return is played with the message Windows sends for it: the window of the tests is never shown, and
    // a window really maximized would cover the screen for a moment.
    [Fact]
    public void AWindowMinimizedByTheApp_SaysOnceThatItIsBackOverItsMonitor() => OnWindowThread(() =>
    {
        int returns = 0;
        Window.MinimizeAndReturn.ReturnedFromMinimized = () => returns++;
        try
        {
            Window.MinimizeAndReturn.CompleteMinimize(AnyPicture());
            Assert.True(Window.IsMinimized);
            Assert.Equal(0, returns);

            Send(WM_SIZE, (nint)SIZE_MAXIMIZED);
            Assert.Equal(1, returns);

            Send(WM_SIZE, (nint)SIZE_MAXIMIZED); // maximized again later, from its restored size
            Assert.Equal(1, returns);
        }
        finally
        {
            Window.MinimizeAndReturn.ReturnedFromMinimized = null;
            Send(WM_SIZE, (nint)SIZE_RESTORED);
            ShowWindow(Window.Handle, 4); // SW_SHOWNOACTIVATE: back to its bounds
            ShowWindow(Window.Handle, SW_HIDE);
        }
    });

    // Shown over its monitor for the moment the test takes: Windows gives the maximized window another size while the
    // app is minimizing it, which the window must not take for its return, giving the taskbar's picture up too early.
    [Fact]
    public void AWindowMinimizedByTheAppFromOverItsMonitor_SaysThatItIsBackOnlyWhenItIs() => OnWindowThread(() =>
    {
        int returns = 0;
        Window.MinimizeAndReturn.ReturnedFromMinimized = () => returns++;
        try
        {
            Window.MaximizeAndRestore.ShowMaximized();

            Window.MinimizeAndReturn.CompleteMinimize(AnyPicture());
            Assert.Equal(0, returns);

            ShowWindow(Window.Handle, SW_RESTORE); // as the taskbar brings it back
            Assert.Equal(1, returns);
        }
        finally
        {
            Window.MinimizeAndReturn.ReturnedFromMinimized = null;
            ShowWindow(Window.Handle, 4); // SW_SHOWNOACTIVATE: out of the taskbar, should the test have left it there
            ShowWindow(Window.Handle, 4); // and from over the monitor back to its bounds
            ShowWindow(Window.Handle, SW_HIDE);
        }
    });

    [Fact]
    public void RestoredBounds_OfAWindowThatIsNotMaximized_AreItsOwn() => OnWindowThread(() =>
    {
        RECT bounds = FullMonitorMaximize.RestoredBounds(Window.Handle);

        Assert.Equal((0, 0, Width, Height), (bounds.Left, bounds.Top, bounds.Width, bounds.Height));
    });

    // Shown as well: the restore is of a window over its monitor. Neither of the picture's moves changes what the
    // screen shows, nor does the frame, shifted by as much as the window will move; the window changes with no picture.
    [Fact]
    public void ARestoreIsCompleted_WithItsFrameAskedForFirst_AndThePictureInTheStageWhileTheWindowChanges() => OnWindowThread(() =>
    {
        try
        {
            Window.MaximizeAndRestore.ShowMaximized();
            GetWindowRect(Window.Handle, out RECT maximized);
            var steps = new List<(string Step, bool Maximized, bool StageShown)>();
            void Note(string step) => steps.Add((step, Window.IsMaximized, IsWindowVisible(Window.MaximizeAndRestore.Stage.Handle)));
            (int, int) cornerInStage = default;
            Window.MaximizeAndRestore.PictureToStage = (x, y) =>
            {
                cornerInStage = (x, y);
                Note("to stage");
            };
            Window.Resized = () => Note("resized");
            Window.MaximizeAndRestore.PictureToWindow = () => Note("to window");

            Window.MaximizeAndRestore.CompleteRestore(() => Note("frame"));

            Assert.Equal(
            [
                ("frame", true, true), ("to stage", true, true), ("resized", true, true), ("resized", false, true),
                ("to window", false, true),
            ], steps);
            Assert.Equal((maximized.Left - GetSystemMetrics(SM_XVIRTUALSCREEN), maximized.Top - GetSystemMetrics(SM_YVIRTUALSCREEN)),
                         cornerInStage);
            Assert.False(IsWindowVisible(Window.MaximizeAndRestore.Stage.Handle));
            GetWindowRect(Window.Handle, out RECT restored);
            Assert.Equal((Left, Top, Left + Width, Top + Height), (restored.Left, restored.Top, restored.Right, restored.Bottom));
        }
        finally
        {
            Window.MaximizeAndRestore.PictureToStage = null;
            Window.MaximizeAndRestore.PictureToWindow = null;
            ShowWindow(Window.Handle, 4); // SW_SHOWNOACTIVATE, should the test have left the window over its monitor
            ShowWindow(Window.Handle, SW_HIDE);
        }
    });

    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);

    // Shown, like the test above: maximizing is something Windows does to a window on the screen. The app is told
    // where the window is on its monitor and how large that is. The size then comes a row short first, and the last
    // row with the change of state: DWM takes a change of state in with the change of size that comes with it.
    [Fact]
    public void AMaximizeAskedOfTheWindow_IsTheAppsToDrawFirst_AndThenTheWindowCoversItsMonitor() => OnWindowThread(() =>
    {
        RECT monitor = Monitors.Bounds(new POINT { X = Left + Width / 2, Y = Top + Height / 2 });
        var asked = new List<(int, int, int, int, int, int)>();
        bool maximizedWhenAsked = true;
        var sizes = new List<(int, int)>();
        Window.MaximizeAndRestore.MaximizeFromRestored = (x, y, width, height, viewWidth, viewHeight) =>
        {
            asked.Add((x, y, width, height, viewWidth, viewHeight));
            maximizedWhenAsked = Window.IsMaximized;
        };
        Window.Resized = () =>
        {
            Window.GetClientSize(out int width, out int height);
            sizes.Add((width, height));
        };
        try
        {
            Send(WM_SYSCOMMAND, (nint)SC_MAXIMIZE);

            Assert.Equal([(Left - monitor.Left, Top - monitor.Top, Width, Height, monitor.Width, monitor.Height)], asked);
            Assert.False(maximizedWhenAsked);

            Assert.True(Window.IsMaximized);
            GetWindowRect(Window.Handle, out RECT covering);
            Assert.Equal((monitor.Left, monitor.Top, monitor.Right, monitor.Bottom),
                         (covering.Left, covering.Top, covering.Right, covering.Bottom));
            Assert.Equal([(monitor.Width, monitor.Height - 1), (monitor.Width, monitor.Height)], sizes);

            Send(WM_SYSCOMMAND, (nint)SC_MAXIMIZE); // asked of a window that is maximized already
            Assert.Single(asked);

            ShowWindow(Window.Handle, 4); // SW_SHOWNOACTIVATE: restored, to where it was before
            GetWindowRect(Window.Handle, out RECT back);
            Assert.Equal((Left, Top, Left + Width, Top + Height), (back.Left, back.Top, back.Right, back.Bottom));
        }
        finally
        {
            Window.MaximizeAndRestore.MaximizeFromRestored = null;
            ShowWindow(Window.Handle, 4);
            ShowWindow(Window.Handle, SW_HIDE);
        }
    });

    // As in a restore: the frame for the window over its monitor, shifted, and then the window changes with no
    // picture in it.
    [Fact]
    public void AMaximizeIsCarriedOut_WithThePictureInTheStageWhileTheWindowChanges() => OnWindowThread(() =>
    {
        const int further = 50; // not as far from the left of the screen as from its top
        SetWindowPos(Window.Handle, IntPtr.Zero, Left + further, Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        var steps = new List<(string Step, bool Maximized, bool StageShown)>();
        void Note(string step) => steps.Add((step, Window.IsMaximized, IsWindowVisible(Window.MaximizeAndRestore.Stage.Handle)));
        (int, int) cornerInStage = default;
        Window.MaximizeAndRestore.MaximizeFromRestored = (_, _, _, _, _, _) => Note("frame");
        Window.MaximizeAndRestore.PictureToStage = (x, y) =>
        {
            cornerInStage = (x, y);
            Note("to stage");
        };
        Window.Resized = () => Note("resized");
        Window.MaximizeAndRestore.PictureToWindow = () => Note("to window");
        try
        {
            Send(WM_SYSCOMMAND, (nint)SC_MAXIMIZE);

            Assert.Equal(
            [
                ("frame", false, true), ("to stage", false, true), ("resized", false, true), ("resized", true, true),
                ("to window", true, true),
            ], steps);
            Assert.Equal((Left + further - GetSystemMetrics(SM_XVIRTUALSCREEN), Top - GetSystemMetrics(SM_YVIRTUALSCREEN)),
                         cornerInStage);
            Assert.False(IsWindowVisible(Window.MaximizeAndRestore.Stage.Handle));
        }
        finally
        {
            Window.MaximizeAndRestore.MaximizeFromRestored = null;
            Window.MaximizeAndRestore.PictureToStage = null;
            Window.MaximizeAndRestore.PictureToWindow = null;
            ShowWindow(Window.Handle, 4); // SW_SHOWNOACTIVATE: restored, to where it was before
            SetWindowPos(Window.Handle, IntPtr.Zero, Left, Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            ShowWindow(Window.Handle, SW_HIDE);
        }
    });

    // From the taskbar's menu, for one: there is no rectangle on the screen for the scene to grow from.
    [Fact]
    public void AMaximizeAskedOfAMinimizedWindow_IsLeftToWindows() => OnWindowThread(() =>
    {
        int asked = 0;
        Window.MaximizeAndRestore.MaximizeFromRestored = (_, _, _, _, _, _) => asked++;
        try
        {
            ShowWindow(Window.Handle, SW_MINIMIZE);

            Send(WM_SYSCOMMAND, (nint)SC_MAXIMIZE);

            Assert.Equal(0, asked);
            Assert.True(Window.IsMaximized);
        }
        finally
        {
            Window.MaximizeAndRestore.MaximizeFromRestored = null;
            ShowWindow(Window.Handle, 4); // SW_SHOWNOACTIVATE: back to its bounds
            ShowWindow(Window.Handle, SW_HIDE);
        }
    });

    // Minimized by Windows, as from a window that does not cover its monitor: Windows draws both ways itself.
    [Fact]
    public void AWindowMinimizedByWindows_SaysNothingWhenItIsBack() => OnWindowThread(() =>
    {
        int returns = 0;
        Window.MinimizeAndReturn.ReturnedFromMinimized = () => returns++;
        try
        {
            ShowWindow(Window.Handle, SW_MINIMIZE);
            Assert.True(Window.IsMinimized);

            Send(WM_SIZE, (nint)SIZE_MAXIMIZED);

            Assert.Equal(0, returns);
        }
        finally
        {
            Window.MinimizeAndReturn.ReturnedFromMinimized = null;
            Send(WM_SIZE, (nint)SIZE_RESTORED);
            ShowWindow(Window.Handle, 4); // SW_SHOWNOACTIVATE: back to its bounds
            ShowWindow(Window.Handle, SW_HIDE);
        }
    });

    // The app minimized the window, and it came back to its restored size, not over the monitor: there is no way
    // back for the app to draw, and the next time it is maximized is no return.
    [Fact]
    public void AWindowMinimizedByTheApp_ThatComesBackAtItsRestoredSize_SaysNothing() => OnWindowThread(() =>
    {
        int returns = 0;
        Window.MinimizeAndReturn.ReturnedFromMinimized = () => returns++;
        try
        {
            Window.MinimizeAndReturn.CompleteMinimize(AnyPicture());

            Send(WM_SIZE, (nint)SIZE_RESTORED);
            Send(WM_SIZE, (nint)SIZE_MAXIMIZED);

            Assert.Equal(0, returns);
        }
        finally
        {
            Window.MinimizeAndReturn.ReturnedFromMinimized = null;
            Send(WM_SIZE, (nint)SIZE_RESTORED);
            ShowWindow(Window.Handle, 4); // SW_SHOWNOACTIVATE: back to its bounds
            ShowWindow(Window.Handle, SW_HIDE);
        }
    });

    // Only the sizing hit-test codes start the gesture; anything else is the system's or the app's business.
    [Fact]
    public void APressAwayFromTheEdges_DoesNotStartAResize() => OnWindowThread(() =>
    {
        Send(WM_NCLBUTTONDOWN, HTClient);

        Assert.False(Window.Resize.IsActive);
    });
}
