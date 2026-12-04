using System.Drawing;
using System.Numerics;
using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;
using Graylight.Infrastructure.Decoding;

namespace Graylight.Desktop.Overlay;

// What the picture is and what took it, on a rounded card along the window's right side, inset from the edges, below
// the bar and above the strip, with the viewer's name, version and links at its foot. It slides in from the right as
// it fades in, and back out as it fades out.
sealed class InfoPanel(GraphicsDevice graphics, InterfaceScale scale, int top) : IDisposable
{
    public enum Hit { None, Panel, Close, Website, Repository }

    public const string WebsiteAddress = "https://finitysoftware.io";
    public const string RepositoryAddress = "https://github.com/finitysoftware/graylight";

    static readonly string Version = $"Version {typeof(InfoPanel).Assembly.GetName().Version!.ToString(3)}";

    const int IconPoints = 32; // The icon's size at 100 %.

    int Width { get; } = scale.Pixels(400);
    int Margin { get; } = scale.Pixels(8); // Between the card and the window's edge, the bar and the strip.
    int Padding { get; } = scale.Pixels(16);
    int Slide { get; } = scale.Pixels(12); // How far it moves as it fades.
    int Line { get; } = scale.Pixels(1);
    int CardRadius { get; } = scale.Pixels(8);
    int HeaderHeight { get; } = scale.Pixels(40);
    int CloseSize { get; } = scale.Pixels(32);
    int RowHeight { get; } = scale.Pixels(22);
    int SectionPadding { get; } = scale.Pixels(10); // Above and below a section's rows.
    int ValueGap { get; } = scale.Pixels(12); // The least room between a label and its value.
    int IconSize { get; } = scale.Pixels(IconPoints);
    int IconGap { get; } = scale.Pixels(12); // Between the icon and the viewer's name.
    int CornerRadius { get; } = scale.Pixels(6); // Of the close button's and a link's hover.
    int LinkHeight { get; } = scale.Pixels(24);
    int LinkPadding { get; } = scale.Pixels(6); // Around a link, where its hover shows.
    int LinkGap { get; } = scale.Pixels(4); // Between two links' hovers.
    int GlyphGap { get; } = scale.Pixels(6);

    int FooterHeight => IconSize + Padding * 2;

    readonly Label _title = Words(graphics, scale, "Info", OverlayFonts.Text, 13, 158);
    readonly Label _closeGlyph = Words(graphics, scale, "", OverlayFonts.Symbols, 12, 158);
    readonly LazyTexture _icon = Icon(graphics, scale.Pixels(IconPoints));
    readonly Label _appName = Words(graphics, scale, "Graylight", OverlayFonts.StrongText, 13, 255);
    readonly Label _version = Words(graphics, scale, Version, OverlayFonts.Text, 11, 128);
    readonly (Hit Hit, Label Glyph, Label Name)[] _links =
    [
        (Hit.Website, Words(graphics, scale, "", OverlayFonts.Symbols, 13, 200),
         Words(graphics, scale, "finitysoftware.io", OverlayFonts.Text, 12, 200)),
        (Hit.Repository, Words(graphics, scale, "", OverlayFonts.Symbols, 13, 200),
         Words(graphics, scale, "GitHub", OverlayFonts.Text, 12, 200)),
    ];

    readonly OverlayFade _fade = new();
    Label? _name, _folder;
    (Label Name, Label Value)[][] _sections = [];
    RectangleF _card; // Where the card stands once slid in, as the last frame laid it out.
    Hit _hovered;

    public bool IsOpen { get; private set; }
    public bool WantsFrames => _fade.IsFading;

    public void Show(string path, PictureDetails details)
    {
        DisposeContent();
        int room = Width - Padding * 2;
        _name = Words(graphics, scale, Path.GetFileName(path), OverlayFonts.StrongText, 15, 255, room);
        _folder = Words(graphics, scale, Path.GetDirectoryName(path)!, OverlayFonts.Text, 12, 128, room);
        _sections = [Rows(PictureFacts.About(path, details)), Rows(PictureFacts.Camera(details))];
        IsOpen = true;
    }

