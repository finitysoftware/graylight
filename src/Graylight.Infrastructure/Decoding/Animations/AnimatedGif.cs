using Graylight.Domain.Formats;

namespace Graylight.Infrastructure.Decoding.Animations;

// Animated GIF playback; a still GIF is left to WIC.
static class AnimatedGif
{
    static bool HandlesExtension(string extension)
        => string.Equals(extension, ".gif", StringComparison.OrdinalIgnoreCase);

    // Never throws: a missing or locked file is no animation.
    public static bool Is(string path)
    {
        if (!HandlesExtension(Path.GetExtension(path))) return false;

        try
        {
            return GifContainer.Read(ImageFile.ReadAllBytes(path)) is { Frames.Count: > 1 };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Null for a still GIF or one with a frame reaching past the canvas, which the caller then shows as a still.
    public static Animation? TryOpen(string path)
    {
        if (!HandlesExtension(Path.GetExtension(path))) return null;

        byte[] file = ImageFile.ReadAllBytes(path);
        if (GifContainer.Read(file) is not { Frames.Count: > 1 } layout
            || !layout.Frames.All(frame => frame.FitsOn(layout.Width, layout.Height)))
        {
            return null;
        }

        var pixels = new GifFramePixels(file, layout.Frames);
        return new Animation(layout.Width, layout.Height, layout.Frames.Count,
                             new CanvasFrames(layout.Width, layout.Height, layout.Frames, pixels.Decode,
                                              pixels.Dispose));
    }
}
