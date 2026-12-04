using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;
using Graylight.Desktop.Loading;

namespace Graylight.Desktop.Rendering;

sealed class ImageRenderer(GraphicsDevice graphics) : IDisposable
{
    readonly ImageLoader _loader = new(graphics);
    readonly ZoomPan _view = new();

    GpuImage? _current;
    AnimationPlayer? _player;
    bool _currentIsAnimation; // Even if its playback stopped on a frame that did not decode.
    LoadedImage? _arriving; // Picked up by PollDecodedImage, shown by the next FlushPendingUpload.

    int _imageWidth, _imageHeight; // The arriving image's as soon as known, as shown: swapped for a picture on its side.
    int _quarterTurns; // Display only: the file is not touched, and the next picture starts upright.
    float _left, _top, _drawWidth, _drawHeight;

    public bool HasImage => _imageWidth > 0;
    public string? LoadingPath { get; private set; } // Null once its load has finished, with an image or without.
    public string? FailedPath { get; private set; } // The latest load could not decode it; null once one delivers an image.
    public bool IsOneToOne => _view.IsOneToOne;
    public bool IsViewSettled => _view.IsSettled;

    public bool IsBusy => _loader.IsBusy || _arriving is not null;

    public void LoadImageAsync(string path)
    {
        LoadingPath = path;
        _loader.Load(path);
    }

    // Nothing on screen and nothing on its way there: for a window whose last picture is gone.
    public void Clear()
    {
        _loader.Forget();
        RetireCurrent(arrivingPath: null);
        LoadingPath = FailedPath = null;
    }

    // The picture on screen is not decoded again: it goes into the cache as it leaves.
    public void Prefetch(string path)
    {
        if (!string.Equals(_current?.Path, path, StringComparison.OrdinalIgnoreCase)) _loader.Prefetch(path);
    }

    // From here on the image's size is known, so the caller can fit the view; a file that did not decode is
    // named by FailedPath. The picture changes in the next FlushPendingUpload.
    public bool PollDecodedImage()
    {
        if (_loader.Poll() is not { } latest) return false;

        _loader.Discard(_arriving);
        _arriving = latest;
        _imageWidth = latest.Width;
        _imageHeight = latest.Height;
        _quarterTurns = 0;
        LoadingPath = null;
        FailedPath = HasImage ? null : latest.Path;
        return true;
    }

    // Call between BeginFrame and the draws.
    public void FlushPendingUpload()
    {
        if (_arriving is { } arriving)
        {
            _arriving = null;
            RetireCurrent(arriving.Path);
            _currentIsAnimation = arriving.Animation is not null;

            if (arriving.Ready is { } ready)
            {
                _current = ready;
            }
            else if (arriving.Staging is { } staging)
            {
                int slot = graphics.Srv.Allocate();
                _current = new GpuImage(arriving.Path, staging.Upload(slot), slot, arriving.Width, arriving.Height);

                if (arriving.Animation is { } animation)
                    _player = new AnimationPlayer(graphics, animation, _current.Texture);
            }
        }

        _loader.UploadNextPrefetch();
    }

    // The image leaving the screen goes into the prefetch cache, so going back to it costs nothing. Not when the same
    // file is arriving again, and not an animation: its texture holds whichever frame playback had reached. Null when
    // nothing is arriving.
    void RetireCurrent(string? arrivingPath)
    {
        if (_current is not { } leaving) return;
        _current = null;

        StopAnimation();
        if (!_currentIsAnimation && !string.Equals(leaving.Path, arrivingPath, StringComparison.OrdinalIgnoreCase))
            _loader.Retire(leaving);
        else
            graphics.DeferRelease(leaving.Texture, leaving.SrvSlot);
    }

    public bool IsAnimationFrameDue(double nowSeconds) => _player?.IsFrameDue(nowSeconds) == true;

    // Call right after FlushPendingUpload, so the frame that is due is in the texture before it is drawn.
    public void TickAnimation(double nowSeconds)
    {
        if (_player?.Tick(nowSeconds) == false) StopAnimation();
    }

    void StopAnimation()
    {
        _player?.Stop();
        _player = null;
    }

    // Advances the zoom and pan animation and lays the image out. At rest it snaps to whole pixels, since an odd size
    // difference would centre it on half a pixel and blur every texel at 1:1; while moving it stays subpixel-smooth.
    public void Update(float dt, int viewWidth, int viewHeight)
    {
        if (!HasImage) return;

        _view.Update(dt);

        _drawWidth = _imageWidth * _view.Zoom;
        _drawHeight = _imageHeight * _view.Zoom;
        _left = (viewWidth - _drawWidth) * 0.5f + _view.PanX;
        _top = (viewHeight - _drawHeight) * 0.5f + _view.PanY;

        if (_view.IsSettled)
        {
            _left = MathF.Round(_left);
            _top = MathF.Round(_top);
        }
    }

    // The viewport is the caller's to set; one larger than the view shows the image beyond the view's edges.
    public void Render(int viewportWidth, int viewportHeight, float opacity = 1f)
    {
        if (_current is null) return;

        graphics.DrawQuad(_current.SrvSlot, ViewConstants
            .PixelRect(_left, _top, _drawWidth, _drawHeight, viewportWidth, viewportHeight, opacity)
            .TurnedRight(_quarterTurns));
    }

    public void ZoomAt(float wheelDelta, float mouseX, float mouseY, int viewWidth, int viewHeight)
        => _view.ZoomAt(wheelDelta, mouseX, mouseY, viewWidth, viewHeight);

    public void Pan(float dx, float dy) => _view.Pan(dx, dy);
    public void SetOneToOne() => _view.SetOneToOne();
    public void ZoomIn() => _view.ZoomIn();
    public void ZoomOut() => _view.ZoomOut();

    public void FitToWindow(int viewWidth, int viewHeight)
    {
        if (HasImage) _view.Fit(_imageWidth, _imageHeight, viewWidth, viewHeight);
    }

    public void FitOrOneToOne(int viewWidth, int viewHeight)
    {
        if (!HasImage) return;

        if (_imageWidth <= viewWidth && _imageHeight <= viewHeight) _view.SetOneToOne();
        else _view.Fit(_imageWidth, _imageHeight, viewWidth, viewHeight);
    }

    public void FitOrOneToOneInstant(int viewWidth, int viewHeight)
    {
        FitOrOneToOne(viewWidth, viewHeight);
        _view.SnapToTargets();
    }

    public void RotateRight(int viewWidth, int viewHeight)
    {
        _quarterTurns++;
        (_imageWidth, _imageHeight) = (_imageHeight, _imageWidth);
        FitOrOneToOneInstant(viewWidth, viewHeight);
    }

    public void Dispose()
    {
        StopAnimation();
        if (_current is { } current) graphics.DeferRelease(current.Texture, current.SrvSlot);
        _loader.Discard(_arriving);
        _loader.Dispose();
    }
}
