using System.Numerics;
using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;

namespace Graylight.Desktop.Overlay;

// Everything between the buttons is reported to Windows as the caption, so dragging, snapping and the system
// menu work as on a real title bar.
sealed class TopBar(GraphicsDevice graphics, InterfaceScale scale) : IDisposable
{
    const float ShownAtLaunchSeconds = 1.6f;

    public int BarHeight { get; } = scale.Pixels(34);
    int ButtonWidth { get; } = scale.Pixels(46);

    int ShadeHeight => BarHeight * 2;

    static readonly Vector4 CloseHoverColor = new(0.91f, 0.07f, 0.14f, 1.0f);

    public enum Hit { None, Drag, Menu, RotateRight, Delete, Share, Minimize, Maximize, Close }

    static readonly Hit[] LeftButtons = [Hit.Menu, Hit.RotateRight, Hit.Delete, Hit.Share]; // Each inward from its own edge.
    static readonly Hit[] RightButtons = [Hit.Close, Hit.Maximize, Hit.Minimize];

    readonly Label[] _leftSymbols = // In button order.
        [Symbol(graphics, scale, "", 16), Symbol(graphics, scale, "", 16),
         Symbol(graphics, scale, "", 16), Symbol(graphics, scale, "", 16)];
    readonly Label[] _rightSymbols = // Windows' own caption glyphs, at 10 pixels at 100 %.
        [Symbol(graphics, scale, "", 10), Symbol(graphics, scale, "", 10), Symbol(graphics, scale, "", 10)];
    readonly Label _restore = Symbol(graphics, scale, "", 10);

    readonly EdgeShade _shade = new(graphics);
    readonly OverlayFade _fade = new(ShownAtLaunchSeconds);

    public Hit Hovered { get; private set; }

    public bool WindowMaximized { get; set; } // A maximized window's middle button offers to restore it.
    public bool MenuOpen { get; set; } // While open the bar stays up wherever the mouse is, and the menu button stays lit.

    public bool IsVisible => _fade.IsVisible;
    public bool WantsFrames => _fade.IsFading;

    static Label Symbol(GraphicsDevice graphics, InterfaceScale scale, string glyph, int size)
        => new(graphics, [new(glyph, OverlayFonts.Symbols, scale.Pixels(size), 255)]);

    // True when a fade has to start.
    public bool Poll(float dt, int cursorY, bool cursorAvailable) => _fade.Aim(dt, IsOver(cursorY, cursorAvailable));

    public void Update(float dt, int windowWidth, int cursorX, int cursorY, bool cursorAvailable)
    {
        _fade.Update(dt, IsOver(cursorY, cursorAvailable));
        Hovered = cursorAvailable ? HitTest(cursorX, cursorY, windowWidth) : Hit.None;
    }

    bool IsOver(int cursorY, bool cursorAvailable)
        => MenuOpen || (cursorAvailable && cursorY >= 0 && cursorY < BarHeight);

    // A hidden bar has no buttons and drags along its whole length.
    public Hit HitTest(int x, int y, int windowWidth)
    {
        if (y < 0 || y >= BarHeight || x < 0 || x >= windowWidth) return Hit.None;

        if (!IsVisible) return Hit.Drag;

        int fromLeft = x / ButtonWidth, fromRight = (windowWidth - 1 - x) / ButtonWidth;
        if (fromLeft < LeftButtons.Length) return LeftButtons[fromLeft];
        return fromRight < RightButtons.Length ? RightButtons[fromRight] : Hit.Drag;
    }

    public void Render(int windowWidth, int windowHeight)
    {
        if (_fade.Opacity <= 0f) return;

        _shade.Render(0, ShadeHeight, darkestAtBottom: false, windowWidth, windowHeight, _fade.Opacity);

        for (int i = 0; i < LeftButtons.Length; i++)
            RenderButton(LeftButtons[i], _leftSymbols[i], i * ButtonWidth, windowWidth, windowHeight);
        for (int i = 0; i < RightButtons.Length; i++)
        {
            Label symbol = RightButtons[i] == Hit.Maximize && WindowMaximized ? _restore : _rightSymbols[i];
            RenderButton(RightButtons[i], symbol, windowWidth - (i + 1) * ButtonWidth, windowWidth, windowHeight);
        }
    }

    void RenderButton(Hit button, Label symbol, int left, int windowWidth, int windowHeight)
    {
        if (button == Hovered || (button == Hit.Menu && MenuOpen))
        {
            graphics.DrawSolid(
                ViewConstants.PixelRect(left, 0, ButtonWidth, BarHeight, windowWidth, windowHeight, _fade.Opacity),
                button == Hit.Close ? CloseHoverColor : OverlayColors.Hover);
        }

        symbol.Draw(left + (ButtonWidth - symbol.Width) / 2, (BarHeight - symbol.Height) / 2,
                    windowWidth, windowHeight, _fade.Opacity);
    }

    public void Dispose()
    {
        _shade.Dispose();
        foreach (Label symbol in _leftSymbols) symbol.Dispose();
        foreach (Label symbol in _rightSymbols) symbol.Dispose();
        _restore.Dispose();
    }
}
