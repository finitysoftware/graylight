using System.Numerics;
using System.Runtime.InteropServices;

namespace Graylight.Desktop.Graphics;

// The layout matches the ViewCB constant buffer in Shaders.
[StructLayout(LayoutKind.Sequential, Pack = 4)]
struct ViewConstants
{
    public Matrix4x4 Transform;
    public Vector4 TintColor; // An alpha above zero draws this solid colour instead of the texture.
    public float Opacity;
    public float Dither; // 1 adds half a step of noise for slow gradients; 0 leaves pixels exact, as a picture needs.
    public Vector2 Size; // In pixels; set by PixelRect, for the corners.
    public float CornerRadius; // In pixels; zero leaves the corners square.
    public float Rim; // In pixels; above zero, only a band this wide along a rounded quad's edge is drawn.

    public static ViewConstants PixelRect(float x, float y, float width, float height, float viewWidth, float viewHeight,
                                          float opacity = 1f)
    {
        var transform = Matrix4x4.CreateScale(width / viewWidth, height / viewHeight, 1f)
                      * Matrix4x4.CreateTranslation((x + width * 0.5f) / viewWidth * 2f - 1f,
                                                    1f - (y + height * 0.5f) / viewHeight * 2f, 0f);
        return new ViewConstants
        {
            Transform = Matrix4x4.Transpose(transform), Opacity = opacity, Size = new Vector2(width, height),
        };
    }

    // The same quad turned right by quarter turns before it is placed; a quarter turn maps the unit quad onto itself.
    // The turn is exact zeros and ones, not computed from an angle, so no rounding enters. Transform is stored
    // transposed for the shader, so the turn is too, and goes on the right to apply first.
    public ViewConstants TurnedRight(int quarterTurns)
    {
        (float cos, float sin) = (quarterTurns & 3) switch
        {
            0 => (1f, 0f),
            1 => (0f, -1f),
            2 => (-1f, 0f),
            _ => (0f, 1f),
        };
        var turn = new Matrix4x4(cos, -sin, 0f, 0f, sin, cos, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f);
        return this with { Transform = Transform * turn };
    }
}
