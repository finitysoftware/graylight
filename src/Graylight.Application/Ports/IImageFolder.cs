namespace Graylight.Application.Ports;

// The image files a folder holds, as far as this machine can open them.
public interface IImageFolder
{
    // Full paths of the images directly inside the directory, in no particular order.
    IEnumerable<string> ListImages(string directory);

    // Moves the file to the Recycle Bin. False when the file is still where it was.
    bool Recycle(string path);
}
