using System.Drawing.Imaging;
using System.Drawing;
using Graylight.Application.Viewing;
using Graylight.Desktop.Thumbnails;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Thumbnails;

[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class ThumbnailCacheTests(GpuFixture gpu) : IDisposable
{
    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    string[] Thumbnails(int count)
        => Enumerable.Range(0, count)
            .Select(i => _images.SaveSolid($"thumb{i:D3}.png", 8, 8, Color.Gray, ImageFormat.Png))
            .ToArray();

    void UploadAll(ThumbnailCache cache)
    {
        Assert.True(SpinWait.SpinUntil(() =>
        {
            gpu.Frame(cache.ProcessUploads);
            return !cache.IsBusy;
        }, TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public void RequestedThumbnails_AreDecodedInTheBackgroundAndDrawableAfterUpload()
    {
        using var cache = new ThumbnailCache(gpu.Graphics, InterfaceScale.One);
        string[] paths = Thumbnails(6);
        Assert.False(cache.IsBusy);

        Array.ForEach(paths, cache.Request);

        Assert.True(cache.IsBusy);
        Assert.Null(cache.Get(paths[0])); // decoding in the background, not on the GPU yet
        UploadAll(cache);
        Assert.All(paths, path => Assert.NotNull(cache.Get(path)));
        gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void UndecodableFile_IsDroppedAndCanBeRequestedAgain()
    {
        using var cache = new ThumbnailCache(gpu.Graphics, InterfaceScale.One);
        string path = _images.WriteBytes("broken.png", [1, 2, 3, 4]);

        cache.Request(path);
        UploadAll(cache);

        Assert.Null(cache.Get(path));
        cache.Request(path);
        Assert.True(cache.IsBusy); // decoding again
        UploadAll(cache);
    }

    [Fact]
    public void RequestingACachedThumbnailAgain_DoesNoNewWork()
    {
        using var cache = new ThumbnailCache(gpu.Graphics, InterfaceScale.One);
        string[] paths = Thumbnails(1);
        cache.Request(paths[0]);
        UploadAll(cache);

        cache.Request(paths[0]);

        Assert.False(cache.IsBusy);
    }

    [Fact]
    public void BeyondItsCapacity_EvictsTheLeastRecentlyUsed()
    {
        using var cache = new ThumbnailCache(gpu.Graphics, InterfaceScale.One);
        string[] paths = Thumbnails(125);

        Array.ForEach(paths, cache.Request);
        UploadAll(cache);

        Assert.Equal(120, paths.Count(path => cache.Get(path) is not null));
        gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void AtALargerScale_ThumbnailsAreDecodedThatMuchLarger()
    {
        using var cache = new ThumbnailCache(gpu.Graphics, InterfaceScale.FromDpi(144));
        string path = Thumbnails(1)[0];

        cache.Request(path);
        UploadAll(cache);

        Assert.Equal(96, cache.ThumbnailSize);
        Assert.Equal(96 * 96 * 4, cache.Get(path)!.Pixels.Length);
        gpu.AssertDeviceHealthy();
    }
}
