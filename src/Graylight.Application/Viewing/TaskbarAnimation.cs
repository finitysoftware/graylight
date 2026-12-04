namespace Graylight.Application.Viewing;

// The maximized window's way down to the taskbar and back: the content shrinks to a fifth at the middle of the bottom
// edge while fading out, or grows from there to the whole view while fading in.
public sealed class TaskbarAnimation
{
    const float SmallScale = 0.2f;

    readonly RectangleAnimation _move;
    readonly int _viewWidth, _smallWidth;

    public static TaskbarAnimation Down(int viewWidth, int viewHeight) => new(viewWidth, viewHeight, down: true);
    public static TaskbarAnimation Up(int viewWidth, int viewHeight) => new(viewWidth, viewHeight, down: false);

    TaskbarAnimation(int viewWidth, int viewHeight, bool down)
    {
        _viewWidth = viewWidth;
        _smallWidth = (int)(viewWidth * SmallScale);
        int smallHeight = (int)(viewHeight * SmallScale);
        int smallX = (viewWidth - _smallWidth) / 2, smallY = viewHeight - smallHeight;
        _move = down
            ? new RectangleAnimation(0, 0, viewWidth, viewHeight, smallX, smallY, _smallWidth, smallHeight)
            : new RectangleAnimation(smallX, smallY, _smallWidth, smallHeight, 0, 0, viewWidth, viewHeight);
    }

    public bool IsRunning => _move.IsRunning;

    // Opacity runs from solid at full size to gone at the small one. The clock starts with the first call.
    public (int X, int Y, int Width, int Height, float Opacity) Advance(double nowSeconds)
    {
        var (x, y, width, height) = _move.Advance(nowSeconds);
        return (x, y, width, height, (float)(width - _smallWidth) / (_viewWidth - _smallWidth));
    }
}
