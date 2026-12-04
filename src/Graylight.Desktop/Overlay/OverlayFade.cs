namespace Graylight.Desktop.Overlay;

// Rests exactly at shown or hidden, so a settled overlay asks for no more frames. A hold keeps it up whatever
// it is told; one held from the start is up when the window appears.
sealed class OverlayFade(float heldSeconds = 0f)
{
    const float Speed = 12f;
    const float InteractiveFrom = 0.5f;

    float _target;
    float _heldSecondsLeft = heldSeconds;

    public float Opacity { get; private set; }
    public bool IsVisible => Opacity > InteractiveFrom; // Opaque enough to be clicked.
    public bool IsFading => Opacity != _target;

    public void Hold(float seconds) => _heldSecondsLeft = seconds;

    public void HideAtOnce() => Opacity = _target = 0f;

    // Lets the time pass and sets where the overlay is heading without moving it. True when that starts a fade.
    public bool Aim(float dt, bool shown)
    {
        if (_heldSecondsLeft > 0f) _heldSecondsLeft -= dt;
        _target = shown || _heldSecondsLeft > 0f ? 1f : 0f;
        return IsFading;
    }

    public void Update(float dt, bool shown)
    {
        Aim(dt, shown);
        Opacity += (_target - Opacity) * (1f - MathF.Exp(-Speed * dt));
        if (MathF.Abs(Opacity - _target) < 0.005f) Opacity = _target;
    }
}
