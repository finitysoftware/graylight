using System.Drawing.Imaging;
using System.Drawing;
using Graylight.Application.Viewing;
using Graylight.Desktop.Overlay;
using Graylight.Desktop.Thumbnails;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Overlay;

[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class LoadingPlaceholderTests : IDisposable
{
    const int Width = GpuFixture.Width;
    const int Height = GpuFixture.Height;
    const float Frame = 0.016f;

    static readonly Color Gray = Color.FromArgb(255, 128, 128, 128);
    static readonly Color DimmedGray = Color.FromArgb(255, 90, 90, 90); // Gray under the ring's shade, 30 % darker.

    readonly GpuFixture _gpu;
    readonly TestImages _images = new();
    readonly ThumbnailCache _cache;
    readonly LoadingPlaceholder _placeholder;

    public LoadingPlaceholderTests(GpuFixture gpu)
    {
        _gpu = gpu;
        _cache = new ThumbnailCache(gpu.Graphics, InterfaceScale.One);
        _placeholder = new LoadingPlaceholder(gpu.Graphics, _cache);
    }

    public void Dispose()
    {
        _gpu.Graphics.WaitForGpu();
        _placeholder.Dispose();
        _cache.Dispose();
        _images.Dispose();
    }

    string FileWithThumbnail()
        => WithThumbnail(_images.SaveSolid("slow.png", 8, 8, Gray, ImageFormat.Png), _cache);

    string WithThumbnail(string path, ThumbnailCache cache)
    {
        cache.Request(path);
        Assert.True(SpinWait.SpinUntil(() =>
        {
            _gpu.Frame(cache.ProcessUploads);
            return !cache.IsBusy;
        }, TimeSpan.FromSeconds(30)));
        return path;
    }

    void Wait(string? loadingPath, float seconds)
    {
        for (float waited = 0; waited < seconds; waited += Frame) _placeholder.Update(Frame, loadingPath);
    }

    RenderedFrame Capture(double nowSeconds = 0)
        => _gpu.Capture(() => _placeholder.Render(Width, Height, nowSeconds));

    // The strongest pixel in a small square around a point.
    static int Brightest(RenderedFrame frame, int centerX, int centerY)
    {
        int brightest = 0;
        for (int y = centerY - 3; y <= centerY + 3; y++)
            for (int x = centerX - 3; x <= centerX + 3; x++)
                brightest = Math.Max(brightest, frame.At(x, y).R);
        return brightest;
    }

    [Fact]
    public void LoadThatFinishesWithinAFifthOfASecond_NeverShowsIt()
    {
        Wait("a.png", 0.18f);
        Assert.Equal(0f, _placeholder.Opacity);

        Wait(null, 0.1f);
        Assert.Equal(0f, _placeholder.Opacity);
        Assert.False(_placeholder.WantsFrames);
    }

    [Fact]
    public void LoadStillRunningAfterAFifthOfASecond_FadesItIn()
    {
        Wait("a.png", 0.25f);
        Assert.InRange(_placeholder.Opacity, 0.01f, 0.99f);

        Wait("a.png", 1f);
        Assert.Equal(1f, _placeholder.Opacity);
        Assert.True(_placeholder.WantsFrames); // the spinner keeps turning
    }

    [Fact]
    public void LoadThatFinishes_FadesItOutAndTheNextWaitStartsFromZero()
    {
        Wait("a.png", 1f);

        Wait(null, 0.05f);
        Assert.InRange(_placeholder.Opacity, 0.01f, 0.99f);
        Assert.True(_placeholder.WantsFrames);
        Wait(null, 1f);
        Assert.Equal(0f, _placeholder.Opacity);

        Wait("b.png", 0.18f); // the time the first load took does not count for the second
        Assert.Equal(0f, _placeholder.Opacity);
    }

    [Fact]
    public void KeepingOnLoadingOneFileAfterAnother_DoesNotStartTheWaitAgain()
    {
        Wait("a.png", 0.15f);
        Wait("b.png", 0.15f);

        Assert.True(_placeholder.Opacity > 0f);
    }

    [Fact]
    public void Shown_CoversTheWholeViewWithTheFilesThumbnailOpaqueAndShaded()
    {
        Wait(FileWithThumbnail(), 2f);

        RenderedFrame frame = Capture();

        frame.AssertPixel(DimmedGray, 5, 5, 2);
        frame.AssertPixel(DimmedGray, Width - 5, Height - 5, 2);
        frame.AssertPixel(DimmedGray, Width / 2, Height / 2, 2); // the middle of the ring is open
    }

    // In the 64 px thumbnail the black-to-white edge is one pixel wide; merely stretched over the view it would be a
    // visible band of ten screen pixels.
    [Fact]
    public void Shown_BlursTheThumbnailUntilItsPixelsCannotBeToldApart()
    {
        string path = WithThumbnail(_images.Save("edge.png", 64, 64,
            (x, _) => x < 32 ? Color.Black : Color.White, ImageFormat.Png), _cache);
        Wait(path, 2f);

        RenderedFrame frame = Capture();

        int row = Height / 4; // clear of the ring
        for (int x = 1; x < Width; x++)
            Assert.InRange(frame.At(x, row).R - frame.At(x - 1, row).R, 0, 4);
        Assert.True(frame.At(Width / 2 + 200, row).R - frame.At(Width / 2 - 200, row).R > 120);
    }

    // The ring has a radius of 15 px; at time zero its head points right and its tail starts just below.
    [Fact]
    public void Shown_DrawsARingInTheMiddleThatIsSolidAtItsHeadAndThinsOutBehindIt()
    {
        Wait("no-thumbnail.png", 2f);

        RenderedFrame frame = Capture();

        Assert.True(Brightest(frame, Width / 2 + 15, Height / 2 - 2) > 200);
        Assert.InRange(Brightest(frame, Width / 2 - 15, Height / 2), 60, 190); // half way along
        frame.AssertPixel(RenderedFrame.Backdrop, Width / 2, Height / 2);       // open in the middle
        frame.AssertPixel(RenderedFrame.Backdrop, 5, 5);                        // and nothing else without a thumbnail
    }

    [Fact]
    public void Ring_TurnsClockwiseOnceASecond()
    {
        Wait("no-thumbnail.png", 2f);

        RenderedFrame quarterTurn = Capture(nowSeconds: 0.25);

        Assert.True(Brightest(quarterTurn, Width / 2 + 2, Height / 2 + 15) > 200); // the head now points down
        Assert.True(Brightest(quarterTurn, Width / 2 + 15, Height / 2 - 2) < 200);
    }

    [Fact]
    public void Hidden_DrawsNothing()
    {
        Wait(FileWithThumbnail(), 0.1f);

        RenderedFrame frame = Capture();

        frame.AssertPixel(RenderedFrame.Backdrop, 5, 5);
        frame.AssertPixel(RenderedFrame.Backdrop, Width / 2 + 15, Height / 2);
    }

    // At 150 % a thumbnail is 96 pixels a side; blurred as if it were 64, its rows would run into one another and a
    // half white, half black picture would come out striped.
    [Fact]
    public void AtALargerScale_TheThumbnailIsBlurredAtTheSizeItWasDecodedAt()
    {
        using var cache = new ThumbnailCache(_gpu.Graphics, InterfaceScale.FromDpi(144));
        using var placeholder = new LoadingPlaceholder(_gpu.Graphics, cache);
        string path = WithThumbnail(
            _images.Save("halves.png", 64, 64, (x, _) => x < 32 ? Color.White : Color.Black, ImageFormat.Png), cache);
        for (float waited = 0; waited < 1f; waited += Frame) placeholder.Update(Frame, path);

        RenderedFrame frame = _gpu.Capture(() => placeholder.Render(Width, Height, 0));

        frame.AssertPixel(Color.FromArgb(255, 179, 179, 179), 40, 100, 3); // white under the shade
        frame.AssertPixel(Color.FromArgb(255, 179, 179, 179), 40, 400, 3);
        frame.AssertPixel(Color.FromArgb(255, 0, 0, 0), 600, 100, 3);
        frame.AssertPixel(Color.FromArgb(255, 0, 0, 0), 600, 400, 3);
        _gpu.Graphics.WaitForGpu();
    }
}
