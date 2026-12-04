using Graylight.Domain.Formats;

namespace Graylight.Infrastructure.Decoding.Animations;

// Animated PNG playback; a still PNG is left to WIC.
static class AnimatedPng
{
    static bool HandlesExtension(string extension)
        => string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
        || string.Equals(extension, ".apng", StringComparison.OrdinalIgnoreCase);

    // Never throws: a missing or locked file is no animation.
    public static bool Is(string path)
    {
        if (!HandlesExtension(Path.GetExtension(path))) return false;

        try
        {
            using FileStream file = ImageFile.Open(path);
            return ApngContainer.IsAnimated(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Null for a still PNG or one with a frame outside the canvas, which the caller then shows as a still. WIC does
    // not know APNG frames, so each is handed to it as a small PNG of its own, cut from the file.
    public static Animation? TryOpen(string path)
    {
        if (!Is(path)) return null;

        byte[] file = ImageFile.ReadAllBytes(path);
        if (ApngContainer.Read(file) is not { Frames.Count: > 1 } layout
            || !layout.Frames.All(frame => frame.Placement.FitsOn(layout.Width, layout.Height)))
        {
            return null;
        }

        return new Animation(layout.Width, layout.Height, layout.Frames.Count,
                             new CanvasFrames(layout.Width, layout.Height,
                                              [.. layout.Frames.Select(frame => frame.Placement)],
                                              index => WicDecoder.DecodeToBgra(
                                                  ApngContainer.FramePng(file, layout.Frames[index]))));
    }
}