    // A value too long for the room its label leaves ends in an ellipsis.
    (Label Name, Label Value)[] Rows((string Label, string Value)[] facts) => [.. facts.Select(fact =>
    {
        Label name = Words(graphics, scale, fact.Label, OverlayFonts.Text, 12, 128);
        int room = Width - Padding * 2 - name.Width - ValueGap;
        return (name, Words(graphics, scale, fact.Value, OverlayFonts.Text, 12, 235, room));
    })];

    public void Close() => IsOpen = false;

    // Against the card as the last frame laid it out, which is where the user sees it.
    public Hit HitTest(int x, int y)
    {
        if (!IsOpen || !_card.Contains(x, y)) return Hit.None;
        if (CloseBox(_card).Contains(x, y)) return Hit.Close;

        float linksTop = LinksTop(_card);
        if (y < linksTop || y >= linksTop + LinkHeight) return Hit.Panel;

        foreach (var link in Links(_card))
            if (x >= link.Left - LinkPadding && x < link.Left + link.Width + LinkPadding) return link.Hit;
        return Hit.Panel;
    }

    RectangleF CloseBox(RectangleF card)
    {
        float inset = (HeaderHeight - CloseSize) / 2f;
        return new RectangleF(card.Right - inset - CloseSize, card.Top + inset, CloseSize, CloseSize);
    }

    float FooterTop(RectangleF card) => card.Bottom - FooterHeight;

    float LinksTop(RectangleF card) => FooterTop(card) + Padding + (IconSize - LinkHeight) / 2f;

    // Each link with its left edge and its width, the website's first; the last one's hover ends a padding in from the
    // card's right edge.
    IEnumerable<(Hit Hit, Label Glyph, Label Name, float Left, int Width)> Links(RectangleF card)
    {
        int[] widths = [.. _links.Select(link => link.Glyph.Width + GlyphGap + link.Name.Width)];
        float left = card.Right - Padding - widths.Sum(width => width + LinkPadding * 2) - LinkGap * (widths.Length - 1)
                   + LinkPadding;
        for (int i = 0; i < _links.Length; i++)
        {
            yield return (_links[i].Hit, _links[i].Glyph, _links[i].Name, left, widths[i]);
            left += widths[i] + LinkPadding * 2 + LinkGap;
        }
    }

    // The card's bottom follows the strip by whole pixels, so the foot that hangs from it never stands between two.
    public void Update(float dt, int cursorX, int cursorY, bool cursorAvailable, int windowWidth, int windowHeight,
                       float stripHeight)
    {
        _fade.Update(dt, IsOpen);
        _card = RectangleF.FromLTRB(windowWidth - Margin - Width, top + Margin,
                                    windowWidth - Margin, MathF.Round(windowHeight - Margin - stripHeight));
        _hovered = cursorAvailable ? HitTest(cursorX, cursorY) : Hit.None;
    }

