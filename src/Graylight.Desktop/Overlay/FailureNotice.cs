using Graylight.Desktop.Graphics;

namespace Graylight.Desktop.Overlay;

sealed class FailureNotice(GraphicsDevice graphics) : IDisposable
{
    const string Message = "This image can’t be opened";
    const int MaxWidth = 640; // A longer file name ends in an ellipsis.
    const int LineSpacing = 10;

    string? _path;
    Label? _words;

    // On whole pixels, so the glyphs stay as sharp as they were drawn.
    public void Render(string path, int viewWidth, int viewHeight)
    {
        if (_path != path)
        {
            _words?.Dispose();
            _words = new Label(graphics,
                [new(Message, "Segoe UI Semilight", 26, 235), new(Path.GetFileName(path), "Segoe UI", 15, 150)],
                MaxWidth, LineSpacing);
            _path = path;
        }

        _words!.Draw(MathF.Round((viewWidth - _words.Width) * 0.5f), MathF.Round((viewHeight - _words.Height) * 0.5f),
                     viewWidth, viewHeight);
    }

    public void Dispose() => _words?.Dispose();
}
