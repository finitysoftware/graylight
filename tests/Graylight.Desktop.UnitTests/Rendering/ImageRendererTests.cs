using System.Drawing;
using System.Drawing.Imaging;
using Graylight.Desktop.Rendering;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Rendering;

[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class ImageRendererTests : IDisposable
{
    const int ViewWidth = GpuFixture.Width;
    const int ViewHeight = GpuFixture.Height;

    readonly GpuFixture _gpu;
    readonly TestImages _images = new();
    readonly ImageRenderer _renderer;

    public ImageRendererTests(GpuFixture gpu)
    {
        _gpu = gpu;
        _renderer = new ImageRenderer(gpu.Graphics);
    }

    // Background decodes still in flight have to land before the renderer is torn down.
    public void Dispose()
    {
        SpinWait.SpinUntil(() => { DrainFrame(); return !_renderer.IsBusy; },
                           TimeSpan.FromSeconds(20));
        _gpu.Graphics.WaitForGpu();
        _renderer.Dispose();
        _images.Dispose();
    }

    string Small(string name = "small.png")
        => _images.SaveSolid(name, 8, 4, Color.Teal, ImageFormat.Png);

    string Large(string name = "large.png")
        => _images.SaveSolid(name, ViewWidth * 2, ViewHeight * 2, Color.Teal, ImageFormat.Png);

    string Animated()
        => _images.WriteBytes("animated.webp", Convert.FromBase64String(WebpSamples.Animated));

    string Broken() => _images.WriteBytes("broken.png", [1, 2, 3, 4]);

    // 2 × 2: red for 50 ms, then blue for 70 ms, the same timing as the animated WebP.
    string AnimatedGif() => _images.WriteBytes("animated.gif", new GifBuilder(2, 2)
        .Frame(0, 0, 2, 2, [GifBuilder.Red, GifBuilder.Red, GifBuilder.Red, GifBuilder.Red], delay: 5)
        .Frame(0, 0, 2, 2, [GifBuilder.Blue, GifBuilder.Blue, GifBuilder.Blue, GifBuilder.Blue], delay: 7)
        .Build());

    // One frame in the application's render order, at the given clock time.
    void Frame(double now = 0)
    {
        _renderer.Update(0.016f, ViewWidth, ViewHeight);
        _gpu.Frame(() =>
        {
            _renderer.FlushPendingUpload();
            _renderer.TickAnimation(now);
            _renderer.Render(ViewWidth, ViewHeight);
        });
    }

    void DrainFrame()
    {
        _renderer.PollDecodedImage();
        Frame();
    }

    void WaitForImage()
        => Assert.True(SpinWait.SpinUntil(_renderer.PollDecodedImage, TimeSpan.FromSeconds(20)));

    // Loads a file and shows it, the way navigation does.
    void Show(string path, double now = 0)
    {
        _renderer.LoadImageAsync(path);
        WaitForImage();
        _renderer.FitOrOneToOneInstant(ViewWidth, ViewHeight);
        Frame(now);
    }

    void RunUntilIdle()
        => Assert.True(SpinWait.SpinUntil(() => { Frame(); return !_renderer.IsBusy; },
                                          TimeSpan.FromSeconds(20)));

    // The renderer reports busy only once a background decode has finished and its upload waits for a frame, so that
    // is the moment to wait for; the tests also watch IsBusy to tell whether a prefetch was decoded at all.
    void PrefetchIntoCache(string path)
    {
        _renderer.Prefetch(path);
        Assert.True(SpinWait.SpinUntil(() => _renderer.IsBusy, TimeSpan.FromSeconds(20)));
        RunUntilIdle();
    }

    // Four times the view in each direction, with columns that repeat white, black, black, white. Fitted to the view,
    // every pixel covers one whole repeat, and its centre lies between the two black columns.
    string FineStripes()
    {
        uint[] columns = [0xFFFFFFFF, 0xFF000000, 0xFF000000, 0xFFFFFFFF];
        int width = ViewWidth * 4, height = ViewHeight * 4;
        uint[] pixels = new uint[width * height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = columns[i % width % 4];
        return _images.WriteBytes("stripes.png", ApngBuilder.Still(width, height, pixels));
    }

    RenderedFrame Captured()
    {
        _renderer.Update(0.016f, ViewWidth, ViewHeight);
        return _gpu.Capture(() =>
        {
            _renderer.FlushPendingUpload();
            _renderer.Render(ViewWidth, ViewHeight);
        });
    }

    [Fact]
    public void Render_PictureScaledDownToFit_ShowsTheAverageOfTheDetailItCannotShow()
    {
        Show(FineStripes());

        RenderedFrame frame = Captured();

        frame.AssertPixel(Color.FromArgb(255, 128, 128, 128), 10, 10, tolerance: 2);
        frame.AssertPixel(Color.FromArgb(255, 128, 128, 128), ViewWidth / 2, ViewHeight / 2, tolerance: 2);
        _gpu.AssertDeviceHealthy();
    }

    // A neighbour decoded ahead of time goes through another door onto the GPU than the picture that was asked for.
    [Fact]
    public void Render_PrefetchedPictureScaledDownToFit_ShowsTheAverageToo()
    {
        string path = FineStripes();
        PrefetchIntoCache(path);

        Show(path);

        Captured().AssertPixel(Color.FromArgb(255, 128, 128, 128), ViewWidth / 2, ViewHeight / 2, tolerance: 2);
    }

    [Fact]
    public void LoadImageAsync_DecodesInTheBackgroundAndShowsTheImage()
    {
        Assert.False(_renderer.HasImage);

        _renderer.LoadImageAsync(Small());
        Assert.True(_renderer.IsBusy);
        WaitForImage();
        Frame();

        Assert.True(_renderer.HasImage);
        Assert.False(_renderer.IsBusy);
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void LoadingPath_NamesTheFileOnItsWayUntilItsLoadHasFinished()
    {
        Assert.Null(_renderer.LoadingPath);
        string path = Small();

        _renderer.LoadImageAsync(path);
        Assert.Equal(path, _renderer.LoadingPath);

        WaitForImage();
        Assert.Null(_renderer.LoadingPath);
    }

    [Fact]
    public void LoadingPath_IsClearedByALoadThatFails()
    {
        _renderer.LoadImageAsync(Broken());

        WaitForImage();

        Assert.Null(_renderer.LoadingPath);
    }

    [Fact]
    public void LoadImageAsync_UndecodableFile_ResolvesWithoutAnImageAndNamesTheFile()
    {
        string broken = Broken();

        _renderer.LoadImageAsync(broken);
        WaitForImage();

        Assert.False(_renderer.HasImage);
        Assert.Equal(broken, _renderer.FailedPath);
    }

    [Fact]
    public void LoadImageAsync_ImageAfterAnUndecodableFile_ClearsTheFailure()
    {
        Show(Broken());

        Show(Small());

        Assert.True(_renderer.HasImage);
        Assert.Null(_renderer.FailedPath);
    }

    [Fact]
    public void LoadImageAsync_UndecodableFileAfterAnImage_LeavesNoImage()
    {
        Show(Small());

        Show(Broken());

        Assert.False(_renderer.HasImage);
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void LoadImageAsync_NewerRequest_SupersedesTheOlderOne()
    {
        _renderer.LoadImageAsync(Large());
        _renderer.LoadImageAsync(Small());

        WaitForImage();
        RunUntilIdle();
        _renderer.FitOrOneToOneInstant(ViewWidth, ViewHeight);

        Assert.False(_renderer.PollDecodedImage()); // the large image never arrives
        Assert.True(_renderer.IsOneToOne);          // the small one is what is shown
    }

    [Fact]
    public void Render_BeforeAnyImage_DrawsNothing()
    {
        Frame();
        _gpu.Frame(() => _renderer.Render(ViewWidth, ViewHeight));

        Assert.False(_renderer.HasImage);
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void FitOrOneToOne_ImageSmallerThanTheView_IsShownAtOneToOne()
    {
        Show(Small());

        Assert.True(_renderer.IsOneToOne);
        Assert.True(_renderer.IsViewSettled);
    }

    [Fact]
    public void FitOrOneToOne_ImageLargerThanTheView_IsScaledDownWithAnAnimation()
    {
        _renderer.LoadImageAsync(Large());
        WaitForImage();

        _renderer.FitOrOneToOne(ViewWidth, ViewHeight);

        Assert.False(_renderer.IsOneToOne);
        Assert.False(_renderer.IsViewSettled);
        for (int i = 0; i < 200; i++) Frame();
        Assert.True(_renderer.IsViewSettled);
    }

    [Fact]
    public void ViewControls_WithoutAnImage_FitDoesNothing()
    {
        _renderer.FitToWindow(ViewWidth, ViewHeight);
        _renderer.FitOrOneToOne(ViewWidth, ViewHeight);

        Assert.True(_renderer.IsOneToOne);
    }

    [Fact]
    public void ViewControls_ZoomPanAndFit_ChangeTheView()
    {
        Show(Large());
        Assert.False(_renderer.IsOneToOne);

        _renderer.SetOneToOne();
        Assert.True(_renderer.IsOneToOne);

        _renderer.FitToWindow(ViewWidth, ViewHeight);
        Assert.False(_renderer.IsOneToOne);

        _renderer.SetOneToOne();
        _renderer.ZoomIn();
        Assert.False(_renderer.IsOneToOne);

        _renderer.SetOneToOne();
        _renderer.ZoomOut();
        Assert.False(_renderer.IsOneToOne);

        _renderer.SetOneToOne();
        _renderer.ZoomAt(120, 10, 10, ViewWidth, ViewHeight);
        Assert.False(_renderer.IsOneToOne);

        _renderer.Pan(5, 5);
        Frame();
        _gpu.Frame(() => _renderer.Render(_gpu.Graphics.BufferWidth, _gpu.Graphics.BufferHeight));
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void Prefetch_ThenLoad_ServesTheImageWithoutDecodingAgain()
    {
        string neighbour = Small("neighbour.png");
        Show(Small("current.png"));

        PrefetchIntoCache(neighbour);
        _renderer.Prefetch(neighbour); // already cached: ignored
        Assert.False(_renderer.IsBusy);

        _renderer.LoadImageAsync(neighbour);

        Assert.True(_renderer.PollDecodedImage()); // ready at once: no decode was started
        Frame();
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void NavigatingAway_KeepsThePreviousImageReadyForGoingBack()
    {
        string first = Small("first.png");
        Show(first);
        Show(Small("second.png"));

        _renderer.LoadImageAsync(first);

        Assert.True(_renderer.PollDecodedImage());
        Frame();
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void Load_OfAnImageStillBeingPrefetched_IsDeliveredByThatPrefetch()
    {
        string path = Large();

        _renderer.Prefetch(path);
        _renderer.LoadImageAsync(path);

        Assert.True(SpinWait.SpinUntil(
            () => { Frame(); return _renderer.PollDecodedImage(); }, TimeSpan.FromSeconds(20)));
        Frame();
        Assert.True(_renderer.HasImage);
    }

    [Fact]
    public void Prefetch_UndecodableFile_IsDroppedAndALoadOfItStillResolves()
    {
        string broken = Broken();

        _renderer.Prefetch(broken);
        RunUntilIdle();
        _renderer.LoadImageAsync(broken);

        WaitForImage();
        Assert.Equal(broken, _renderer.FailedPath);
    }

    [Fact]
    public void Load_OfAnUndecodableFileStillBeingPrefetched_ResolvesAsFailed()
    {
        string broken = Broken();

        _renderer.Prefetch(broken);
        _renderer.LoadImageAsync(broken);

        WaitForImage();
        Assert.Equal(broken, _renderer.FailedPath);
    }

    // The first 30 bytes of an animated WebP announce an animation and hold nothing to decode.
    [Fact]
    public void Load_OfAnUndecodableAnimationStillBeingPrefetched_ResolvesAsFailed()
    {
        byte[] header = Convert.FromBase64String(WebpSamples.Animated)[..30];
        string broken = _images.WriteBytes("cut.webp", header);

        _renderer.Prefetch(broken);
        _renderer.LoadImageAsync(broken);

        WaitForImage();
        Assert.Equal(broken, _renderer.FailedPath);
    }

    [Fact]
    public void Prefetch_MoreImagesThanTheCacheHolds_EvictsTheOldest()
    {
        Show(Small("current.png"));
        string[] neighbours = Enumerable.Range(0, 6).Select(i => Small($"n{i}.png")).ToArray();

        foreach (string path in neighbours) PrefetchIntoCache(path);

        _renderer.LoadImageAsync(neighbours[^1]);
        Assert.True(_renderer.PollDecodedImage()); // the newest is still cached
        Frame();
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void Load_OfAnImageWaitingForItsUpload_IsDeliveredFromTheUploadQueue()
    {
        string path = Small();
        _renderer.Prefetch(path);
        Assert.True(SpinWait.SpinUntil(() => _renderer.IsBusy, TimeSpan.FromSeconds(20)));

        _renderer.LoadImageAsync(path); // decoded already, not yet uploaded
        Assert.False(_renderer.PollDecodedImage());
        Frame();

        Assert.True(_renderer.PollDecodedImage());
        Frame();
        Assert.True(_renderer.HasImage);
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void Prefetch_MoreImagesThanTheUploadBacklogHolds_LeavesEveryImageLoadable()
    {
        string[] paths = Enumerable.Range(0, 8).Select(i => Small($"burst{i}.png")).ToArray();

        foreach (string path in paths) _renderer.Prefetch(path); // no frames in between
        Assert.True(SpinWait.SpinUntil(() => _renderer.IsBusy, TimeSpan.FromSeconds(20)));
        Thread.Sleep(300); // time for the remaining decodes to run into the full backlog
        RunUntilIdle();

        foreach (string path in paths)
        {
            _renderer.LoadImageAsync(path);
            Assert.True(SpinWait.SpinUntil(
                () => { Frame(); return _renderer.PollDecodedImage(); }, TimeSpan.FromSeconds(20)));
            Frame();
        }
        _gpu.AssertDeviceHealthy();
    }

    // Every step asks for the picture being left, as a neighbour of the new one. It is on screen and goes into the
    // cache when it leaves; decoded again, it would take a prefetch's place for a texture that is thrown away.
    [Fact]
    public void Prefetch_OfThePictureOnScreen_DecodesNothing()
    {
        string shown = Small();
        Show(shown);

        _renderer.Prefetch(shown);

        Assert.False(SpinWait.SpinUntil(() => _renderer.IsBusy, TimeSpan.FromMilliseconds(300)));
    }

    // Makes the requests while no pool thread is free, so none of their work starts before all are made: the pool
    // runs work in queue order, and these waiting items take every thread and stand ahead of anything queued later.
    static void WithThePoolHeldBack(Action requests)
    {
        const int Waiting = 256;
        using var release = new ManualResetEventSlim();
        using var finished = new CountdownEvent(Waiting);
        for (int i = 0; i < Waiting; i++)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                release.Wait();
                finished.Signal();
            });
        }

        try
        {
            requests();
        }
        finally
        {
            release.Set();
            finished.Wait();
        }
    }

    // Two pictures shown one after the other, which leaves the first in the cache: loading it again starts no
    // decode, and still makes it the picture the view is on.
    string ShowThenLeave()
    {
        string left = Small("left.png");
        Show(left);
        Show(Small("current.png"));
        return left;
    }

    [Fact]
    public void Prefetch_OfAFileThatIsNoNeighbourAnyMoreWhenItsTurnComes_IsNotDecoded()
    {
        string elsewhere = ShowThenLeave(), neighbour = Small("neighbour.png");

        WithThePoolHeldBack(() =>
        {
            _renderer.Prefetch(neighbour);
            _renderer.LoadImageAsync(elsewhere); // the view moves on before the prefetch has had a thread
        });
        Assert.True(_renderer.PollDecodedImage());
        Frame();

        Assert.False(SpinWait.SpinUntil(() => _renderer.IsBusy, TimeSpan.FromMilliseconds(300)));
        _renderer.LoadImageAsync(neighbour);
        Assert.False(_renderer.PollDecodedImage()); // not cached, yet loadable like any other file
        WaitForImage();
        Assert.True(_renderer.HasImage);
    }

    // The picture moved to is shown while the prefetch still has no thread: the frame that shows it records any
    // waiting upload, so a prefetch that had finished by then would be gone before the test looked for it.
    [Fact]
    public void Prefetch_AskedForAgainByThePictureTheViewMovedTo_IsStillDecoded()
    {
        string elsewhere = ShowThenLeave(), neighbour = Small("neighbour.png");

        WithThePoolHeldBack(() =>
        {
            _renderer.Prefetch(neighbour);
            _renderer.LoadImageAsync(elsewhere);
            _renderer.Prefetch(neighbour); // a neighbour of the picture the view moved to as well

            Assert.True(_renderer.PollDecodedImage());
            Frame();
        });

        Assert.True(SpinWait.SpinUntil(() => _renderer.IsBusy, TimeSpan.FromSeconds(20)));
        RunUntilIdle();
        _renderer.LoadImageAsync(neighbour);
        Assert.True(_renderer.PollDecodedImage()); // ready at once: the prefetch was decoded
    }

    [Fact]
    public void Prefetch_OfTheFileTheViewMovedTo_IsDecodedAsThatLoadsAnswer()
    {
        string path = Small("neighbour.png");
        ShowThenLeave();

        WithThePoolHeldBack(() =>
        {
            _renderer.Prefetch(path);
            _renderer.LoadImageAsync(path); // promoted onto the prefetch, which has not had a thread yet
        });

        Assert.True(SpinWait.SpinUntil(
            () => { Frame(); return _renderer.PollDecodedImage(); }, TimeSpan.FromSeconds(20)));
        Assert.True(_renderer.HasImage);
    }

    // A camera file without a preview, whose demosaic takes about a third of a second.
    string SlowRaw(string name) => _images.WriteBytes(name, DngBuilder.Build(2400, 1800));

    // A demosaic that ran to its end would hold its place for a picture nobody will look at.
    [Fact]
    public void Prefetch_NobodyWantsAnyMoreWhileItIsDecoding_StopsPartWay()
    {
        string elsewhere = ShowThenLeave(), slow = SlowRaw("slow.dng");

        _renderer.Prefetch(slow);
        Thread.Sleep(60); // its demosaic is under way
        _renderer.LoadImageAsync(elsewhere); // the view moves on and does not ask for the file again
        Assert.True(_renderer.PollDecodedImage());
        Frame();

        Assert.False(SpinWait.SpinUntil(() => _renderer.IsBusy, TimeSpan.FromMilliseconds(1500)));
        _renderer.LoadImageAsync(slow);
        Assert.False(_renderer.PollDecodedImage()); // not cached, yet loadable like any other file
        WaitForImage();
        Assert.True(_renderer.HasImage);
    }

    // Two slow demosaics take both places, so the small file is not decoded at once; a load of it is answered once a
    // place comes free, and so are loads of the other two.
    [Fact]
    public void Prefetch_OfAThirdFileWhileTwoAreDecoding_WaitsForAPlace()
    {
        string first = SlowRaw("first.dng"), second = SlowRaw("second.dng"), third = Small("third.png");

        _renderer.Prefetch(first);
        _renderer.Prefetch(second);
        _renderer.Prefetch(third);

        Assert.False(SpinWait.SpinUntil(() => _renderer.IsBusy, TimeSpan.FromMilliseconds(100)));
        foreach (string path in new[] { third, first, second })
        {
            _renderer.LoadImageAsync(path);
            Assert.True(SpinWait.SpinUntil(
                () => { Frame(); return _renderer.PollDecodedImage(); }, TimeSpan.FromSeconds(20)));
            Assert.True(_renderer.HasImage);
        }
    }

    // A decode writes into GPU memory, so the renderer cannot be gone before the decode is.
    [Fact]
    public void Dispose_WhileALoadIsStillDecoding_WaitsForItToEnd()
    {
        var renderer = new ImageRenderer(_gpu.Graphics);
        renderer.LoadImageAsync(SlowRaw("slow.dng"));

        renderer.Dispose();

        Assert.False(renderer.IsBusy);
    }

    // Left running, the prefetch would end with an upload waiting for a frame that never comes.
    [Fact]
    public void Dispose_WhileAPrefetchIsStillDecoding_WaitsForItToEnd()
    {
        var renderer = new ImageRenderer(_gpu.Graphics);
        renderer.Prefetch(SlowRaw("slow.dng"));

        renderer.Dispose();

        Assert.False(SpinWait.SpinUntil(() => renderer.IsBusy, TimeSpan.FromMilliseconds(700)));
    }

    [Fact]
    public void Dispose_WithResultsThatWereNeverShown_ReleasesThem()
    {
        var renderer = new ImageRenderer(_gpu.Graphics);
        string first = Small("first.png");
        renderer.LoadImageAsync(first);
        Assert.True(SpinWait.SpinUntil(renderer.PollDecodedImage, TimeSpan.FromSeconds(20)));
        renderer.Prefetch(Small("second.png"));
        Assert.True(SpinWait.SpinUntil(() => renderer.IsBusy, TimeSpan.FromSeconds(20)));
        renderer.LoadImageAsync(Animated());
        Thread.Sleep(300); // decoded and queued, never polled

        _gpu.Graphics.WaitForGpu();
        renderer.Dispose();

        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void AnimatedWebp_NextFrameBecomesDueWhenTheCurrentOneHasBeenShownForItsDuration()
    {
        Show(Animated(), now: 10.0); // frame 0 presented: the clock starts here

        Assert.False(_renderer.IsAnimationFrameDue(10.049));
        Assert.True(_renderer.IsAnimationFrameDue(10.051));

        Frame(10.051); // frame 1, which lasts 70 ms, is uploaded

        Assert.False(_renderer.IsAnimationFrameDue(10.119));
        Assert.True(_renderer.IsAnimationFrameDue(10.121));
        _gpu.AssertDeviceHealthy();
    }

    // The second cycle is timed from 10.120, when it was due, not from the late 10.125.
    [Fact]
    public void AnimatedWebp_AfterTheLastFrame_LoopsWithoutDrifting()
    {
        Show(Animated(), now: 10.0);
        Frame(10.051);

        Frame(10.125); // 5 ms late: wraps to frame 0 of the second cycle

        Assert.False(_renderer.IsAnimationFrameDue(10.169));
        Assert.True(_renderer.IsAnimationFrameDue(10.171));
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void AnimatedWebp_AfterALongStall_RestartsTheCycleFromNow()
    {
        Show(Animated(), now: 10.0);

        Frame(70.0); // a minute behind: far beyond what catching up is worth

        Assert.False(_renderer.IsAnimationFrameDue(70.049));
        Assert.True(_renderer.IsAnimationFrameDue(70.051));
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void AnimatedWebp_BeforeItsFirstTick_AsksForAFrameToStartTheClock()
    {
        _renderer.LoadImageAsync(Animated());
        WaitForImage();
        _renderer.Update(0.016f, ViewWidth, ViewHeight);
        _gpu.Frame(() =>
        {
            _renderer.FlushPendingUpload();
            _renderer.Render(ViewWidth, ViewHeight);
        });

        Assert.True(_renderer.IsAnimationFrameDue(0));
    }

    [Fact]
    public void AnimatedGif_PlaysLikeAnAnimatedWebp()
    {
        Show(AnimatedGif(), now: 10.0);

        Assert.False(_renderer.IsAnimationFrameDue(10.049));
        Assert.True(_renderer.IsAnimationFrameDue(10.051));

        Frame(10.051); // the second frame, which lasts 70 ms
        Assert.False(_renderer.IsAnimationFrameDue(10.119));
        Assert.True(_renderer.IsAnimationFrameDue(10.121));

        Frame(10.125); // wraps round to the first frame
        Assert.False(_renderer.IsAnimationFrameDue(10.169));
        Assert.True(_renderer.IsAnimationFrameDue(10.171));
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void AnimatedGif_Prefetched_StillPlaysWhenLoaded()
    {
        string animated = AnimatedGif();
        Show(Small(), now: 1.0);

        _renderer.Prefetch(animated);
        RunUntilIdle();
        Show(animated, now: 10.0);

        Assert.True(_renderer.IsAnimationFrameDue(10.051));
    }

    [Fact]
    public void StillImage_NeverHasAnAnimationFrameDue()
    {
        Show(Small(), now: 10.0);

        Assert.False(_renderer.IsAnimationFrameDue(1000.0));
    }

    [Fact]
    public void AnimatedWebp_NavigatingAway_StopsPlayback()
    {
        Show(Animated(), now: 10.0);

        Show(Small(), now: 10.01);

        Assert.False(_renderer.IsAnimationFrameDue(1000.0));
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void AnimatedWebp_GoingBackToIt_PlaysFromTheStartAgain()
    {
        string animated = Animated();
        Show(animated, now: 10.0);
        Frame(10.051);
        Show(Small(), now: 10.06);

        Show(animated, now: 20.0);

        Assert.False(_renderer.IsAnimationFrameDue(20.049));
        Assert.True(_renderer.IsAnimationFrameDue(20.051));
    }

    // A frame that does not decode ends playback on the last good one. The file is an animation all the same: going
    // back to it plays it again instead of showing that one frame.
    [Fact]
    public void AnimationThatStoppedOnADamagedFrame_GoingBackToIt_PlaysAgain()
    {
        string damaged = _images.WriteBytes("damaged.gif", new GifBuilder(2, 2)
            .Frame(0, 0, 2, 2, [GifBuilder.Red, GifBuilder.Red, GifBuilder.Red, GifBuilder.Red], delay: 5)
            .Frame(0, 0, 2, 2, [GifBuilder.Blue, GifBuilder.Blue, GifBuilder.Blue, GifBuilder.Blue], delay: 7,
                   damaged: true)
            .Build());
        Show(damaged, now: 10.0);
        Frame(10.051); // the damaged frame: playback ends
        Show(Small(), now: 10.06);

        Show(damaged, now: 20.0);

        Assert.True(_renderer.IsAnimationFrameDue(20.051));
    }

    [Fact]
    public void AnimatedWebp_Prefetched_StillPlaysWhenLoaded()
    {
        string animated = Animated();
        Show(Small(), now: 1.0);

        _renderer.Prefetch(animated);
        RunUntilIdle();
        Show(animated, now: 10.0);

        Assert.True(_renderer.IsAnimationFrameDue(10.051));
    }
}
