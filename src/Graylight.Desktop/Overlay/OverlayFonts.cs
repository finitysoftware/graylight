using Graylight.Desktop.Platform;

namespace Graylight.Desktop.Overlay;

// The Windows fonts the overlays draw with. Windows 11 added new symbol and text faces, the text one finer at small
// sizes; the older fallbacks are on every version.
static class OverlayFonts
{
    public static readonly string Symbols = Installed("Segoe Fluent Icons") ?? "Segoe MDL2 Assets";
    public static readonly string Text = Installed("Segoe UI Variable Text") ?? "Segoe UI";
    public static readonly string StrongText = Installed("Segoe UI Variable Text Semibold") ?? "Segoe UI Semibold";

    static string? Installed(string face) => TextBitmap.HasFace(face) ? face : null;
}
