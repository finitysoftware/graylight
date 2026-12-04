using System.Runtime.InteropServices;
using Graylight.Desktop.Windowing;
using Xunit;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.UnitTests.Windowing;

// On the real screen, for the moment a test takes: a dark square above every other window, and a stage that the
// square owns. What the screen shows is read back from the screen.
[Collection(WindowCollection.Name)]
public sealed class StageTests(WindowFixture fixture)
{
    const int Left = 300, Top = 300, Size = 200;

    static readonly POINT Middle = new() { X = Left + Size / 2, Y = Top + Size / 2 };

    [Fact]
    public void AShownStage_CoversEveryMonitor_AndIsNotThereOnceItIsHidden() => OnScreen((_, stage) =>
    {
        stage.Show();

        Assert.True(IsWindowVisible(stage.Handle));
        GetWindowRect(stage.Handle, out RECT covered);
        int left = GetSystemMetrics(SM_XVIRTUALSCREEN), top = GetSystemMetrics(SM_YVIRTUALSCREEN);
        Assert.Equal((left, top, left + GetSystemMetrics(SM_CXVIRTUALSCREEN), top + GetSystemMetrics(SM_CYVIRTUALSCREEN)),
                     (covered.Left, covered.Top, covered.Right, covered.Bottom));

        stage.Hide();

        Assert.False(IsWindowVisible(stage.Handle));
    });

    [Fact]
    public void AShownStage_IsAboveItsOwner_AndShowsNothingOfItsOwn() => OnScreen((dark, stage) =>
    {
        uint colour = ColourAt(Middle);

        stage.Show();
        Settle();

        Assert.Equal(dark, GetWindow(stage.Handle, 4)); // GW_OWNER
        Assert.Equal(colour, ColourAt(Middle));
    });

    [Fact]
    public void AShownStage_StaysUnderTheWindowsAboveItsOwner() => OnScreen((_, stage) =>
    {
        const uint visible = 0x10000000, notActivated = 0x08000000, topmost = 0x00000008;
        IntPtr above = CreateWindowEx(notActivated | topmost, "STATIC", "", WS_POPUP | visible, Left, Top, 10, 10,
                                      IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
        try
        {
            stage.Show();

            IntPtr under = above;
            while (under != IntPtr.Zero && under != stage.Handle) under = GetWindow(under, 2); // GW_HWNDNEXT
            Assert.Equal(stage.Handle, under);
        }
        finally
        {
            DestroyWindow(above);
        }
    });

    [Fact]
    public void AShownStage_TakesNoActivation() => OnScreen((_, stage) =>
    {
        IntPtr active = GetActiveWindow();

        stage.Show();

        Assert.Equal(active, GetActiveWindow());
    });

    // Runs the test on the window's thread with the dark square on the screen and a stage of it that is not shown.
    void OnScreen(Action<IntPtr, Stage> test) => fixture.Run(() =>
    {
        const uint darkRect = 0x4, visible = 0x10000000;
        const uint notActivated = 0x08000000, topmost = 0x00000008;
        IntPtr dark = CreateWindowEx(notActivated | topmost, "STATIC", "", WS_POPUP | visible | darkRect,
                                     Left, Top, Size, Size,
                                     IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
        try
        {
            Settle();
            test(dark, new Stage(dark));
        }
        finally
        {
            DestroyWindow(dark); // and its stage with it
        }
    });

    // Lets the square paint and gives DWM the time to show what has changed.
    void Settle()
    {
        fixture.Window.PumpMessages();
        DwmFlush();
        DwmFlush();
        DwmFlush();
    }

    static uint ColourAt(POINT point)
    {
        IntPtr screen = GetDC(IntPtr.Zero);
        uint colour = GetPixel(screen, point.X, point.Y);
        ReleaseDC(IntPtr.Zero, screen);
        return colour;
    }

    [DllImport("user32")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32")] static extern uint GetPixel(IntPtr dc, int x, int y);
    [DllImport("user32")] static extern IntPtr GetActiveWindow();
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr hwnd, uint which);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);
}
