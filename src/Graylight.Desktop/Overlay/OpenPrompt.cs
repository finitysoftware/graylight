using System.Drawing;
using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;

namespace Graylight.Desktop.Overlay;

// What a window without a picture shows: "Click here to open image…" in its middle, a little lighter under the
// cursor. A press on it opens the file dialog.
sealed class OpenPrompt(GraphicsDevice graphics, InterfaceScale scale) : IDisposable
{
    const float RestingOpacity = 0.7f, HoveredOpacity = 0.92f;

    readonly Label _words = new(graphics, [new("Click here to open image…", "Segoe UI Semilight", scale.Pixels(18), 255)]);

    Rectangle _area; // As the last frame laid it out, on whole pixels so the glyphs stay sharp.
    bool _hovered;

    public bool HitTest(int x, int y) => _area.Contains(x, y);

    public void Update(int cursorX, int cursorY, bool cursorAvailable, int windowWidth, int windowHeight)
    {
        _area = new Rectangle((windowWidth - _words.Width) / 2, (windowHeight - _words.Height) / 2,
                              _words.Width, _words.Height);
        _hovered = cursorAvailable && HitTest(cursorX, cursorY);
    }

    public void Render(int windowWidth, int windowHeight)
        => _words.Draw(_area.X, _area.Y, windowWidth, windowHeight, _hovered ? HoveredOpacity : RestingOpacity);

    public void Dispose() => _words.Dispose();
}
