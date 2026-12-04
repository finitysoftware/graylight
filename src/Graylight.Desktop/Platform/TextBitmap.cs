using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Platform;

// Lines of text as BGRA pixels for the viewer's own window. GDI knows no alpha, so glyphs are drawn grey on black
// and the grey becomes the alpha of white pixels; a line's brightness is how opaque its glyphs come out.
static unsafe class TextBitmap
{
    // FontHeight is in pixels; Brightness is the glyphs' opacity, 255 being solid.
    public readonly record struct Line(string Text, string Face, int FontHeight, byte Brightness);

    const uint Format = DT_SINGLELINE | DT_NOPREFIX;

    // GDI never refuses a face it does not have: it silently draws with another one.
    public static bool HasFace(string face)
    {
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        IntPtr font = Font(0, face);
        SelectObject(dc, font);

        char* selected = stackalloc char[LF_FACESIZE];
        GetTextFace(dc, LF_FACESIZE, selected);

        DeleteDC(dc);
        DeleteObject(font);
        return face.Equals(new string(selected), StringComparison.OrdinalIgnoreCase);
    }

    // The lines stacked and centred, `spacing` pixels apart; a line wider than maxWidth ends in an ellipsis. The DC is
    // deleted first, because an object still selected into one cannot be deleted.
    public static byte[] Render(Line[] lines, int maxWidth, int spacing, out int width, out int height)
    {
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        var fonts = new IntPtr[lines.Length];
        var sizes = new RECT[lines.Length];

        width = 0;
        height = spacing * (lines.Length - 1);
        for (int i = 0; i < lines.Length; i++)
        {
            fonts[i] = Font(-lines[i].FontHeight, lines[i].Face); // negative: character height, not cell height
            SelectObject(dc, fonts[i]);
            DrawText(dc, lines[i].Text, -1, ref sizes[i], DT_CALCRECT | Format);
            width = Math.Max(width, Math.Min(sizes[i].Right, maxWidth));
            height += sizes[i].Bottom;
        }

        IntPtr bitmap = CreateTopDownBitmap(dc, width, height, out byte* bits);
        SelectObject(dc, bitmap);
        SetBkMode(dc, TRANSPARENT);

        int top = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            uint grey = lines[i].Brightness;
            SelectObject(dc, fonts[i]);
            SetTextColor(dc, grey | grey << 8 | grey << 16);
            var row = new RECT { Top = top, Right = width, Bottom = top + sizes[i].Bottom };
            DrawText(dc, lines[i].Text, -1, ref row, DT_CENTER | DT_END_ELLIPSIS | Format);
            top = row.Bottom + spacing;
        }
        GdiFlush();

        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = pixels[i + 1] = pixels[i + 2] = 255;
            pixels[i + 3] = bits[i + 1];
        }

        DeleteDC(dc);
        DeleteObject(bitmap);
        foreach (IntPtr font in fonts) DeleteObject(font);
        return pixels;
    }

    static IntPtr Font(int height, string face)
        => CreateFont(height, 0, 0, 0, FW_NORMAL, 0, 0, 0, DEFAULT_CHARSET, 0, 0, ANTIALIASED_QUALITY, 0, face);
}
