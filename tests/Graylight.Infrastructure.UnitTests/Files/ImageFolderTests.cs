using Graylight.Infrastructure.Files;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Files;

public sealed class ImageFolderTests : IDisposable
{
    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    string Touch(string fileName) => _images.WriteBytes(fileName, []);

    [Fact]
    public void ListImages_ReturnsTheFullPathsOfFilesTheViewerCanOpen()
    {
        string png = Touch("b.png");
        string jpg = Touch("A.JPG");
        string bmp = Touch("c.bmp");
        string ico = Touch("icon.ico");
        Touch("notes.txt");

        var listed = new ImageFolder().ListImages(_images.Directory);

        Assert.Equal(new[] { jpg, png, bmp, ico }.Order(), listed.Order());
    }

    [Fact]
    public void ListImages_IncludesTheFormatsOfTheBundledDecoders()
    {
        Touch("a.webp");
        Touch("b.nef");
        Touch("c.nrw");
        Touch("d.dng");
        Touch("e.raf");

        var listed = new ImageFolder().ListImages(_images.Directory);

        Assert.Equal(["a.webp", "b.nef", "c.nrw", "d.dng", "e.raf"],
                     listed.Select(Path.GetFileName).Order());
    }

    [Fact]
    public void ListImages_FolderWithoutImages_IsEmpty()
    {
        Touch("notes.txt");

        Assert.Empty(new ImageFolder().ListImages(_images.Directory));
    }

    // The file is told apart in the bin by its content, which no other file has.
    [Fact]
    public void Recycle_MovesTheFileIntoTheRecycleBin()
    {
        byte[] content = Guid.NewGuid().ToByteArray();
        string path = _images.WriteBytes("a.png", content);

        Assert.True(new ImageFolder().Recycle(path));

        Assert.False(File.Exists(path));
        Assert.True(RecycledFile.TakeOut(path, content));
    }

    [Fact]
    public void Recycle_FileAnotherProgramHoldsOpen_IsFalseAndTheFileStays()
    {
        string path = Touch("a.png");

        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.False(new ImageFolder().Recycle(path));

        Assert.True(File.Exists(path));
    }
}
