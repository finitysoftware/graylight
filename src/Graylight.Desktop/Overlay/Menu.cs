using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;

namespace Graylight.Desktop.Overlay;

sealed class Menu(GraphicsDevice graphics, InterfaceScale scale, int top) : IDisposable
{
    public enum Command { None, Open, OpenFolder, Copy, Print, Info }

    static readonly (Command Command, string Symbol, string Name)[] Commands =
    [
        (Command.Open, "", "Open"),
        (Command.OpenFolder, "", "Open folder"),
        (Command.Copy, "", "Copy"),
        (Command.Print, "", "Print"),
        (Command.Info, "", "Info"),
    ];

    int Width { get; } = scale.Pixels(200);
    int RowHeight { get; } = scale.Pixels(34); // As tall as the bar.
    int SymbolColumn { get; } = scale.Pixels(46); // As wide as a bar button, under the menu button.
    int NameLeft { get; } = scale.Pixels(41); // Inside the symbol column, which a symbol does not fill.
    int Room { get; } = scale.Pixels(4); // Padding above the first command and below the last.
    int Height => Commands.Length * RowHeight + Room * 2;

    readonly Label[] _symbols = [.. Commands.Select(command =>
        new Label(graphics, [new(command.Symbol, OverlayFonts.Symbols, scale.Pixels(16), 255)]))];
    readonly Label[] _names = [.. Commands.Select(command =>
        new Label(graphics, [new(command.Name, OverlayFonts.Text, scale.Pixels(13), 235)]))];

    readonly OverlayFade _fade = new();
    Command _hovered;

    public bool IsOpen { get; private set; }
    public bool WantsFrames => _fade.IsFading;

    public void Open() => IsOpen = true;
    public void Close() => IsOpen = false;

    public void CloseAtOnce()
    {
        Close();
        _fade.HideAtOnce();
    }

    public Command HitTest(int x, int y)
    {
        if (!IsOpen || x < 0 || x >= Width || y < top + Room) return Command.None;

        int row = (y - top - Room) / RowHeight;
        return row < Commands.Length ? Commands[row].Command : Command.None;
    }

    public void Update(float dt, int cursorX, int cursorY, bool cursorAvailable)
    {
        _fade.Update(dt, IsOpen);
        _hovered = cursorAvailable ? HitTest(cursorX, cursorY) : Command.None;
    }

    public void Render(int windowWidth, int windowHeight)
    {
        float opacity = _fade.Opacity;
        if (opacity <= 0f) return;

        graphics.DrawSolid(Across(top, Height) with { Dither = 1f }, OverlayColors.Panel);

        for (int i = 0; i < Commands.Length; i++)
        {
            int rowTop = top + Room + i * RowHeight;
            if (Commands[i].Command == _hovered) graphics.DrawSolid(Across(rowTop, RowHeight), OverlayColors.Hover);

            Label symbol = _symbols[i], name = _names[i];
            symbol.Draw((SymbolColumn - symbol.Width) / 2, rowTop + (RowHeight - symbol.Height) / 2,
                        windowWidth, windowHeight, opacity);
            name.Draw(NameLeft, rowTop + (RowHeight - name.Height) / 2, windowWidth, windowHeight, opacity);
        }

        ViewConstants Across(int rectTop, int height)
            => ViewConstants.PixelRect(0, rectTop, Width, height, windowWidth, windowHeight, opacity);
    }

    public void Dispose()
    {
        foreach (Label symbol in _symbols) symbol.Dispose();
        foreach (Label name in _names) name.Dispose();
    }
}
