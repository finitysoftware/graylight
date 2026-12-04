namespace Graylight.Application.Viewing;

// Moves the window's content from one rectangle of the view to another, easing out: into the maximized view, or to
// where a restored window will be. The edges move, each rounded on its own, so the content's middle moves only as
// far as the edges take it; rounding the width apart from the edge would step it back and forth.
public sealed class RectangleAnimation(int fromX, int fromY, int fromWidth, int fromHeight,
                                       int toX, int toY, int toWidth, int toHeight)
{
    readonly EaseOut _ease = new(seconds: 0.2);

    public bool IsRunning => _ease.IsRunning;

    // The clock starts with the first call; reaching the final rectangle ends the animation.
    public (int X, int Y, int Width, int Height) Advance(double nowSeconds)
    {
        float eased = _ease.Advance(nowSeconds);
        int left = Between(fromX, toX), top = Between(fromY, toY);
        return (left, top, Between(fromX + fromWidth, toX + toWidth) - left,
                Between(fromY + fromHeight, toY + toHeight) - top);

        int Between(int from, int to) => (int)MathF.Round(from + (to - from) * eased);
    }
}
