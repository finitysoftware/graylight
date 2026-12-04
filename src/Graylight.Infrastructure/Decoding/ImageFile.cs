namespace Graylight.Infrastructure.Decoding;

// Opens a picture for reading while sharing write and delete access, so a program still saving the file, or one
// moving or deleting it, is not blocked by the viewer.
static class ImageFile
{
    public static FileStream Open(string path, int bufferSize = 4096)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize);

    public static byte[] ReadAllBytes(string path)
    {
        using FileStream file = Open(path);
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }
}
