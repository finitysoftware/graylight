using Graylight.Application.Navigation;
using Graylight.Application.Ports;
using Xunit;

namespace Graylight.Application.UnitTests.Navigation;

public sealed class ImageNavigatorTests
{
    const string Folder = @"C:\photos";

    // A folder whose listing is fixed, in the order given, and that records what it is asked to put in the bin.
    sealed class ListedFolder(params string[] fileNames) : IImageFolder
    {
        public string? AskedFor { get; private set; }
        public List<string> Recycled { get; } = [];
        public bool KeepsItsFiles { get; init; } // Set for a folder whose files stay put, as when one is in use.

        public IEnumerable<string> ListImages(string directory)
        {
            AskedFor = directory;
            return fileNames.Select(name => Path.Combine(directory, name));
        }

        public bool Recycle(string path)
        {
            Recycled.Add(path);
            return !KeepsItsFiles;
        }
    }

    static string In(string fileName) => Path.Combine(Folder, fileName);

    // A navigator that has just opened the first name, in a folder listing the names after it.
    static ImageNavigator Opened(string opened, params string[] fileNames)
    {
        var nav = new ImageNavigator(new ListedFolder(fileNames));
        nav.ScanFolder(In(opened));
        return nav;
    }

    [Fact]
    public void ScanFolder_ListsTheFolderOfTheOpenedFile()
    {
        var folder = new ListedFolder("a.png");

        new ImageNavigator(folder).ScanFolder(In("a.png"));

        Assert.Equal(Folder, folder.AskedFor);
    }

    [Fact]
    public void ScanFolder_SortsCaseInsensitively()
    {
        var nav = Opened("b.png", "c.bmp", "b.png", "A.jpg");

        Assert.Equal(["A.jpg", "b.png", "c.bmp"], nav.Files.Select(Path.GetFileName));
    }

    [Fact]
    public void ScanFolder_SetsCurrentIndexToOpenedFile()
    {
        var nav = Opened("m.png", "a.png", "m.png", "z.png");

        Assert.Equal(1, nav.CurrentIndex);
        Assert.Equal(In("m.png"), nav.CurrentFile);
    }

    [Fact]
    public void ScanFolder_FileTheListingDoesNotHold_JoinsTheImagesAsTheCurrentOne()
    {
        var nav = Opened("icon.ico", "a.png", "m.png");

        Assert.Equal(["a.png", "icon.ico", "m.png"], nav.Files.Select(Path.GetFileName));
        Assert.Equal(In("icon.ico"), nav.CurrentFile);
    }

    [Fact]
    public void ScanFolder_OpenedFileSpelledInAnotherCase_IsListedOnce()
    {
        var nav = Opened("M.PNG", "a.png", "m.png");

        Assert.Equal([In("a.png"), In("m.png")], nav.Files);
        Assert.Equal(1, nav.CurrentIndex);
    }

    [Fact]
    public void ScanFolder_RelativePath_ListsTheFolderItResolvesTo()
    {
        var folder = new ListedFolder("a.png", "b.png");
        var nav = new ImageNavigator(folder);

        nav.ScanFolder("b.png");

        Assert.Equal(Environment.CurrentDirectory, folder.AskedFor);
        Assert.Equal([Path.GetFullPath("a.png"), Path.GetFullPath("b.png")], nav.Files);
        Assert.Equal(Path.GetFullPath("b.png"), nav.CurrentFile);
    }

    [Fact]
    public void MoveTo_AnotherImage_MakesItCurrent()
    {
        var nav = Opened("a.png", "a.png", "b.png", "c.png");

        Assert.True(nav.MoveTo(2));
        Assert.Equal(In("c.png"), nav.CurrentFile);
    }

    [Fact]
    public void MoveTo_RejectsOutOfRangeAndSameIndex()
    {
        var nav = Opened("a.png", "a.png", "b.png");

        Assert.False(nav.MoveTo(-1));
        Assert.False(nav.MoveTo(2));
        Assert.False(nav.MoveTo(0));
        Assert.Equal(0, nav.CurrentIndex);
    }

    [Fact]
    public void HasFiles_IsFalseBeforeAScanAndTrueAfterOne()
    {
        var nav = new ImageNavigator(new ListedFolder("a.png"));
        Assert.False(nav.HasFiles);
        Assert.Equal(string.Empty, nav.CurrentFile);
        Assert.False(nav.MoveTo(0));

        nav.ScanFolder(In("a.png"));

        Assert.True(nav.HasFiles);
        Assert.Equal(1, nav.Count);
    }

    [Fact]
    public void RecycleCurrent_PutsTheCurrentFileInTheBin_AndThePictureAfterItIsCurrent()
    {
        var folder = new ListedFolder("a.png", "b.png", "c.png");
        var nav = new ImageNavigator(folder);
        nav.ScanFolder(In("b.png"));

        Assert.True(nav.RecycleCurrent());

        Assert.Equal([In("b.png")], folder.Recycled);
        Assert.Equal([In("a.png"), In("c.png")], nav.Files);
        Assert.Equal(In("c.png"), nav.CurrentFile);
    }

    [Fact]
    public void RecycleCurrent_OfTheLastPicture_MakesTheOneBeforeItCurrent()
    {
        var nav = Opened("c.png", "a.png", "b.png", "c.png");

        Assert.True(nav.RecycleCurrent());

        Assert.Equal([In("a.png"), In("b.png")], nav.Files);
        Assert.Equal(In("b.png"), nav.CurrentFile);
    }

    [Fact]
    public void RecycleCurrent_OfTheOnlyPicture_LeavesNone()
    {
        var nav = Opened("a.png", "a.png");

        Assert.True(nav.RecycleCurrent());

        Assert.False(nav.HasFiles);
        Assert.Equal(0, nav.CurrentIndex);
        Assert.Equal(string.Empty, nav.CurrentFile);
    }

    [Fact]
    public void RecycleCurrent_FileThatStaysWhereItIs_StaysAmongThePictures()
    {
        var nav = new ImageNavigator(new ListedFolder("a.png", "b.png") { KeepsItsFiles = true });
        nav.ScanFolder(In("a.png"));

        Assert.False(nav.RecycleCurrent());

        Assert.Equal([In("a.png"), In("b.png")], nav.Files);
        Assert.Equal(In("a.png"), nav.CurrentFile);
    }

    [Fact]
    public void RecycleCurrent_WithoutPictures_AsksNothingOfTheFolder()
    {
        var folder = new ListedFolder();
        var nav = new ImageNavigator(folder);

        Assert.False(nav.RecycleCurrent());

        Assert.Empty(folder.Recycled);
    }
}
