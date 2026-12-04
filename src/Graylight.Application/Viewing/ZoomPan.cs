namespace Graylight.Application.Viewing;

// The zoom and pan of the image, eased toward their targets a little every frame. Zoom is a pixel scale: at 1, one
// image pixel covers exactly one viewport pixel. Pan is in viewport pixels, measured from the viewport's center.
public sealed class ZoomPan
{
    const float ZoomStep = 1.12f;
    const float MinZoom = 0.005f;
    const float MaxZoom = 500f;
    const float LerpSpeed = 18f;
    const float OneToOneTolerance = 0.05f;

    float _zoom = 1f;
    float _targetZoom = 1f;
    float _panX, _panY;
    float _targetPanX, _targetPanY;

    public float Zoom => _zoom; // The values drawn this frame; the targets are where they are heading.
    public float PanX => _panX;
    public float PanY => _panY;

    public bool IsOneToOne => MathF.Abs(_targetZoom - 1f) < OneToOneTolerance;

    public bool IsSettled => _zoom == _targetZoom && _panX == _targetPanX && _panY == _targetPanY;

    // An exponential approach never arrives, so once the rest is too small to see the values land on their targets,
    // which makes IsSettled true and lets redrawing stop.
    public void Update(float dt)
    {
        float t = 1f - MathF.Exp(-LerpSpeed * dt);
        _zoom = Lerp(_zoom, _targetZoom, t);
        _panX = Lerp(_panX, _targetPanX, t);
        _panY = Lerp(_panY, _targetPanY, t);

        if (MathF.Abs(_zoom - _targetZoom) < MathF.Max(_targetZoom, 0.01f) * 0.0005f)
            _zoom = _targetZoom;
        if (MathF.Abs(_panX - _targetPanX) < 0.05f) _panX = _targetPanX;
        if (MathF.Abs(_panY - _targetPanY) < 0.05f) _panY = _targetPanY;
    }

    // Zooms one step around the image point under the cursor, which stays put when
    // pan' = m - (m - pan) * (zoom' / zoom).
    public void ZoomAt(float wheelDelta, float mouseX, float mouseY,
                       float viewWidth, float viewHeight)
    {
        float oldZoom = _targetZoom;
        _targetZoom = Clamped(_targetZoom * (wheelDelta > 0 ? ZoomStep : 1f / ZoomStep));

        float mx = mouseX - viewWidth * 0.5f;
        float my = mouseY - viewHeight * 0.5f;

        float ratio = 1f - _targetZoom / oldZoom;
        _targetPanX += (mx - _targetPanX) * ratio;
        _targetPanY += (my - _targetPanY) * ratio;
    }

    public void ZoomIn()
        => _targetZoom = Clamped(_targetZoom * ZoomStep);

    public void ZoomOut()
        => _targetZoom = Clamped(_targetZoom / ZoomStep);

    // Moves the drawn position along with the target, so that a drag follows the mouse without easing.
    public void Pan(float dx, float dy)
    {
        _targetPanX += dx;
        _targetPanY += dy;
        _panX += dx;
        _panY += dy;
    }

    public void Fit(int imageWidth, int imageHeight, float viewWidth, float viewHeight)
    {
        float scale = Math.Min(viewWidth / imageWidth, viewHeight / imageHeight);
        _targetZoom = Clamped(scale);
        _targetPanX = 0f;
        _targetPanY = 0f;
    }

    public void SetOneToOne()
    {
        _targetZoom = 1f;
        _targetPanX = 0f;
        _targetPanY = 0f;
    }

    public void SnapToTargets()
    {
        _zoom = _targetZoom;
        _panX = _targetPanX;
        _panY = _targetPanY;
    }

    static float Clamped(float zoom) => Math.Clamp(zoom, MinZoom, MaxZoom);

    static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
