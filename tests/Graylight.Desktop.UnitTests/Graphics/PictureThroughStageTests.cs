using System.Numerics;
using System.Runtime.InteropServices;
using Graylight.Desktop.Graphics;
using Xunit;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.UnitTests.Graphics;

// On the real screen: a topmost window and stage at the screen's corner, and a device presenting a magenta square in
// the corner of its frames. Where the square is, is read back from the screen.
[Collection(WindowCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class PictureThroughStageTests(WindowFixture fixture)
{
    const int Width = 640, Height = 480, Square = 100;
    const int PlaceX = 700, PlaceY = 60; // Outside the window, and clear of what other tests put on the screen.

    readonly GraphicsDevice _graphics = new();

    [Fact]
    public void ThePictureShownThroughTheStage_IsWhereTheWindowsCornerIsPutInIt_UntilItIsBackInTheWindow() => OnScreen(() =>
    {
        PresentTheSquare();
        Settle();
        Assert.True(SquareIsAt(0, 0));

        _graphics.ShowThroughStage(PlaceX, PlaceY);
        Settle();

        Assert.True(SquareIsAt(PlaceX, PlaceY));
        Assert.False(SquareIsAt(0, 0));

        _graphics.ShowInWindow();
        Settle();

        Assert.True(SquareIsAt(0, 0));
        Assert.False(SquareIsAt(PlaceX, PlaceY));
    });

    [Fact]
    public void ShiftedFrames_AreShownThatFarFromWhereFramesWere_AndInTheWindowsCornerOnceThePictureIsBackInIt() => OnScreen(() =>
    {
        PresentTheSquare();
        _graphics.ShowThroughStage(PlaceX, PlaceY);

        _graphics.ShiftFrames(40, 30);
        Settle();

        Assert.True(SquareIsAt(PlaceX, PlaceY)); // the shift comes with the next frame

        PresentTheSquare();
        Settle();

        Assert.True(SquareIsAt(PlaceX + 40, PlaceY + 30));

        _graphics.ShowInWindow();
        Settle();

        Assert.True(SquareIsAt(0, 0));

        _graphics.ShowThroughStage(PlaceX, PlaceY);
        Settle();

        Assert.True(SquareIsAt(PlaceX, PlaceY)); // the shift ended with the trip back
    });

    [Fact]
    public void AShift_AddsToTheOnesBeforeIt() => OnScreen(() =>
    {
        _graphics.ShowThroughStage(PlaceX, PlaceY);

        _graphics.ShiftFrames(40, 30);
        _graphics.ShiftFrames(-25, 10);
        PresentTheSquare();
        Settle();

        Assert.True(SquareIsAt(PlaceX + 15, PlaceY + 40));
    });

    // Runs the test on the window's thread, with both windows on the screen and the device drawing for them.
    void OnScreen(Action test) => fixture.Run(() =>
    {
        IntPtr window = OnTop(Width, Height);
        IntPtr stage = OnTop(PlaceX + 2 * Square, PlaceY + 2 * Square);
        _graphics.Init(window, stage, Width, Height);
        _graphics.ClearTransparent = true;
        try
        {
            test();
        }
        finally
        {
            _graphics.Dispose();
            DestroyWindow(stage);
            DestroyWindow(window);
        }
    });

    static IntPtr OnTop(int width, int height)
    {
        const uint visible = 0x10000000;
        const uint notActivated = 0x08000000, topmost = 0x00000008;
        return CreateWindowEx(WS_EX_NOREDIRECTIONBITMAP | notActivated | topmost, "STATIC", "", WS_POPUP | visible,
                              0, 0, width, height, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
    }

    void PresentTheSquare()
    {
        ViewConstants square = ViewConstants.PixelRect(0, 0, Square, Square, Width, Height);

        _graphics.BeginFrame();
        _graphics.SetViewportAndScissor(0, 0, Width, Height);
        _graphics.DrawSolid(square, new Vector4(1f, 0f, 1f, 1f));
        _graphics.EndFrame();
    }

    // Gives DWM the time to show what has changed.
    static void Settle()
    {
        DwmFlush();
        DwmFlush();
        DwmFlush();
    }

    // Whether the screen shows the square with its corner there: magenta just inside two opposite corners.
    static bool SquareIsAt(int x, int y)
        => IsMagenta(x + 2, y + 2) && IsMagenta(x + Square - 3, y + Square - 3);

    static bool IsMagenta(int x, int y)
    {
        IntPtr screen = GetDC(IntPtr.Zero);
        uint colour = GetPixel(screen, x, y);
        ReleaseDC(IntPtr.Zero, screen);

        uint red = colour & 0xFF, green = (colour >> 8) & 0xFF, blue = (colour >> 16) & 0xFF;
        return red > 200 && green < 60 && blue > 200;
    }

    [DllImport("user32")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32")] static extern uint GetPixel(IntPtr dc, int x, int y);
}
