using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Graylight.Application.Navigation;
using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;
using Graylight.Desktop.Overlay;
using Graylight.Desktop.Thumbnails;

namespace Graylight.Desktop.Rendering;

// Drawn into one rectangle of the buffer: normally the whole window, but while the window is drawn growing or
// shrinking, and during the frozen resize, only where it appears to be; the frame is then cleared to transparent
// and the backdrop drawn under the scene.
sealed class Scene : IDisposable
{
    readonly GraphicsDevice _graphics;
    readonly ImageNavigator _nav;
    readonly FailureNotice _notice;
    bool _firstLoadFinished;

    InterfaceScale _scale;
    ThumbnailCache _thumbnails;
    LoadingPlaceholder _loading;

    public ImageRenderer Image { get; }
    public ThumbnailStrip Strip { get; private set; }
    public TopBar TopBar { get; private set; }
    public Menu Menu { get; private set; }
    public CopyNotice CopyNotice { get; private set; }
    public InfoPanel Info { get; private set; }
    public OpenPrompt Prompt { get; private set; }

    public int OffsetX { get; private set; } // In buffer pixels.
    public int OffsetY { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    public Scene(GraphicsDevice graphics, ImageNavigator nav, int width, int height, InterfaceScale scale)
    {
        _graphics = graphics;
        _nav = nav;
        _notice = new FailureNotice(graphics);
        Image = new ImageRenderer(graphics);
        Width = width;
        Height = height;
        MakeOverlays(scale);
    }

    [MemberNotNull(nameof(_thumbnails), nameof(_loading), nameof(Strip), nameof(TopBar), nameof(Menu),
                   nameof(CopyNotice), nameof(Info), nameof(Prompt))]
    void MakeOverlays(InterfaceScale scale)
    {
        _scale = scale;
        _thumbnails = new ThumbnailCache(_graphics, scale);
        _loading = new LoadingPlaceholder(_graphics, _thumbnails);
        Strip = new ThumbnailStrip(_graphics, _thumbnails, scale);
        TopBar = new TopBar(_graphics, scale);
        Menu = new Menu(_graphics, scale, TopBar.BarHeight);
        CopyNotice = new CopyNotice(_graphics, scale);
        Info = new InfoPanel(_graphics, scale, TopBar.BarHeight);
        Prompt = new OpenPrompt(_graphics, scale);
    }

    // Windows changes the scale when the window moves to a monitor set differently.
    public void SetScale(InterfaceScale scale)
    {
        if (scale == _scale) return;

        DisposeOverlays();
        MakeOverlays(scale);
        Strip.SnapToIndex(_nav.CurrentIndex, Width);
    }

    void DisposeOverlays()
    {
        _thumbnails.Dispose();
        _loading.Dispose();
        Strip.Dispose();
        TopBar.Dispose();
        Menu.Dispose();
        CopyNotice.Dispose();
        Info.Dispose();
        Prompt.Dispose();
    }

    // The zoom is an absolute pixel scale, so the image is refitted whenever the view changes size, without animation
    // so that it lands together with the window.
    public void SetView(int offsetX, int offsetY, int width, int height)
    {
        bool sizeChanged = width != Width || height != Height;
        OffsetX = offsetX;
        OffsetY = offsetY;
        Width = width;
        Height = height;
        if (sizeChanged) Image.FitOrOneToOneInstant(width, height);
    }

    // An animation counts only when its next frame is due: between frames the loop idles rather than present identical
    // pixels at the refresh rate.
    public bool NeedsFrame(double nowSeconds)
        => !Image.IsViewSettled
        || Image.IsAnimationFrameDue(nowSeconds)
        || !Strip.IsSettled
        || Strip.WantsFrames
        || TopBar.WantsFrames
        || Menu.WantsFrames
        || CopyNotice.WantsFrames
        || Info.WantsFrames
        || Image.IsBusy
        || _loading.WantsFrames
        || _thumbnails.IsBusy;

    // Brings the strip up as well, so browsing shows where in the folder the image is. With no image left the scene is
    // empty, as it starts without a file.
    public void ShowCurrentImage()
    {
        if (!_nav.HasFiles)
        {
            Image.Clear();
            return;
        }

        Strip.Show();
        Image.LoadImageAsync(_nav.CurrentFile);
        PrefetchNeighbours();
    }

    public void PrefetchNeighbours()
    {
        int current = _nav.CurrentIndex;
        if (current + 1 < _nav.Count) Image.Prefetch(_nav.Files[current + 1]);
        if (current - 1 >= 0) Image.Prefetch(_nav.Files[current - 1]);
    }

    // Only the first image appears without animation.
    public bool PollImage()
    {
        if (!Image.PollDecodedImage()) return false;

        if (_firstLoadFinished) Image.FitOrOneToOne(Width, Height);
        else Image.FitOrOneToOneInstant(Width, Height);
        _firstLoadFinished = true;
        return true;
    }

    // The cursor is in pixels of the view, and unavailable while it is outside the window or panning the image.
    public void Update(float dt, int cursorX, int cursorY, bool cursorAvailable)
    {
        Image.Update(dt, Width, Height);
        _loading.Update(dt, Image.LoadingPath);
        Strip.Update(dt, Width, Height, cursorY, ReachesTheStrip(cursorX, cursorY, cursorAvailable), _nav);
        TopBar.MenuOpen = Menu.IsOpen;
        TopBar.Update(dt, Width, cursorX, cursorY, cursorAvailable);
        Menu.Update(dt, cursorX, cursorY, cursorAvailable);
        CopyNotice.Update(dt);
        Info.Update(dt, cursorX, cursorY, cursorAvailable, Width, Height, Strip.FadedHeight);
        Prompt.Update(cursorX, cursorY, cursorAvailable, Width, Height);
    }

    // The info card's foot reaches into the band that brings the strip up; rising there, the strip would lift the foot
    // and the link under the cursor with it.
    bool ReachesTheStrip(int cursorX, int cursorY, bool cursorAvailable)
        => cursorAvailable && Info.HitTest(cursorX, cursorY) == InfoPanel.Hit.None;

    // True when a fade has to start.
    public bool PollOverlays(float dt, int cursorX, int cursorY, bool cursorAvailable)
        => Strip.Poll(dt, cursorY, ReachesTheStrip(cursorX, cursorY, cursorAvailable), Height)
         | TopBar.Poll(dt, cursorY, cursorAvailable)
         | CopyNotice.Poll(dt);

    // Uploads run on the same queue ahead of the draws, so no GPU wait is needed; the animation ticks after the
    // arriving image is applied, against its own texture.
    public void Draw(double nowSeconds, bool inSizeMove)
    {
        Image.FlushPendingUpload();
        Image.TickAnimation(nowSeconds);
        _thumbnails.ProcessUploads();

        float imageOpacity = 1f - _loading.Opacity;
        if (inSizeMove) DrawBeyondTheWindow(imageOpacity);
        if (_graphics.ClearTransparent) DrawBackdrop();

        _graphics.SetViewportAndScissor(OffsetX, OffsetY, Width, Height);
        Image.Render(Width, Height, imageOpacity);
        _loading.Render(Width, Height, nowSeconds);
        if (Image.FailedPath is { } failed) _notice.Render(failed, Width, Height);
        if (!_nav.HasFiles) Prompt.Render(Width, Height);
        Strip.Render(Width, Height, _nav);
        CopyNotice.Render(Width, Height, Strip.FadedHeight);
        Info.Render(Width, Height);
        TopBar.Render(Width, Height);
        Menu.Render(Width, Height);
    }

    // In the system's size loop the new window geometry can be composed one pass ahead of its frame, so the buffer's
    // bands outside the window show what a larger window would: the cleared backdrop and the image at the same pixel
    // positions. The viewport spans the whole buffer so positions match; the scissor limits each draw to one band.
    void DrawBeyondTheWindow(float imageOpacity)
    {
        if (_graphics.BufferWidth <= Width && _graphics.BufferHeight <= Height) return;

        _graphics.SetViewportAndScissor(0, 0, _graphics.BufferWidth, _graphics.BufferHeight);
        if (_graphics.BufferWidth > Width)
        {
            _graphics.SetScissor(Width, 0, _graphics.BufferWidth - Width, _graphics.BufferHeight);
            Image.Render(_graphics.BufferWidth, _graphics.BufferHeight, imageOpacity);
        }
        if (_graphics.BufferHeight > Height)
        {
            _graphics.SetScissor(0, Height, Width, _graphics.BufferHeight - Height);
            Image.Render(_graphics.BufferWidth, _graphics.BufferHeight, imageOpacity);
        }
    }

    // The frame was cleared to transparent; the backdrop goes back under the view only.
    void DrawBackdrop()
    {
        _graphics.SetViewportAndScissor(0, 0, _graphics.BufferWidth, _graphics.BufferHeight);

        _graphics.DrawSolid(
            ViewConstants.PixelRect(OffsetX, OffsetY, Width, Height, _graphics.BufferWidth, _graphics.BufferHeight),
            new Vector4(0f, 0f, 0f, GraphicsDevice.BackdropAlpha));
    }

    public void Dispose()
    {
        DisposeOverlays();
        _notice.Dispose();
        Image.Dispose();
    }
}
