using Graylight.Desktop.Platform;
using Graylight.Infrastructure.Decoding;

namespace Graylight.Desktop;

// The dialog that picks the picture to view, from the menu and from the words in an empty window.
static class ImageFileDialog
{
    static readonly string Filter =
        $"Image Files\0{string.Join(';', ImageDecoder.SupportedExtensions.Select(extension => "*" + extension))}\0All Files\0*.*\0";

    // Null when it was cancelled.
    public static string? Show(IntPtr owner) => OpenFileDialog.Show(owner, "Select an image to view", Filter);
}
