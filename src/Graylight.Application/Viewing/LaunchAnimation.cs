namespace Graylight.Application.Viewing;

// The launch entrance: the content grows around the center from 90 % to full size, easing out.
public sealed class LaunchAnimation
{
    const float StartScale = 0.90f;

    readonly EaseOut _ease = new(seconds: 0.22);

    public bool IsRunning => _ease.IsRunning;

    public void Stop() => _ease.Stop();

    // The clock starts with the first call; reaching full size ends the animation.
    public (int X, int Y, int Width, int Height) Advance(double nowSeconds, int clientWidth, int clientHeight)
    {
        float scale = StartScale + (1f - StartScale) * _ease.Advance(nowSeconds);
        int width = Math.Max(1, (int)(clientWidth * scale));
        int height = Math.Max(1, (int)(clientHeight * scale));
        return ((clientWidth - width) / 2, (clientHeight - height) / 2, width, height);
    }
}
