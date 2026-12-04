using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Windowing;

// The geometry of resizing by an edge or corner: the real window is parked at the largest rectangle the gesture could
// reach, and only its apparent rectangle follows the mouse.
readonly struct ResizeGesture(int edge, RECT start, RECT virtualScreen)
{
    public int Edge { get; } = edge; // The hit-test code of the edge or corner that was grabbed.

    public RECT Start { get; } = start;

    public RECT Bounds { get; } = new() // Every grabbed edge pushed out to the virtual screen, the others where they were.
    {
        Left = MovesLeft(edge) ? virtualScreen.Left : start.Left,
        Top = MovesTop(edge) ? virtualScreen.Top : start.Top,
        Right = MovesRight(edge) ? virtualScreen.Right : start.Right,
        Bottom = MovesBottom(edge) ? virtualScreen.Bottom : start.Bottom,
    };

    // In screen coordinates, no smaller than the minimum size and no further out than the parked bounds.
    public RECT Apparent(int dx, int dy, int minWidth, int minHeight)
    {
        RECT rect = Start;
        if (MovesLeft(Edge)) rect.Left = Math.Clamp(rect.Left + dx, Bounds.Left, rect.Right - minWidth);
        if (MovesRight(Edge)) rect.Right = Math.Clamp(rect.Right + dx, rect.Left + minWidth, Bounds.Right);
        if (MovesTop(Edge)) rect.Top = Math.Clamp(rect.Top + dy, Bounds.Top, rect.Bottom - minHeight);
        if (MovesBottom(Edge)) rect.Bottom = Math.Clamp(rect.Bottom + dy, rect.Top + minHeight, Bounds.Bottom);
        return rect;
    }

    // The hit-test code of the edge or corner band a client point is in; 0 inside.
    public static int EdgeAt(int x, int y, int clientWidth, int clientHeight, int bandX, int bandY)
    {
        bool left = x < bandX;
        bool right = x >= clientWidth - bandX;
        bool top = y < bandY;
        bool bottom = y >= clientHeight - bandY;

        if (top && left) return HTTopLeft;
        if (top && right) return HTTopRight;
        if (bottom && left) return HTBottomLeft;
        if (bottom && right) return HTBottomRight;
        if (left) return HTLeft;
        if (right) return HTRight;
        if (top) return HTTop;
        if (bottom) return HTBottom;
        return 0;
    }

    static bool MovesLeft(int edge) => edge is HTLeft or HTTopLeft or HTBottomLeft;
    static bool MovesRight(int edge) => edge is HTRight or HTTopRight or HTBottomRight;
    static bool MovesTop(int edge) => edge is HTTop or HTTopLeft or HTTopRight;
    static bool MovesBottom(int edge) => edge is HTBottom or HTBottomLeft or HTBottomRight;
}
