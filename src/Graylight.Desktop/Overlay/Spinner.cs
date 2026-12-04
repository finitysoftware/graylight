using System.Numerics;
using Graylight.Desktop.Graphics;

namespace Graylight.Desktop.Overlay;

sealed class Spinner(GraphicsDevice graphics) : IDisposable
{
    const int Size = 40;
    const float Radius = 15f;
    const float Thickness = 2.5f;
    const double TurnsPerSecond = 1.0;

    readonly LazyTexture _ring = new(graphics, Ring(), Size, Size);

    // Pixel space has y pointing down, so a positive angle turns the ring clockwise.
    public void Render(float centerX, float centerY, int viewWidth, int viewHeight, double nowSeconds, float opacity)
    {
        float angle = (float)(nowSeconds * TurnsPerSecond % 1.0 * Math.Tau);
        var transform = Matrix4x4.CreateScale(Size * 0.5f, -Size * 0.5f, 1f)
                      * Matrix4x4.CreateRotationZ(angle)
                      * Matrix4x4.CreateTranslation(centerX, centerY, 0f)
                      * Matrix4x4.CreateScale(2f / viewWidth, -2f / viewHeight, 1f)
                      * Matrix4x4.CreateTranslation(-1f, 1f, 0f);

        graphics.DrawQuad(_ring.Slot(),
                          new ViewConstants { Transform = Matrix4x4.Transpose(transform), Opacity = opacity });
    }

    // White pixels whose alpha draws the ring, with one pixel of soft edge on either side of the stroke. The head
    // points right; going anticlockwise from there, the ring fades evenly until it runs out just below the head.
    static byte[] Ring()
    {
        byte[] pixels = new byte[Size * Size * 4];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float dx = x + 0.5f - Size * 0.5f, dy = y + 0.5f - Size * 0.5f;
                float coverage = Math.Clamp(Thickness * 0.5f + 0.5f - MathF.Abs(MathF.Sqrt(dx * dx + dy * dy) - Radius), 0f, 1f);
                float turn = MathF.Atan2(-dy, dx) / MathF.Tau;
                if (turn < 0f) turn += 1f;

                int i = (y * Size + x) * 4;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = 255;
                pixels[i + 3] = (byte)(255f * coverage * (1f - turn));
            }
        }
        return pixels;
    }

    public void Dispose() => _ring.Dispose();
}
