using Graylight.Desktop.Loading;
using Xunit;

namespace Graylight.Desktop.UnitTests.Loading;

// The cache only keeps count of the images it is handed, so the tests need neither a device nor real textures.
public sealed class PrefetchCacheTests
{
    readonly List<GpuImage> _released = [];
    readonly PrefetchCache _cache;

    public PrefetchCacheTests() => _cache = new PrefetchCache(_released.Add);

    static GpuImage Image(string path, int width = 100, int height = 100)
        => new(path, Texture: null!, SrvSlot: 0, width, height);

    [Fact]
    public void Take_HandsTheImageOverOnce()
    {
        GpuImage image = Image("a.png");
        _cache.TryAdd(image);

        Assert.Same(image, _cache.Take("A.PNG")); // paths compare as file names do
        Assert.Null(_cache.Take("a.png"));
        Assert.False(_cache.Contains("a.png"));
    }

    [Fact]
    public void TryAdd_ImageAlreadyHere_IsRefused()
    {
        _cache.TryAdd(Image("a.png"));

        Assert.False(_cache.TryAdd(Image("a.png")));
    }

    [Fact]
    public void TryAdd_BeyondFourImages_DropsTheOneAddedFirst()
    {
        string[] paths = ["a.png", "b.png", "c.png", "d.png", "e.png"];

        foreach (string path in paths) Assert.True(_cache.TryAdd(Image(path)));

        Assert.False(_cache.Contains("a.png"));
        Assert.All(paths[1..], path => Assert.True(_cache.Contains(path)));
        Assert.Equal("a.png", Assert.Single(_released).Path);
    }

    [Fact]
    public void TryAdd_BeyondTheMemoryBudget_DropsTheOneAddedFirst()
    {
        _cache.TryAdd(Image("first.png", 8000, 6000)); // 244 MiB with its smaller copies; the budget is 256 MiB
        _cache.TryAdd(Image("second.png", 8000, 6000));

        Assert.False(_cache.Contains("first.png"));
        Assert.True(_cache.Contains("second.png"));
    }

    [Fact]
    public void TryAdd_ImageLargerThanTheWholeBudget_IsRefused()
    {
        Assert.False(_cache.TryAdd(Image("huge.png", 10000, 10000)));
        Assert.False(_cache.Contains("huge.png"));
    }

    // A picture is kept with its smaller copies, a third again of its own size; this one is exactly the budget without
    // them.
    [Fact]
    public void TryAdd_ImageThatFitsTheBudgetOnlyWithoutItsSmallerCopies_IsRefused()
    {
        Assert.False(PrefetchCache.CanHold(8192, 8192));
        Assert.False(_cache.TryAdd(Image("large.png", 8192, 8192)));
        Assert.True(_cache.TryAdd(Image("smaller.png", 7000, 7000)));
    }

    [Fact]
    public void Clear_EmptiesTheCache()
    {
        _cache.TryAdd(Image("a.png"));

        _cache.Clear();

        Assert.False(_cache.Contains("a.png"));
        Assert.Equal("a.png", Assert.Single(_released).Path);
    }
}
