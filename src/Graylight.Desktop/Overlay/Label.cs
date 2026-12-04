using Graylight.Desktop.Graphics;
using Graylight.Desktop.Platform;

namespace Graylight.Desktop.Overlay;

sealed class Label : IDisposable
{
    readonly GraphicsDevice _graphics;
    readonly LazyTexture _texture;

    public int Width { get; }
    public int Height { get; }

    // A line wider than maxWidth ends in an ellipsis.
    public Label(GraphicsDevice graphics, TextBitmap.Line[] lines, int maxWidth = int.MaxValue, int spacing = 0)
    {
        _graphics = graphics;
        byte[] pixels = TextBitmap.Render(lines, maxWidth, spacing, out int width, out int height);
        _texture = new LazyTexture(graphics, pixels, width, height);
        Width = width;
        Height = height;
    }

    public void Draw(float left, float top, int viewWidth, int viewHeight, float opacity = 1f)
        => _graphics.DrawQuad(_texture.Slot(),
                              ViewConstants.PixelRect(left, top, Width, Height, viewWidth, viewHeight, opacity));

    public void Dispose() => _texture.Dispose();
}
