using System.Numerics;
using Graylight.Application.Navigation;
using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;
using Graylight.Desktop.Thumbnails;

namespace Graylight.Desktop.Overlay;

sealed class ThumbnailStrip(GraphicsDevice graphics, ThumbnailCache cache, InterfaceScale scale) : IDisposable
{
    const float ScrollSpeed = 14f;
    const float ShownAfterNavigationSeconds = 2f;
    const int DecodeAheadCells = 5;

    static readonly Vector4 SelectionColor = new(0.0f, 0.47f, 0.83f, 1.0f);

    int ThumbSize { get; } = cache.ThumbnailSize;

    int Padding { get; } = scale.Pixels(16);
    int BorderWidth { get; } = scale.Pixels(2);

    int Gap { get; } = scale.Pixels(5); // On either side of a thumbnail; whole, so thumbnails stand on whole pixels.
    int CellWidth => ThumbSize + Gap * 2;

    public int StripHeight => ThumbSize + Padding * 2; // The image lies under it; only clicks and the wheel treat it apart.

    int ShadeHeight => StripHeight * 2;

    readonly EdgeShade _shade = new(graphics);
    readonly OverlayFade _fade = new(ShownAfterNavigationSeconds);
    float _scroll;
    float _targetScroll;

    public bool IsSettled => _scroll == _targetScroll;
    public bool IsVisible => _fade.IsVisible;
    public bool WantsFrames => _fade.IsFading;
    public float FadedHeight => StripHeight * _fade.Opacity; // What stands above the strip rises and sinks with its fade.

    public void Show() => _fade.Hold(ShownAfterNavigationSeconds);

    // True when a fade has to start.
    public bool Poll(float dt, int cursorY, bool cursorAvailable, int windowHeight)
        => _fade.Aim(dt, IsOver(cursorY, cursorAvailable, windowHeight));

    public void Update(float dt, int windowWidth, int windowHeight, int cursorY, bool cursorAvailable, ImageNavigator nav)
    {
        if (!nav.HasFiles) return;

        _fade.Update(dt, IsOver(cursorY, cursorAvailable, windowHeight));

        _targetScroll = CenteredScroll(nav.CurrentIndex, windowWidth);
        _scroll += (_targetScroll - _scroll) * (1f - MathF.Exp(-ScrollSpeed * dt));
        if (MathF.Abs(_scroll - _targetScroll) < 0.4f) _scroll = _targetScroll;

        var (first, last) = VisibleCells(windowWidth, nav.Count, DecodeAheadCells);
        for (int i = first; i <= last; i++) cache.Request(nav.Files[i]);
    }

    bool IsOver(int cursorY, bool cursorAvailable, int windowHeight)
        => cursorAvailable && cursorY >= windowHeight - StripHeight && cursorY < windowHeight;

    // The viewport is the whole window. Thumbnails are decoded at exactly their drawn size and the scroll rests on a
    // whole pixel, so a settled thumbnail maps texel to pixel and stays sharp.
    public void Render(int windowWidth, int windowHeight, ImageNavigator nav)
    {
        if (!nav.HasFiles || _fade.Opacity <= 0f) return;

        float top = windowHeight - StripHeight;
        float thumbTop = top + Padding;

        _shade.Render(windowHeight - ShadeHeight, ShadeHeight, darkestAtBottom: true, windowWidth, windowHeight,
                      _fade.Opacity);

        var (first, last) = VisibleCells(windowWidth, nav.Count, 0);
        for (int i = first; i <= last; i++)
        {
            if (cache.Get(nav.Files[i]) is { } thumbnail)
            {
                graphics.DrawQuad(thumbnail.SrvSlot, ViewConstants.PixelRect(
                    ThumbLeft(i), thumbTop, ThumbSize, ThumbSize, windowWidth, windowHeight, _fade.Opacity));
            }
        }

        float left = ThumbLeft(nav.CurrentIndex) - BorderWidth;
        float frameTop = thumbTop - BorderWidth;
        float side = ThumbSize + BorderWidth * 2;
        FrameSide(left, frameTop, side, BorderWidth);
        FrameSide(left, frameTop + side - BorderWidth, side, BorderWidth);
        FrameSide(left, frameTop, BorderWidth, side);
        FrameSide(left + side - BorderWidth, frameTop, BorderWidth, side);

        void FrameSide(float x, float y, float width, float height)
            => graphics.DrawSolid(
                ViewConstants.PixelRect(x, y, width, height, windowWidth, windowHeight, _fade.Opacity), SelectionColor);
    }

    public void Dispose() => _shade.Dispose();

    public void SnapToIndex(int index, int windowWidth) => _scroll = _targetScroll = CenteredScroll(index, windowWidth);

    // During a frozen resize the view's origin jumps with every mouse move; shifting the scroll by the same amount
    // keeps the strip where it was on screen.
    public void CompensateViewShift(float dx) => _scroll -= dx;

    public int HitTest(float x, float y, int windowHeight, int fileCount)
    {
        if (!IsVisible || y < windowHeight - StripHeight || y >= windowHeight) return -1;

        int index = (int)MathF.Floor((x - _scroll) / CellWidth);
        return index >= 0 && index < fileCount ? index : -1;
    }

    // Rounded to a whole pixel, which every thumbnail's position then inherits.
    float CenteredScroll(int index, int windowWidth)
        => MathF.Round(windowWidth * 0.5f - index * CellWidth - CellWidth * 0.5f);

    float ThumbLeft(int index) => _scroll + index * CellWidth + Gap;

    (int First, int Last) VisibleCells(int windowWidth, int fileCount, int margin)
    {
        int first = (int)MathF.Floor(-_scroll / CellWidth) - margin;
        int last = (int)MathF.Floor((windowWidth - 1 - _scroll) / CellWidth) + margin;
        return (Math.Max(0, first), Math.Min(fileCount - 1, last));
    }
}
