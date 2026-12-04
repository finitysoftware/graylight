using Graylight.Desktop.Platform;
using Graylight.Desktop.Windowing;
using Xunit;

namespace Graylight.Desktop.UnitTests.Windowing;

public sealed class ResizeGestureTests
{
    const int MinWidth = 640;
    const int MinHeight = 400;

    static readonly NativeMethods.RECT Window = Rect(500, 300, 1500, 900); // A 1000×600 window at (500, 300).
    static readonly NativeMethods.RECT VirtualScreen = Rect(-1920, 0, 1920, 1080);

    static NativeMethods.RECT Rect(int left, int top, int right, int bottom)
        => new() { Left = left, Top = top, Right = right, Bottom = bottom };

    static void AssertRect(NativeMethods.RECT expected, NativeMethods.RECT actual)
        => Assert.Equal((expected.Left, expected.Top, expected.Right, expected.Bottom),
                        (actual.Left, actual.Top, actual.Right, actual.Bottom));

    static ResizeGesture Grab(int edge) => new(edge, Window, VirtualScreen);

    [Fact]
    public void Bounds_GrabbedEdgeReachesTheVirtualScreen_TheOthersStay()
    {
        AssertRect(Rect(500, 300, 1920, 900), Grab(NativeMethods.HTRight).Bounds);
        AssertRect(Rect(-1920, 300, 1500, 900), Grab(NativeMethods.HTLeft).Bounds);
        AssertRect(Rect(500, 0, 1500, 900), Grab(NativeMethods.HTTop).Bounds);
        AssertRect(Rect(500, 300, 1500, 1080), Grab(NativeMethods.HTBottom).Bounds);
    }

    [Fact]
    public void Bounds_GrabbedCorner_ExtendsBothOfItsEdges()
        => AssertRect(Rect(-1920, 0, 1500, 900), Grab(NativeMethods.HTTopLeft).Bounds);

    [Fact]
    public void Apparent_BeforeTheMouseMoves_IsTheWindowAsItWas()
        => AssertRect(Window, Grab(NativeMethods.HTBottomRight).Apparent(0, 0, MinWidth, MinHeight));

    [Fact]
    public void Apparent_DraggingAnEdge_MovesOnlyThatEdge()
    {
        AssertRect(Rect(500, 300, 1600, 900), Grab(NativeMethods.HTRight).Apparent(100, 50, MinWidth, MinHeight));
        AssertRect(Rect(450, 300, 1500, 900), Grab(NativeMethods.HTLeft).Apparent(-50, 50, MinWidth, MinHeight));
        AssertRect(Rect(500, 250, 1500, 900), Grab(NativeMethods.HTTop).Apparent(100, -50, MinWidth, MinHeight));
        AssertRect(Rect(500, 300, 1500, 950), Grab(NativeMethods.HTBottom).Apparent(100, 50, MinWidth, MinHeight));
    }

    [Fact]
    public void Apparent_DraggingACorner_MovesBothOfItsEdges()
        => AssertRect(Rect(500, 300, 1600, 950),
                      Grab(NativeMethods.HTBottomRight).Apparent(100, 50, MinWidth, MinHeight));

    [Fact]
    public void Apparent_ShrinkingPastTheMinimumSize_StopsAtIt()
    {
        AssertRect(Rect(500, 300, 500 + MinWidth, 900),
                   Grab(NativeMethods.HTRight).Apparent(-5000, 0, MinWidth, MinHeight));
        AssertRect(Rect(1500 - MinWidth, 300, 1500, 900),
                   Grab(NativeMethods.HTLeft).Apparent(5000, 0, MinWidth, MinHeight));
        AssertRect(Rect(500, 900 - MinHeight, 1500, 900),
                   Grab(NativeMethods.HTTop).Apparent(0, 5000, MinWidth, MinHeight));
        AssertRect(Rect(500, 300, 1500, 300 + MinHeight),
                   Grab(NativeMethods.HTBottom).Apparent(0, -5000, MinWidth, MinHeight));
    }

    [Fact]
    public void Apparent_DraggingPastTheVirtualScreen_StopsAtItsEdge()
    {
        AssertRect(Rect(500, 300, 1920, 900), Grab(NativeMethods.HTRight).Apparent(5000, 0, MinWidth, MinHeight));
        AssertRect(Rect(-1920, 300, 1500, 900), Grab(NativeMethods.HTLeft).Apparent(-5000, 0, MinWidth, MinHeight));
    }

    [Theory]
    [InlineData(3, 3, NativeMethods.HTTopLeft)]
    [InlineData(997, 3, NativeMethods.HTTopRight)]
    [InlineData(3, 597, NativeMethods.HTBottomLeft)]
    [InlineData(997, 597, NativeMethods.HTBottomRight)]
    [InlineData(3, 300, NativeMethods.HTLeft)]
    [InlineData(997, 300, NativeMethods.HTRight)]
    [InlineData(500, 3, NativeMethods.HTTop)]
    [InlineData(500, 597, NativeMethods.HTBottom)]
    [InlineData(500, 300, 0)]
    [InlineData(8, 8, 0)] // just outside the 8 px band
    public void EdgeAt_NamesTheEdgeOrCornerWithinTheBand(int x, int y, int expected)
        => Assert.Equal(expected, ResizeGesture.EdgeAt(x, y, clientWidth: 1000, clientHeight: 600, bandX: 8, bandY: 8));
}
