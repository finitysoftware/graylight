using System.Numerics;

namespace Graylight.Desktop.Overlay;

// The colours the overlays share, so that a panel, a hover and a line look the same wherever they are drawn. The
// panel's dark grey has only a dozen 8-bit steps once premultiplied, so a panel is drawn dithered: fading, it would
// otherwise take each step all at once, which over the translucent backdrop shows as flicker.
static class OverlayColors
{
    public static readonly Vector4 Panel = new(0.05f, 0.05f, 0.05f, 0.92f); // Solid enough to read over any picture.
    public static readonly Vector4 Hover = new(1f, 1f, 1f, 0.1f);
    public static readonly Vector4 Line = new(1f, 1f, 1f, 0.08f); // A panel's rim, and a rule across one.
}
