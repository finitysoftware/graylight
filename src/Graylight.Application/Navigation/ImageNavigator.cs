using Graylight.Application.Ports;

namespace Graylight.Application.Navigation;

// The images of the opened file's folder in display order, and the current position among them.
public sealed class ImageNavigator(IImageFolder folder)
{
    public string[] Files { get; private set; } = [];
    public int CurrentIndex { get; private set; }

    public int Count => Files.Length;
    public bool HasFiles => Count > 0;
    public string CurrentFile => HasFiles ? Files[CurrentIndex] : string.Empty;

    // Makes the given file, possibly a relative path, current. It is always among the images, also when the folder's
    // listing leaves it out.
    public void ScanFolder(string imagePath)
    {
        string opened = Path.GetFullPath(imagePath);
        Files = folder.ListImages(Path.GetDirectoryName(opened)!)
            .Append(opened)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        CurrentIndex = Array.FindIndex(Files, file => string.Equals(file, opened, StringComparison.OrdinalIgnoreCase));
    }

    // False when there is no such image or it is current already.
    public bool MoveTo(int index)
    {
        if (index < 0 || index >= Count || index == CurrentIndex) return false;

        CurrentIndex = index;
        return true;
    }

    // The image after it becomes current, or the one before when it was the last. False, with nothing changed, when
    // the file is still where it was.
    public bool RecycleCurrent()
    {
        if (!HasFiles || !folder.Recycle(CurrentFile)) return false;

        Files = [.. Files.Where((_, index) => index != CurrentIndex)];
        if (CurrentIndex > 0 && CurrentIndex == Count) CurrentIndex--;
        return true;
    }
}
