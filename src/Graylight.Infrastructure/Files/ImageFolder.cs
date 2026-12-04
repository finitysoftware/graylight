using Graylight.Application.Ports;
using Graylight.Infrastructure.Decoding;
using Graylight.Infrastructure.Shell;

namespace Graylight.Infrastructure.Files;

public sealed class ImageFolder : IImageFolder
{
    public IEnumerable<string> ListImages(string directory)
        => Directory.EnumerateFiles(directory)
            .Where(file => ImageDecoder.SupportedExtensions.Contains(Path.GetExtension(file)));

    public bool Recycle(string path) => RecycleBin.Send(path);
}