    // The rim lies around the fill, not beneath it, so no pixel is blended twice. The card slides by whole pixels, so
    // every label always stands on them; between two, its words would shimmer as it moved.
    public void Render(int windowWidth, int windowHeight)
    {
        float opacity = _fade.Opacity;
        if (opacity <= 0f) return;

        RectangleF card = _card;
        card.Offset(MathF.Round((1f - opacity) * Slide), 0f);
        RectangleF fill = RectangleF.Inflate(card, -Line, -Line);
        graphics.DrawSolid(Pixels(fill) with { CornerRadius = CardRadius - Line, Dither = 1f }, OverlayColors.Panel);
        graphics.DrawSolid(Pixels(card) with { CornerRadius = CardRadius, Rim = Line }, OverlayColors.Line);

        RectangleF close = CloseBox(card);
        if (_hovered == Hit.Close) Fill(close, OverlayColors.Hover, CornerRadius);
        Centre(_closeGlyph, close);
        Draw(_title, card.Left + Padding, card.Top + (HeaderHeight - _title.Height) / 2);

        float y = card.Top + HeaderHeight;
        Draw(_name!, card.Left + Padding, y);
        y += _name!.Height;
        Draw(_folder!, card.Left + Padding, y);
        y += _folder!.Height + SectionPadding;

        foreach ((Label Name, Label Value)[] rows in _sections.Where(rows => rows.Length > 0))
        {
            Separator(y);
            y += SectionPadding;
            foreach (var (name, value) in rows)
            {
                Draw(name, card.Left + Padding, y + (RowHeight - name.Height) / 2);
                Draw(value, card.Right - Padding - value.Width, y + (RowHeight - value.Height) / 2);
                y += RowHeight;
            }
            y += SectionPadding;
        }

        float footerTop = FooterTop(card);
        Separator(footerTop);
        var icon = new RectangleF(card.Left + Padding, footerTop + Padding, IconSize, IconSize);
        graphics.DrawQuad(_icon.Slot(), Pixels(icon));
        float nameLeft = icon.Right + IconGap;
        float nameTop = icon.Top + (IconSize - _appName.Height - _version.Height) / 2;
        Draw(_appName, nameLeft, nameTop);
        Draw(_version, nameLeft, nameTop + _appName.Height);

        float linksTop = LinksTop(card);
        foreach (var link in Links(card))
        {
            if (_hovered == link.Hit)
                Fill(new RectangleF(link.Left - LinkPadding, linksTop, link.Width + LinkPadding * 2, LinkHeight),
                     OverlayColors.Hover, CornerRadius);
            Draw(link.Glyph, link.Left, linksTop + (LinkHeight - link.Glyph.Height) / 2);
            Draw(link.Name, link.Left + link.Glyph.Width + GlyphGap, linksTop + (LinkHeight - link.Name.Height) / 2);
        }

        void Separator(float lineTop)
            => Fill(new RectangleF(card.Left + Line, lineTop, card.Width - Line * 2, Line), OverlayColors.Line);

        void Draw(Label label, float labelLeft, float labelTop)
            => label.Draw(labelLeft, labelTop, windowWidth, windowHeight, opacity);

        void Centre(Label label, RectangleF box)
            => Draw(label, box.Left + (box.Width - label.Width) / 2, box.Top + (box.Height - label.Height) / 2);

        void Fill(RectangleF rect, Vector4 color, int radius = 0)
            => graphics.DrawSolid(Pixels(rect) with { CornerRadius = radius }, color);

        ViewConstants Pixels(RectangleF rect)
            => ViewConstants.PixelRect(rect.X, rect.Y, rect.Width, rect.Height, windowWidth, windowHeight, opacity);
    }

    // The viewer's own icon, cut from the largest picture in it.
    static LazyTexture Icon(GraphicsDevice graphics, int size)
    {
        using Stream resource = typeof(InfoPanel).Assembly.GetManifestResourceStream("app.ico")!;
        using var icon = new MemoryStream();
        resource.CopyTo(icon);
        return new LazyTexture(graphics, ImageDecoder.DecodeSquareBgra(icon.ToArray(), size), size, size);
    }

    static Label Words(GraphicsDevice graphics, InterfaceScale scale, string text, string face, int height,
                       byte brightness, int maxWidth = int.MaxValue)
        => new(graphics, [new(text, face, scale.Pixels(height), brightness)], maxWidth);

    void DisposeContent()
    {
        _name?.Dispose();
        _folder?.Dispose();
        foreach (var (name, value) in _sections.SelectMany(rows => rows))
        {
            name.Dispose();
            value.Dispose();
        }
    }

    public void Dispose()
    {
        DisposeContent();
        _icon.Dispose();
        foreach (Label label in (Label[])[_title, _closeGlyph, _appName, _version]) label.Dispose();
        foreach (var (_, glyph, name) in _links)
        {
            glyph.Dispose();
            name.Dispose();
        }
    }
}
