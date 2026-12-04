using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;

namespace Graylight.Desktop.Overlay;

// Tells that a picture was copied, in a rounded panel centred near the bottom that stands above the strip while the
// strip is up. It rises as it fades in, is held, and sinks as it fades out; a copy while it is up only names the new
// picture and holds it anew. A long name is cut before its extension, which stays.
sealed class CopyNotice(GraphicsDevice graphics, InterfaceScale scale) : IDisposable
{
    const float HeldSeconds = 1.8f;
    const int TextHeight = 13; // In pixels at 100 %, as the menu's.

    int PanelHeight { get; } = scale.Pixels(36);
    int Padding { get; } = scale.Pixels(14); // Left and right of the content.
    int SymbolGap { get; } = scale.Pixels(10); // Between the check mark and the words.
    int CornerRadius { get; } = scale.Pixels(6);
    int Line { get; } = scale.Pixels(1);
    int Margin { get; } = scale.Pixels(24); // Under the panel, above the window's bottom or the strip.
    int Rise { get; } = scale.Pixels(12); // How far it slides as it fades.
    int MaxNameWidth { get; } = scale.Pixels(360);

    readonly Label _checkMark = new(graphics, [new("\uE73E", OverlayFonts.Symbols, scale.Pixels(16), 255)]);
    readonly Label _copied = new(graphics, [new(" copied", OverlayFonts.Text, scale.Pixels(TextHeight), 158)]);
    readonly OverlayFade _fade = new();
    Label[] _name = [];

    int Width => Padding * 2 + _checkMark.Width + SymbolGap + _name.Sum(part => part.Width) + _copied.Width;

    public bool WantsFrames => _fade.IsFading;

    public void Show(string path)
    {
        foreach (Label part in _name) part.Dispose();
        _name = NameParts(Path.GetFileName(path));
        _fade.Hold(HeldSeconds);
    }

    // A name without an extension is one part, since a label of no text has no pixels to upload. Whatever follows the
    // last dot counts as the extension, so it is cut too past half the room, leaving the stem the other half.
    Label[] NameParts(string name)
    {
        string extension = Path.GetExtension(name);
        if (extension.Length == 0) return [NamePart(name, MaxNameWidth)];

        Label end = NamePart(extension, MaxNameWidth / 2);
        return [NamePart(Path.GetFileNameWithoutExtension(name), MaxNameWidth - end.Width), end];
    }

    Label NamePart(string text, int maxWidth)
        => new(graphics, [new(text, OverlayFonts.StrongText, scale.Pixels(TextHeight), 255)], maxWidth);

    public void Update(float dt) => _fade.Update(dt, shown: false);

    // True when a fade has to start.
    public bool Poll(float dt) => _fade.Aim(dt, shown: false);

    // `below` is how much of the window's bottom is taken. The panel stands on whole pixels as it moves, so its words
    // never shimmer, and its rim lies around its fill, not beneath it, so no pixel is blended twice.
    public void Render(int windowWidth, int windowHeight, float below)
    {
        float opacity = _fade.Opacity;
        if (opacity <= 0f) return;

        int width = Width;
        float left = MathF.Round((windowWidth - width) * 0.5f);
        float top = MathF.Round(windowHeight - below - Margin - PanelHeight + (1f - opacity) * Rise);

        graphics.DrawSolid(Rounded(left + Line, top + Line, width - Line * 2, PanelHeight - Line * 2,
                                   CornerRadius - Line) with { Dither = 1f }, OverlayColors.Panel);
        graphics.DrawSolid(Rounded(left, top, width, PanelHeight, CornerRadius) with { Rim = Line },
                           OverlayColors.Line);

        float x = Place(_checkMark, left + Padding) + SymbolGap;
        foreach (Label part in _name) x = Place(part, x);
        Place(_copied, x);

        float Place(Label label, float labelLeft)
        {
            label.Draw(labelLeft, top + (PanelHeight - label.Height) / 2, windowWidth, windowHeight, opacity);
            return labelLeft + label.Width;
        }

        ViewConstants Rounded(float rectLeft, float rectTop, int rectWidth, int rectHeight, int radius)
            => ViewConstants.PixelRect(rectLeft, rectTop, rectWidth, rectHeight, windowWidth, windowHeight, opacity)
               with { CornerRadius = radius };
    }

    public void Dispose()
    {
        _checkMark.Dispose();
        _copied.Dispose();
        foreach (Label part in _name) part.Dispose();
    }
}
