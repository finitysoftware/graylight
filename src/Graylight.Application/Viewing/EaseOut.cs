namespace Graylight.Application.Viewing;

// The clock of a short animation that is fast at first and eases out (cubic): how far along it is, from 0 to 1.
public sealed class EaseOut(double seconds)
{
    double? _start;

    public bool IsRunning { get; private set; } = true;

    public void Stop() => IsRunning = false;

    // The clock starts with the first call; reaching 1 ends it.
    public float Advance(double nowSeconds)
    {
        _start ??= nowSeconds;
        float progress = (float)((nowSeconds - _start.Value) / seconds);
        if (progress >= 1f)
        {
            IsRunning = false;
            return 1f;
        }

        return 1f - MathF.Pow(1f - progress, 3f);
    }
}
