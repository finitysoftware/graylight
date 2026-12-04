using System.Numerics;
using Graylight.Desktop.Graphics;
using Graylight.Desktop.Thumbnails;
using Graylight.Domain.Pixels;

namespace Graylight.Desktop.Overlay;

sealed class LoadingPlaceholder(GraphicsDevice graphics, ThumbnailCache thumbnails) : IDisposable
{
    const float ShownAfterSeconds = 0.2f; // Quick decodes finish within 180 ms, slow ones start at about 400 ms.
    const float BlurSigma = 3.5f; // In thumbnail pixels; leaves only the picture's colours and masses.
    const float Shade = 0.3f; // Over the thumbnail, so the white ring shows on a bright picture as well.

    readonly OverlayFade _fade = new();
    readonly Spinner _spinner = new(graphics);
    float _waited;
    string? _path; // Last seen loading; its thumbnail is still drawn while the placeholder fades out.

    LazyTexture? _blurred;
    string? _blurredPath;

    public float Opacity => _fade.Opacity;

    public bool WantsFrames => _waited > 0f || _fade.IsFading; // While a load runs, to appear and turn the ring, and fading.

    // The wait runs as long as any file is loading: moving on before the first has arrived does not restart it, so
    // holding a key over slow files still brings the placeholder up.
    public void Update(float dt, string? loadingPath)
    {
        _waited = loadingPath is null ? 0f : _waited + dt;
        _path = loadingPath ?? _path;
        _fade.Update(dt, _waited >= ShownAfterSeconds);
    }

    public void Render(int viewWidth, int viewHeight, double nowSeconds)
    {
        if (_fade.Opacity <= 0f) return;

        if (thumbnails.Get(_path!) is { } thumbnail)
        {
            if (_blurredPath != _path) Blur(thumbnail);

            float side = Math.Max(viewWidth, viewHeight);
            graphics.DrawQuad(_blurred!.Slot(), ViewConstants.PixelRect(
                (viewWidth - side) * 0.5f, (viewHeight - side) * 0.5f, side, side, viewWidth, viewHeight, _fade.Opacity));
            graphics.DrawSolid(
                ViewConstants.PixelRect(0, 0, viewWidth, viewHeight, viewWidth, viewHeight, _fade.Opacity),
                new Vector4(0f, 0f, 0f, Shade));
        }

        _spinner.Render(viewWidth * 0.5f, viewHeight * 0.5f, viewWidth, viewHeight, nowSeconds, _fade.Opacity);
    }

    void Blur(CachedThumbnail thumbnail)
    {
        int size = thumbnails.ThumbnailSize;
        _blurred?.Dispose();
        _blurred = new LazyTexture(graphics, BgraBlur.Gaussian(thumbnail.Pixels, size, size, BlurSigma), size, size);
        _blurredPath = _path;
    }

    public void Dispose()
    {
        _blurred?.Dispose();
        _spinner.Dispose();
    }
}
