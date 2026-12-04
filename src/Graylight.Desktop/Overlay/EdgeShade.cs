using Graylight.Desktop.Graphics;

namespace Graylight.Desktop.Overlay;

// Darkest along the window edge and easing out to nothing, so an overlay's controls keep their contrast on any
// picture and no line marks where the overlay stops.
sealed class EdgeShade(GraphicsDevice graphics) : IDisposable
{
    const byte Value = 13; // The grey both overlays share: 13 is 0.05.
    const float Darkest = 0.85f; // Its opacity at the window's edge.
    const int Steps = 128;

    readonly LazyTexture _ramp = new(graphics, Ramp(), 1, Steps);

    // The texture is dark at its foot, so a negative height turns the quad over for the top edge. Dithering keeps
    // the shade's few dark steps from showing as lines, most of all over the backdrop.
    public void Render(float top, float height, bool darkestAtBottom, int viewWidth, int viewHeight, float opacity)
    {
        ViewConstants constants = darkestAtBottom
            ? ViewConstants.PixelRect(0, top, viewWidth, height, viewWidth, viewHeight, opacity)
            : ViewConstants.PixelRect(0, top + height, viewWidth, -height, viewWidth, viewHeight, opacity);
        constants.Dither = 1f;
        graphics.DrawQuad(_ramp.Slot(), constants);
    }

    // A smoothstep, level at both ends, so the shade starts too gently for its beginning to be seen.
    static byte[] Ramp()
    {
        byte[] pixels = new byte[Steps * 4];
        for (int i = 0; i < Steps; i++)
        {
            float t = (i + 0.5f) / Steps;
            pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = Value;
            pixels[i * 4 + 3] = (byte)MathF.Round(255f * Darkest * t * t * (3f - 2f * t));
        }
        return pixels;
    }

    public void Dispose() => _ramp.Dispose();
}
