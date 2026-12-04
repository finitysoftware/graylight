using System.Drawing.Imaging;
using System.Drawing;
using Graylight.Application.Navigation;
using Graylight.Application.Ports;
using Graylight.Application.Viewing;
using Graylight.Desktop.Overlay;
using Graylight.Desktop.Rendering;
using Graylight.Infrastructure.Decoding;
using Graylight.Infrastructure.Files;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Rendering;

// The whole picture the viewer presents, read back from the back buffer.
[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class SceneTests : IDisposable
{
    const int Width = GpuFixture.Width;
    const int Height = GpuFixture.Height;

    static readonly Color Teal = Color.FromArgb(255, 0, 128, 128);
    static readonly Color Nothing = Color.FromArgb(0, 0, 0, 0);
    static readonly Color OverlayOverTeal = Color.FromArgb(255, 11, 30, 30); // Edge shade, 0.05 at 85 %, over the teal.

    readonly GpuFixture _gpu;
    readonly TestImages _images = new();
    readonly ImageNavigator _nav = new(new ImageFolder());
    Scene? _scene;

    public SceneTests(GpuFixture gpu) => _gpu = gpu;

    public void Dispose()
    {
        _gpu.Graphics.ClearTransparent = false;
        _gpu.Graphics.WaitForGpu();
        _scene?.Dispose();
        _images.Dispose();
    }

    // A scene showing the first of `count` solid teal images of the given size, with every thumbnail uploaded.
    Scene Open(int imageWidth, int imageHeight, int count = 3)
    {
        string[] paths = Enumerable.Range(0, count)
            .Select(i => _images.SaveSolid($"image{i}.png", imageWidth, imageHeight, Teal, ImageFormat.Png)).ToArray();
        _nav.ScanFolder(paths[0]);

        var scene = _scene = new Scene(_gpu.Graphics, _nav, Width, Height, InterfaceScale.One);
        scene.Image.LoadImageAsync(paths[0]);
        Assert.True(SpinWait.SpinUntil(scene.PollImage, TimeSpan.FromSeconds(20)));
        Advance(scene, frames: 60);
        return scene;
    }

    // Runs frames with the cursor away from both overlays. Right after opening, both are still up on their own.
    void Advance(Scene scene, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            scene.PollImage();
            scene.Update(0.016f, 300, 200, cursorAvailable: true);
            _gpu.Frame(() => scene.Draw(nowSeconds: 0, inSizeMove: false));
        }
    }

    // Runs frames until the decodes behind them are done, however long they take on a busy machine. A strip held up
    // still asks for no frames, so this does not wait for its hold to run out.
    void Settle(Scene scene)
        => Assert.True(SpinWait.SpinUntil(() =>
        {
            Advance(scene, frames: 1);
            return !scene.NeedsFrame(nowSeconds: 0);
        }, TimeSpan.FromSeconds(20)));

    RenderedFrame Capture(Scene scene, int width = Width, bool inSizeMove = false)
        => _gpu.Capture(width, Height, () => scene.Draw(nowSeconds: 0, inSizeMove));

    // What the measure reads from each of the next forty frames, long enough for a fade to settle.
    T[] EachFrame<T>(Scene scene, Func<RenderedFrame, T> measure)
        => [.. Enumerable.Range(0, 40).Select(_ =>
        {
            Advance(scene, frames: 1);
            return measure(Capture(scene));
        })];

    // Fails at the first value lower than the one before it.
    static void AssertNeverFalls(IEnumerable<int> values)
    {
        int[] all = [.. values];
        for (int frame = 1; frame < all.Length; frame++)
            Assert.True(all[frame] >= all[frame - 1], $"Frame {frame}: {all[frame]} after {all[frame - 1]}");
    }

    string Broken(string name) => _images.WriteBytes(name, [1, 2, 3, 4]);

    // Whether the frame holds the light pixels of text anywhere in the given rows.
    static bool HasText(RenderedFrame frame, int top, int bottom)
    {
        for (int y = top; y < bottom; y++)
            for (int x = 0; x < Width; x++)
                if (frame.At(x, y).R > 180) return true;
        return false;
    }

    // How bright the words in a rectangle are: the red of every pixel lighter than the grey of a panel, summed.
    static int TextBrightness(RenderedFrame frame, int left, int top, int right, int bottom)
    {
        int sum = 0;
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
                if (frame.At(x, y).R is var red and > 40) sum += red;
        return sum;
    }

    // Premultiplied, a panel's dark grey has only a dozen 8-bit steps from nothing to full. Over the translucent
    // backdrop, the whole panel going up a step at once while the desktop behind it slowly dims shows as flicker, as the
    // edge shade's bands once did. Dithered, its pixels mix two neighbouring values, so a step spreads over them.
    static void AssertDithered(RenderedFrame frame, int left, int top, int width, int height)
    {
        int[] reds = Reds(frame, left, top, width, height);
        Assert.Equal(2, reds.Length);
        Assert.Equal(reds[0] + 1, reds[1]);
    }

    // The reds a rectangle holds, each once, lowest first.
    static int[] Reds(RenderedFrame frame, int left, int top, int width, int height)
        => [.. (from y in Enumerable.Range(top, height) from x in Enumerable.Range(left, width)
                select (int)frame.At(x, y).R).Distinct().Order()];

    // The copy notice's and the info panel's fill is grey wherever it stands; the backdrop and the strip's shade around
    // it are black.
    static bool IsPanel(Color pixel) => pixel.R is >= 10 and <= 16;

    static bool SamePixels(RenderedFrame first, RenderedFrame second)
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (first.At(x, y) != second.At(x, y)) return false;
        return true;
    }

    // Shows the copy notice and runs frames until it is up, too few for its hold to run out.
    RenderedFrame CopyNoticeFor(Scene scene, string path)
    {
        scene.CopyNotice.Show(path);
        Advance(scene, frames: 40);
        return Capture(scene);
    }

    [Fact]
    public void Draw_LaysTheStripAndTheTopBarOverTheImage()
    {
        Scene scene = Open(Width * 2, Height * 2); // fills the view

        RenderedFrame frame = Capture(scene);

        frame.AssertPixel(Teal, Width / 2, Height / 2, 0);
        frame.AssertPixel(OverlayOverTeal, 10, 1, 2);                                 // top bar
        frame.AssertPixel(OverlayOverTeal, 10, Height - 2, 2);                        // strip
        frame.AssertPixel(Teal, Width / 2, Height - scene.Strip.StripHeight / 2, 0); // the current thumbnail
        frame.AssertPixel(Teal, 10, Height / 2, 0);                                   // the image between the two
    }

    [Fact]
    public void Draw_OnceTheOverlaysHaveHidden_ShowsOnlyTheImage()
    {
        Scene scene = Open(Width * 2, Height * 2);
        Advance(scene, frames: 240); // past the time both stay up after launch

        RenderedFrame frame = Capture(scene);

        frame.AssertPixel(Teal, 10, 10, 0);
        frame.AssertPixel(Teal, 10, Height - 5, 0);
        Assert.False(scene.NeedsFrame(nowSeconds: 0));
    }

    // As during the launch entrance and the frozen resize: the window appears to occupy only the view's rectangle.
    [Fact]
    public void Draw_IntoPartOfATransparentFrame_PutsTheBackdropUnderTheViewOnly()
    {
        Scene scene = Open(8, 4);
        Advance(scene, frames: 240);

        _gpu.Graphics.ClearTransparent = true;
        scene.SetView(100, 50, 400, 300);
        scene.Update(0.016f, 300, 200, cursorAvailable: false);
        RenderedFrame frame = Capture(scene);

        frame.AssertPixel(Nothing, 50, 150);                      // left of the view
        frame.AssertPixel(Nothing, 300, 360);                     // below it
        frame.AssertPixel(RenderedFrame.Backdrop, 110, 150);      // inside the view, beside the image
        frame.AssertPixel(Teal, 300, 200, 0);                     // the image, centered in the view
        frame.AssertPixel(RenderedFrame.Backdrop, 295, 200);
    }

    // A window that hangs over the edge of its monitor when it is maximized: the scene begins outside the window
    // that covers the monitor, and is drawn where it is, cut off at the edge.
    [Fact]
    public void Draw_IntoAViewThatBeginsOutsideTheFrame_DrawsThePartInsideWhereItIs()
    {
        Scene scene = Open(8, 4);
        Advance(scene, frames: 240);

        _gpu.Graphics.ClearTransparent = true;
        scene.SetView(-100, -50, 400, 300);
        scene.Update(0.016f, 300, 200, cursorAvailable: false);
        RenderedFrame frame = Capture(scene);

        frame.AssertPixel(Teal, 100, 100, 0);                     // the image, centered in the view
        frame.AssertPixel(RenderedFrame.Backdrop, 90, 100);
        frame.AssertPixel(RenderedFrame.Backdrop, 10, 10);        // inside the view, at the frame's corner
        frame.AssertPixel(Nothing, 350, 100);                     // right of the view
        frame.AssertPixel(Nothing, 100, 270);                     // below it
    }

    [Fact]
    public void Draw_DuringTheSystemsSizeLoop_ContinuesTheImageBeyondTheWindow()
    {
        const int bufferWidth = 1000; // wider than the 640 px view
        Scene scene = Open(2000, 2000);
        scene.Image.SetOneToOne();    // the image now reaches far past every edge of the view
        Advance(scene, frames: 240);

        RenderedFrame resting = Capture(scene, bufferWidth);
        RenderedFrame sizing = Capture(scene, bufferWidth, inSizeMove: true);

        resting.AssertPixel(RenderedFrame.Backdrop, 800, Height / 2);
        sizing.AssertPixel(Teal, 800, Height / 2, 0);
        sizing.AssertPixel(Teal, Width / 2, Height / 2, 0);
    }

    // While the next picture is on its way the placeholder takes the place of the one shown, beyond the window too.
    [Fact]
    public void Draw_DuringTheSystemsSizeLoop_FadesTheImageBeyondTheWindowWithThePlaceholder()
    {
        const int bufferWidth = 1000;
        Scene scene = Open(2000, 2000);
        scene.Image.SetOneToOne();
        Advance(scene, frames: 240);

        _nav.MoveTo(1);
        scene.ShowCurrentImage();
        for (int i = 0; i < 120; i++) // the placeholder fades in, and the picture that arrives is never picked up
        {
            scene.Update(0.016f, 300, 200, cursorAvailable: true);
            _gpu.Frame(() => scene.Draw(nowSeconds: 0, inSizeMove: false));
        }
        RenderedFrame sizing = Capture(scene, bufferWidth, inSizeMove: true);

        sizing.AssertPixel(RenderedFrame.Backdrop, 800, Height / 2);
    }

    [Fact]
    public void SetView_ToASizeTheImageFitsIn_ShowsItPixelForPixel()
    {
        Scene scene = Open(1000, 300); // wider than the view, so scaled down
        Assert.False(scene.Image.IsOneToOne);

        scene.SetView(0, 0, 1200, Height);

        Assert.True(scene.Image.IsOneToOne);
    }

    [Fact]
    public void SetView_MovedWithoutChangingSize_KeepsTheZoom()
    {
        Scene scene = Open(1000, 300);
        scene.Image.SetOneToOne(); // chosen by the user, and not what fitting would pick

        scene.SetView(100, 50, Width, Height);

        Assert.True(scene.Image.IsOneToOne);
    }

    [Fact]
    public void FirstImage_ThatDoesNotDecode_IsReplacedByAMessageInTheMiddleOfTheView()
    {
        string broken = Broken("broken.png");
        _nav.ScanFolder(broken);
        var scene = _scene = new Scene(_gpu.Graphics, _nav, Width, Height, InterfaceScale.One);

        scene.Image.LoadImageAsync(broken);
        Assert.True(SpinWait.SpinUntil(scene.PollImage, TimeSpan.FromSeconds(20)));
        Advance(scene, frames: 240); // past the time the overlays stay up

        RenderedFrame frame = Capture(scene);

        Assert.True(HasText(frame, Height / 2 - 50, Height / 2 + 50));
        Assert.False(HasText(frame, 0, Height / 2 - 50));
        Assert.False(HasText(frame, Height / 2 + 50, Height));
        frame.AssertPixel(RenderedFrame.Backdrop, 10, Height / 2);
    }

    // The name is the lower of the two lines; the longer one reaches further out from the middle.
    [Fact]
    public void Message_NamesTheFileThatDidNotDecode()
    {
        Broken("image8.png");
        Broken("image9 with a much longer name.png");
        Scene scene = Open(8, 4);

        RenderedFrame Failed(int index)
        {
            _nav.MoveTo(index);
            scene.ShowCurrentImage();
            Assert.True(SpinWait.SpinUntil(scene.PollImage, TimeSpan.FromSeconds(20)));
            Advance(scene, frames: 240);
            return Capture(scene);
        }

        static int NameLeft(RenderedFrame frame)
            => Enumerable.Range(0, Width).First(x => Enumerable.Range(Height / 2 + 10, 30).Any(y => frame.At(x, y).R > 80));

        Assert.True(NameLeft(Failed(4)) < NameLeft(Failed(3)) - 40);
    }

    [Fact]
    public void NavigatingToAFileThatDoesNotDecode_ShowsTheMessageUntilAnImageArrives()
    {
        Broken("image9.png"); // sorts after the three images
        Scene scene = Open(Width * 2, Height * 2);

        _nav.MoveTo(3);
        scene.ShowCurrentImage();
        Assert.True(SpinWait.SpinUntil(scene.PollImage, TimeSpan.FromSeconds(20)));
        Advance(scene, frames: 240);
        RenderedFrame failed = Capture(scene);

        _nav.MoveTo(0);
        scene.ShowCurrentImage();
        Assert.True(SpinWait.SpinUntil(scene.PollImage, TimeSpan.FromSeconds(20)));
        Advance(scene, frames: 240);
        RenderedFrame shown = Capture(scene);

        Assert.True(HasText(failed, Height / 2 - 50, Height / 2 + 50));
        failed.AssertPixel(RenderedFrame.Backdrop, 10, Height / 2); // the image it replaced is gone
        Assert.False(HasText(shown, 0, Height));
        shown.AssertPixel(Teal, Width / 2, Height / 2, 0);
    }

    // Frames in which the load that is on its way is not picked up, as while its decode is still running.
    void AdvanceWithoutTheLoadArriving(Scene scene, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            scene.Update(0.016f, 300, 200, cursorAvailable: true);
            _gpu.Frame(() => scene.Draw(nowSeconds: 0, inSizeMove: false));
        }
    }

    static readonly Color DimmedTeal = Color.FromArgb(255, 0, 90, 90); // Teal under the placeholder's shade, 30 % darker.

    [Fact]
    public void LoadThatTakesLong_PutsTheBlurredThumbnailInPlaceOfTheOldImageUntilTheNewOneArrives()
    {
        Scene scene = Open(Width * 2, Height * 2);
        _nav.MoveTo(1);
        scene.ShowCurrentImage();

        AdvanceWithoutTheLoadArriving(scene, frames: 60); // about a second
        RenderedFrame waiting = Capture(scene);
        Assert.True(scene.NeedsFrame(nowSeconds: 0));

        Assert.True(SpinWait.SpinUntil(scene.PollImage, TimeSpan.FromSeconds(20)));
        Advance(scene, frames: 240);
        RenderedFrame arrived = Capture(scene);

        waiting.AssertPixel(DimmedTeal, 10, Height / 2, 2);
        arrived.AssertPixel(Teal, 10, Height / 2, 0);
    }

    [Fact]
    public void LoadThatArrivesQuickly_LeavesTheOldImageUpUntilThen()
    {
        Scene scene = Open(Width * 2, Height * 2);
        _nav.MoveTo(1);
        scene.ShowCurrentImage();

        AdvanceWithoutTheLoadArriving(scene, frames: 8); // an eighth of a second

        Capture(scene).AssertPixel(Teal, 10, Height / 2, 0);
    }

    [Fact]
    public void ShowCurrentImage_LoadsTheNavigatorsImageAndBringsTheStripBackUp()
    {
        Scene scene = Open(Width * 2, Height * 2);
        Advance(scene, frames: 240);
        Assert.False(scene.Strip.IsVisible);

        _nav.MoveTo(1);
        scene.ShowCurrentImage();

        Assert.True(SpinWait.SpinUntil(scene.PollImage, TimeSpan.FromSeconds(20)));
        Advance(scene, frames: 30);
        Assert.True(scene.Strip.IsVisible);
        Assert.Equal(1, scene.Strip.HitTest(Width / 2, Height - 5, Height, _nav.Count)); // now in the middle
    }

    // The window has come onto a monitor that Windows scales to 150 %. The new strip stands on the current picture at
    // once instead of scrolling there from its first cell, and is centred on it with its thumbnail now 96 px.
    [Fact]
    public void SetScale_MakesTheOverlaysAgainAtTheNewSize()
    {
        Scene scene = Open(40, 40);

        scene.SetScale(InterfaceScale.FromDpi(144));
        scene.Update(0.016f, 300, 200, cursorAvailable: true);
        Assert.True(scene.Strip.IsSettled);
        Advance(scene, frames: 60);

        Assert.Equal(51, scene.TopBar.BarHeight);
        Assert.Equal(144, scene.Strip.StripHeight);
        RenderedFrame frame = Capture(scene);
        frame.AssertPixel(Teal, Width / 2, Height - 144 / 2, 0);
        frame.AssertPixel(Teal, Width / 2 + 47, Height - 144 / 2, 0);
        frame.AssertPixel(Teal, Width / 2, Height - 119, 0);
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void SetScale_ToTheScaleItHas_LeavesTheOverlaysAsTheyAre()
    {
        Scene scene = Open(40, 40);
        TopBar bar = scene.TopBar;
        ThumbnailStrip strip = scene.Strip;

        scene.SetScale(InterfaceScale.One);

        Assert.Same(bar, scene.TopBar);
        Assert.Same(strip, scene.Strip);
    }

    // The mouse is away from the bar for five seconds, three times as long as the bar stays up on its own.
    [Fact]
    public void OpenMenu_IsDrawnOverTheScene_AndKeepsTheBarUp()
    {
        Scene scene = Open(40, 40);

        scene.Menu.Open();
        Advance(scene, frames: 300);

        Assert.True(scene.TopBar.IsVisible);
        Capture(scene).AssertPixel(Color.FromArgb(248, 12, 12, 12), 190, 150, 2);
    }

    // Beside the commands' names, below the first.
    [Fact]
    public void OpenMenu_Fill_IsDithered()
    {
        Scene scene = Open(40, 40);
        scene.Menu.Open();
        Advance(scene, frames: 40);

        AssertDithered(Capture(scene), 150, 140, 20, 20);
    }

    [Fact]
    public void ClosedMenu_LetsTheBarLeaveAgain()
    {
        Scene scene = Open(40, 40);
        scene.Menu.Open();
        Advance(scene, frames: 300);

        scene.Menu.Close();
        Advance(scene, frames: 300);

        Assert.False(scene.TopBar.IsVisible);
        Capture(scene).AssertPixel(RenderedFrame.Backdrop, 190, 150);
    }

    [Fact]
    public void SetScale_MakesTheMenuAgainAtTheNewSize()
    {
        Scene scene = Open(40, 40);

        scene.SetScale(InterfaceScale.FromDpi(144));
        scene.Menu.Open();

        Assert.Equal(Menu.Command.Open, scene.Menu.HitTest(299, 60));
    }

    // Its bottom edge is 24 px above the window's.
    [Fact]
    public void CopyNotice_WhileTheStripIsHidden_StandsJustAboveTheBottom()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);

        RenderedFrame frame = CopyNoticeFor(scene, @"C:\Pictures\picture.png");

        Assert.True(IsPanel(frame.At(Width / 2, Height - 27)));
        Assert.False(IsPanel(frame.At(Width / 2, Height - 24)));
    }

    // Between the notice's top edge, at 420 px, and its words.
    [Fact]
    public void CopyNotice_Fill_IsDithered()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);

        AssertDithered(CopyNoticeFor(scene, @"C:\Pictures\picture.png"), 300, 422, 40, 5);
    }

    // Its rim lies around its fill, as the info panel's does, so none of the rim shows through: the same grey.
    [Fact]
    public void CopyNotice_Fill_IsTheInfoPanelsGrey()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);
        RenderedFrame notice = CopyNoticeFor(scene, @"C:\Pictures\picture.png");

        Assert.Equal(Reds(Capture(SceneWithTheInfoOpen()), 480, 290, 20, 20), Reds(notice, 300, 422, 40, 5));
    }

    // As the info panel's: it rises by whole pixels, so its words never stand between two and shimmer.
    [Fact]
    public void CopyNotice_Rising_GrowsSteadilyBrighter()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);
        scene.CopyNotice.Show(@"C:\Pictures\picture.png");

        AssertNeverFalls(EachFrame(scene, frame => TextBrightness(frame, 200, 410, 440, 470)));
    }

    // Right after opening the strip is still up, and the notice stands as far above it as it would above the bottom.
    [Fact]
    public void CopyNotice_WhileTheStripIsUp_StandsJustAboveTheStrip()
    {
        Scene scene = Open(40, 40);

        RenderedFrame frame = CopyNoticeFor(scene, @"C:\Pictures\picture.png");

        int stripTop = Height - scene.Strip.StripHeight;
        Assert.True(scene.Strip.IsVisible);
        Assert.True(IsPanel(frame.At(Width / 2, stripTop - 27)));
        Assert.False(IsPanel(frame.At(Width / 2, stripTop - 24)));
        Assert.False(IsPanel(frame.At(Width / 2, Height - 27)));
    }

    // Only the start of a long name fits; the cut falls before the extension, which stays.
    [Fact]
    public void CopyNotice_ForALongName_CutsItInTheMiddleAndKeepsItsExtension()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);
        string start = @"C:\Pictures\" + new string('a', 200), end = new string('b', 20);

        RenderedFrame first = CopyNoticeFor(scene, start + "1" + end + ".png");
        RenderedFrame otherMiddle = CopyNoticeFor(scene, start + "2" + end + ".png");
        RenderedFrame otherExtension = CopyNoticeFor(scene, start + "2" + end + ".jpg");

        Assert.True(IsPanel(first.At(Width / 2, Height - 27)));
        Assert.False(IsPanel(first.At(10, Height - 27))); // narrower than the window
        Assert.True(SamePixels(first, otherMiddle));
        Assert.False(SamePixels(otherMiddle, otherExtension));
    }

    [Fact]
    public void CopyNotice_ForANameWithoutAnExtension_IsDrawnAsForAnyOther()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);

        RenderedFrame frame = CopyNoticeFor(scene, @"C:\Pictures\picture");

        Assert.True(IsPanel(frame.At(Width / 2, Height - 27)));
        _gpu.AssertDeviceHealthy();
    }

    // Whatever follows the last dot counts as the extension, here far wider than the room for the whole name.
    [Fact]
    public void CopyNotice_ForAnExtensionWiderThanTheRoomForTheName_IsStillDrawnNarrowerThanTheWindow()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);

        RenderedFrame frame = CopyNoticeFor(scene, @"C:\Pictures\Holiday." + new string('b', 200));

        Assert.True(IsPanel(frame.At(Width / 2, Height - 27)));
        Assert.False(IsPanel(frame.At(10, Height - 27)));
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void ShowingTheCopyNotice_AsksForFramesWhileItFadesIn()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240); // past the time the strip stays up after launch
        Settle(scene);

        scene.CopyNotice.Show(@"C:\Pictures\picture.png");
        Advance(scene, frames: 1);
        Assert.True(scene.NeedsFrame(0));

        Advance(scene, frames: 40);
        Assert.False(scene.NeedsFrame(0));
    }

    static readonly PictureDetails SomeDetails = new() { FileSize = 1, Modified = new DateTime(2026, 8, 14) };

    // The info panel slid in, once the strip and the bar shown at launch have gone.
    Scene SceneWithTheInfoOpen()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);
        scene.Info.Show(@"C:\Pictures\picture.png", SomeDetails);
        Advance(scene, frames: 40);
        return scene;
    }

    // The card stands 8 px in from the right, the bottom and the bar's 34 px: 232 to 631 across, 42 to 471 down. Its
    // rim is a pixel of faint white, and its corners are rounded.
    [Fact]
    public void InfoPanel_IsACardInsetFromTheEdges()
    {
        Scene scene = SceneWithTheInfoOpen();

        RenderedFrame frame = Capture(scene);
        Assert.True(IsPanel(frame.At(490, 360)));
        frame.AssertPixel(Color.FromArgb(173, 20, 20, 20), 232, 360, 2);
        frame.AssertPixel(Color.FromArgb(173, 20, 20, 20), 631, 360, 2);
        frame.AssertPixel(Color.FromArgb(173, 20, 20, 20), 490, 471, 2);
        frame.AssertPixel(RenderedFrame.Backdrop, 231, 360);
        frame.AssertPixel(RenderedFrame.Backdrop, 632, 360);
        frame.AssertPixel(RenderedFrame.Backdrop, 490, 472);
        frame.AssertPixel(RenderedFrame.Backdrop, 490, 41);
        frame.AssertPixel(RenderedFrame.Backdrop, 232, 42); // the corner cut away
        frame.AssertPixel(frame.At(490, 360), 235, 45); // inside the corner, where the rim keeps its width
    }

    // The icon stands 16 px into the card's foot, which is 64 px tall: 248 to 279 across, 424 to 455 down. Low on its
    // right lies the blue of the larger mountain; its top right corner is clear, so the card shows through.
    [Fact]
    public void InfoPanel_ShowsTheViewersOwnIconInItsFoot()
    {
        Scene scene = SceneWithTheInfoOpen();

        RenderedFrame frame = Capture(scene);
        frame.AssertPixel(Color.FromArgb(255, 5, 131, 248), 269, 443, 8);
        Assert.True(IsPanel(frame.At(278, 426)));
    }

    // Right after opening the strip is still up, and the card ends as far above it as it would above the bottom.
    [Fact]
    public void InfoPanel_WhileTheStripIsUp_EndsAboveIt()
    {
        Scene scene = Open(40, 40);

        scene.Info.Show(@"C:\Pictures\picture.png", SomeDetails);
        Advance(scene, frames: 40);

        RenderedFrame frame = Capture(scene);
        int stripTop = Height - scene.Strip.StripHeight;
        Assert.True(scene.Strip.IsVisible);
        Assert.True(IsPanel(frame.At(490, stripTop - 12)));
        Assert.False(IsPanel(frame.At(490, stripTop - 4)));
    }

    // The card's foot hangs from its bottom, which follows the sinking strip down. On whole pixels its words are the same
    // pixels in every frame, but for their soft edges, which the dithered fill beneath sets a level apart, a few dozen in
    // all; between two pixels they would shimmer, by thousands. Only the card is read, down to just above its bottom, so
    // the strip's thumbnails below it do not count.
    [Fact]
    public void InfoPanel_WhileTheStripSinks_KeepsItsFootCrisp()
    {
        Scene scene = SceneWithTheInfoOpen();
        for (int i = 0; i < 30; i++) scene.Update(0.016f, 100, 465, cursorAvailable: true); // in the band, beside the card
        Assert.True(scene.Strip.IsVisible);

        int[] foot = EachFrame(scene, frame => TextBrightness(frame, 232, 300, 632,
                                                               (int)(Height - 12 - scene.Strip.FadedHeight)));
        Assert.False(scene.Strip.IsVisible);
        Assert.InRange(foot.Max() - foot.Min(), 0, 100);
    }

    // The card's foot reaches into the band that brings the strip up. Rising there, the strip would lift the foot, and
    // the link under the cursor with it. Beside the card the band works as before.
    [Fact]
    public void TheStrip_WithTheCursorOnTheInfoPanel_StaysDown()
    {
        Scene scene = SceneWithTheInfoOpen();

        for (int i = 0; i < 30; i++) scene.Update(0.016f, 490, 465, cursorAvailable: true);
        Assert.False(scene.Strip.IsVisible);

        for (int i = 0; i < 30; i++) scene.Update(0.016f, 100, 465, cursorAvailable: true);
        Assert.True(scene.Strip.IsVisible);
    }

    // Between two pixels a word is drawn smeared across both, dimmer than on one; were the card to slide by fractions,
    // its words would flicker brighter and darker until it settled. The file's name stands from 82 px down.
    [Fact]
    public void InfoPanel_SlidingIn_GrowsSteadilyBrighter()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);
        scene.Info.Show(@"C:\Pictures\picture.png", SomeDetails);

        AssertNeverFalls(EachFrame(scene, frame => TextBrightness(frame, 232, 82, 632, 104)));
    }

    // Laid over a rim beneath it, each pixel of the fill would be rounded to 8 bits twice, and as both faded its dark
    // grey would hop a level up and down: over a whole card, a flicker.
    [Fact]
    public void InfoPanel_FadingIn_FillsInWithoutFlicker()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);
        scene.Info.Show(@"C:\Pictures\picture.png", SomeDetails);

        Color[] fill = EachFrame(scene, frame => frame.At(490, 300));
        AssertNeverFalls(fill.Select(pixel => (int)pixel.R));
        AssertNeverFalls(fill.Select(pixel => (int)pixel.A));
    }

    [Fact]
    public void InfoPanel_Fill_IsDithered() => AssertDithered(Capture(SceneWithTheInfoOpen()), 480, 290, 20, 20);

    [Fact]
    public void OpeningTheInfoPanel_AsksForFramesWhileItSlidesIn()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);
        Settle(scene);

        scene.Info.Show(@"C:\Pictures\picture.png", SomeDetails);
        Advance(scene, frames: 1);
        Assert.True(scene.NeedsFrame(0));

        Advance(scene, frames: 40);
        Assert.False(scene.NeedsFrame(0));
    }

    // Once the notice is up the loop idles, and only polling lets its hold run out.
    [Fact]
    public void PollOverlays_ReportsWhenTheCopyNoticeMustFadeOut()
    {
        Scene scene = Open(40, 40);
        Advance(scene, frames: 240);
        CopyNoticeFor(scene, @"C:\Pictures\picture.png");

        Assert.False(scene.PollOverlays(1f, 300, 200, cursorAvailable: true));
        Assert.True(scene.PollOverlays(1f, 300, 200, cursorAvailable: true));
    }

    // While the loop idles the cursor is only polled, and there too the strip stays down under the card.
    [Fact]
    public void PollOverlays_WithTheCursorOnTheInfoPanel_LeavesTheStripDown()
    {
        Scene scene = SceneWithTheInfoOpen();

        Assert.False(scene.PollOverlays(0.016f, 490, 465, cursorAvailable: true));
        Assert.True(scene.PollOverlays(0.016f, 100, 465, cursorAvailable: true));
    }

    // The mouse rests on the bar, which is up and still; only the menu is fading.
    [Fact]
    public void OpeningTheMenu_AsksForFramesWhileItFadesIn()
    {
        Scene scene = Open(40, 40);
        void Frame()
        {
            scene.Update(0.016f, 300, 5, cursorAvailable: true);
            _gpu.Frame(() => scene.Draw(nowSeconds: 0, inSizeMove: false));
        }
        for (int i = 0; i < 300; i++) Frame();
        Assert.False(scene.NeedsFrame(0));

        scene.Menu.Open();
        Frame();
        Assert.True(scene.NeedsFrame(0));

        for (int i = 0; i < 120; i++) Frame();
        Assert.False(scene.NeedsFrame(0));
    }

    // A scene with no picture, as the viewer starts without a file, after a frame with the cursor at the given point.
    RenderedFrame Empty(Point cursor, bool cursorAvailable = true)
    {
        var scene = _scene ??= new Scene(_gpu.Graphics, _nav, Width, Height, InterfaceScale.One);
        scene.Update(0.016f, cursor.X, cursor.Y, cursorAvailable);
        return Capture(scene);
    }

    // The bounds of the pixels lighter than the dark around them, edges included, between the bands of the bar and
    // the strip, which are up on their own at first.
    static (int Left, int Top, int Right, int Bottom) Lit(RenderedFrame frame)
    {
        int left = Width, top = Height, right = -1, bottom = -1;
        for (int y = 80; y < Height - 120; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (frame.At(x, y).R < 40) continue;
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
        }
        return (left, top, right, bottom);
    }

    static int Brightest(RenderedFrame frame, (int Left, int Top, int Right, int Bottom) area)
    {
        int brightest = 0;
        for (int y = area.Top; y <= area.Bottom; y++)
            for (int x = area.Left; x <= area.Right; x++)
                brightest = Math.Max(brightest, frame.At(x, y).R);
        return brightest;
    }

    // The words are the only light in the window: one line, centred across it and standing on its middle.
    [Fact]
    public void Scene_WithoutAPicture_OffersToOpenOneInItsMiddle()
    {
        var (left, top, right, bottom) = Lit(Empty(cursor: new Point(100, 100)));

        Assert.InRange(left + right - (Width - 1), -4, 4);
        Assert.InRange(right - left, 80, 260);
        Assert.InRange(top, Height / 2 - 24, Height / 2);
        Assert.InRange(bottom, Height / 2, Height / 2 + 24);
    }

    [Fact]
    public void OpenImage_UnderTheCursor_IsLighter()
    {
        var words = Lit(Empty(cursor: new Point(100, 100)));
        int resting = Brightest(Empty(cursor: new Point(100, 100)), words);

        int hovered = Brightest(Empty(cursor: new Point(Width / 2, Height / 2)), words);

        Assert.InRange(hovered - resting, 30, 110);
    }

    // Outside the window, or over another window in front of it.
    [Fact]
    public void OpenImage_UnderACursorNotOverTheWindow_StaysAsItIs()
    {
        var words = Lit(Empty(cursor: new Point(100, 100)));
        int resting = Brightest(Empty(cursor: new Point(100, 100)), words);

        int unavailable = Brightest(Empty(cursor: new Point(Width / 2, Height / 2), cursorAvailable: false), words);

        Assert.Equal(resting, unavailable);
    }

    // The teal has no red, which the words would bring.
    [Fact]
    public void Scene_WithAPicture_OffersNothingOverIt()
    {
        Scene scene = Open(Width * 2, Height * 2);

        scene.Update(0.016f, Width / 2, Height / 2, cursorAvailable: true);
        RenderedFrame frame = Capture(scene);

        Assert.True(Brightest(frame, (Width / 2 - 150, Height / 2 - 40, Width / 2 + 150, Height / 2 + 40)) < 8);
    }

    // Lists the folder as the viewer does; a picture sent to the bin only leaves the list, so no test file reaches the
    // Recycle Bin.
    sealed class KeptFolder : IImageFolder
    {
        readonly ImageFolder _folder = new();
        public IEnumerable<string> ListImages(string directory) => _folder.ListImages(directory);
        public bool Recycle(string path) => true;
    }

    // A scene showing the first of the given teal pictures, laid out and settled, whose navigator only lists them.
    Scene OpenKept(ImageNavigator nav, params string[] names)
    {
        string[] paths = [.. names.Select(name => _images.SaveSolid(name, 200, 100, Teal, ImageFormat.Png))];
        nav.ScanFolder(paths[0]);
        var scene = _scene = new Scene(_gpu.Graphics, nav, Width, Height, InterfaceScale.One);
        scene.Image.LoadImageAsync(nav.CurrentFile);
        Settle(scene);
        return scene;
    }

    static int TealPixels(RenderedFrame frame)
    {
        int teal = 0;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (frame.At(x, y) is { A: >= 250, R: <= 4, G: >= 124 and <= 132, B: >= 124 and <= 132 }) teal++;
        return teal;
    }

    // The last picture gone, the window is as it starts without a file: no picture, no message, only the words.
    [Fact]
    public void DeletingTheLastPicture_LeavesTheWindowEmptyWithItsWords()
    {
        var nav = new ImageNavigator(new KeptFolder());
        Scene scene = OpenKept(nav, "only.png");
        Assert.True(TealPixels(Capture(scene)) > 0);

        nav.RecycleCurrent();
        scene.ShowCurrentImage();
        Settle(scene);

        RenderedFrame frame = Capture(scene);
        Assert.Equal(0, TealPixels(frame));
        Assert.Null(scene.Image.FailedPath);
        Assert.Null(scene.Image.LoadingPath);
        Assert.InRange(Lit(frame).Right, Width / 2, Width);
    }

    // The picture after the deleted one is still decoding when it goes as well; finished, it must not appear.
    [Fact]
    public void DeletingTheLastPictureWhileItLoads_NeverShowsIt()
    {
        var nav = new ImageNavigator(new KeptFolder());
        Scene scene = OpenKept(nav, "a.png", "b.png");

        nav.RecycleCurrent();
        scene.ShowCurrentImage();
        nav.RecycleCurrent();
        scene.ShowCurrentImage();
        Settle(scene);

        Assert.Equal(0, TealPixels(Capture(scene)));
    }

    // A file that cannot be opened goes like any other, and its message with it.
    [Fact]
    public void DeletingTheLastFile_WhenItCouldNotBeOpened_TakesItsMessageAway()
    {
        var nav = new ImageNavigator(new KeptFolder());
        nav.ScanFolder(Broken("broken.png"));
        var scene = _scene = new Scene(_gpu.Graphics, nav, Width, Height, InterfaceScale.One);
        scene.Image.LoadImageAsync(nav.CurrentFile);
        Settle(scene);
        Assert.NotNull(scene.Image.FailedPath);

        nav.RecycleCurrent();
        scene.ShowCurrentImage();

        Assert.Null(scene.Image.FailedPath);
    }
}
