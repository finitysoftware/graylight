using System.Runtime.InteropServices;
using Graylight.Desktop.Platform;
using Graylight.TestSupport;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using WinRT;
using Xunit;

namespace Graylight.Desktop.UnitTests.Platform;

// The viewer talks to the Windows Runtime by hand. What it hands over is put into a real data package here and read
// back out through Microsoft's projection of the Windows Runtime classes, the way a share target reads it.
public sealed class SharedFileTests : IDisposable
{
    static readonly Guid DataPackageInterface = new("61EBF5C7-EFEA-4346-9554-981D7E198FFE");

    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    // The package keeps what it is given: the viewer's own hold on the file ends before the package is read.
    [Fact]
    public async Task PutInto_GivesTheFileItselfUnderItsName()
    {
        string path = _images.WriteBytes("a picture.png", [1, 2, 3]);
        var data = new DataPackage();
        IntPtr asAnyObject = MarshalInspectable<DataPackage>.FromManaged(data);
        using RuntimeObject package = new RuntimeObject(asAnyObject).As(DataPackageInterface);
        Marshal.Release(asAnyObject);

        using (SharedFile file = SharedFile.Open(path)!) file.PutInto(package);

        Assert.Equal("a picture.png", data.Properties.Title);
        IReadOnlyList<IStorageItem> shared = await data.GetView().GetStorageItemsAsync();
        Assert.Equal([path], shared.Select(item => item.Path));
    }

    [Fact]
    public void Open_FileThatIsGone_IsNull()
    {
        Assert.Null(SharedFile.Open(_images.PathFor("gone.png")));
    }

    // The viewer's thread is a single-threaded apartment, the kind on which waiting for the Windows Runtime can
    // wait for ever.
    [Fact]
    public void Open_OnASingleThreadedApartment_Finishes()
    {
        string path = _images.WriteBytes("a picture.png", [1, 2, 3]);
        SharedFile? file = null;
        var thread = new Thread(() => file = SharedFile.Open(path));
        thread.SetApartmentState(ApartmentState.STA);

        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "the wait for the file did not end");
        Assert.NotNull(file);
        file.Dispose();
    }
}
