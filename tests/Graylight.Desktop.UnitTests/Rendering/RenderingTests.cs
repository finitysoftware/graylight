using System.Drawing.Imaging;
using System.Drawing;
using Graylight.Application.Navigation;
using Graylight.Application.Viewing;
using Graylight.Desktop.Overlay;
using Graylight.Desktop.Rendering;
using Graylight.Desktop.Thumbnails;
using Graylight.Infrastructure.Files;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Rendering;

// What actually lands in the back buffer: every test reads the presented pixels back.
[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class RenderingTests : IDisposable
{
    const int Width = GpuFixture.Width;
    const int Height = GpuFixture.Height;

    static readonly Color Teal = Color.FromArgb(255, 0, 128, 128);
    static readonly Color Gray = Color.FromArgb(255, 128, 128, 128);
    // What an overlay's shade leaves of the backdrop at a distance from the window edge it lies along. It is at its
    // darkest on the edge (0.05 at 85 % opacity) and eases out to nothing where its reach ends.
    static Color Shade(float distance, float reach, float opacity)
    {
        float t = 1f - distance / reach;
        float alpha = 0.85f * t * t * (3f - 2f * t) * opacity;
        int value = (int)MathF.Round(0.05f * 255f * alpha);
        return Color.FromArgb((int)MathF.Round(255f * alpha + 166f * (1f - alpha)), value, value, value);
    }

    const int BarHeight = 34, StripHeight = 96; // At 100 %; each overlay's shade reaches twice its height.

    static Color BarShade(int y, float opacity = 1f) => Shade(y + 0.5f, BarHeight * 2, opacity);
    static Color StripShade(int y, float opacity = 1f)
        => Shade(Height - y - 0.5f, StripHeight * 2, opacity);

    // A colour of the frame under white at one tenth, which is how a hovered button is lit.
    static Color Lit(Color under) => Color.FromArgb(
        (int)MathF.Round(under.A * 0.9f + 25.5f), (int)MathF.Round(under.R * 0.9f + 25.5f),
        (int)MathF.Round(under.G * 0.9f + 25.5f), (int)MathF.Round(under.B * 0.9f + 25.5f));
    static readonly Color CloseHover = Color.FromArgb(255, 232, 18, 36);
    static readonly Color Selection = Color.FromArgb(255, 0, 120, 212);

    readonly GpuFixture _gpu;
    readonly TestImages _images = new();
    readonly ImageRenderer _renderer;
    readonly ThumbnailCache _cache;

    public RenderingTests(GpuFixture gpu)
    {
        _gpu = gpu;
        _renderer = new ImageRenderer(gpu.Graphics);
        _cache = new ThumbnailCache(gpu.Graphics, InterfaceScale.One);
    }

    public void Dispose()
    {
        _gpu.Graphics.WaitForGpu();
        _cache.Dispose();
        _renderer.Dispose();
        _images.Dispose();
    }

    RenderedFrame Show(string path, int width = Width, int height = Height)
    {
        _renderer.LoadImageAsync(path);
        Assert.True(SpinWait.SpinUntil(_renderer.PollDecodedImage, TimeSpan.FromSeconds(20)));
        _renderer.FitOrOneToOneInstant(width, height);
        _renderer.Update(0.016f, width, height);
        return _gpu.Capture(width, height, () =>
        {
            _renderer.FlushPendingUpload();
            _renderer.Render(width, height);
        });
    }

    // A folder of solid gray thumbnails, all uploaded, with the given one current.
    ImageNavigator Folder(int count, int current) => Folder(count, current, _cache);

    ImageNavigator Folder(int count, int current, ThumbnailCache cache)
    {
        string[] paths = Enumerable.Range(0, count)
            .Select(i => _images.SaveSolid($"thumb{i:D3}.png", 8, 8, Gray, ImageFormat.Png)).ToArray();
        var nav = new ImageNavigator(new ImageFolder());
        nav.ScanFolder(paths[current]);

        Array.ForEach(paths, cache.Request);
        Assert.True(SpinWait.SpinUntil(() =>
        {
            _gpu.Frame(cache.ProcessUploads);
            return !cache.IsBusy;
        }, TimeSpan.FromSeconds(30)));
        return nav;
    }

    ThumbnailStrip VisibleStrip(ImageNavigator nav, int width)
    {
        var strip = new ThumbnailStrip(_gpu.Graphics, _cache, InterfaceScale.One);
        strip.SnapToIndex(nav.CurrentIndex, width);
        for (int i = 0; i < 120; i++) strip.Update(0.016f, width, Height, Height - 5, true, nav);
        return strip;
    }

    [Fact]
    public void EmptyFrame_IsTheTranslucentBackdrop()
    {
        RenderedFrame frame = _gpu.Capture(() => { });

        frame.AssertPixel(RenderedFrame.Backdrop, 0, 0);
        frame.AssertPixel(RenderedFrame.Backdrop, Width - 1, Height - 1);
    }

    [Fact]
    public void UndecodableFile_TakesThePreviousImageOffTheScreen()
    {
        Show(_images.SaveSolid("large.png", Width * 2, Height * 2, Teal, ImageFormat.Png));

        RenderedFrame frame = Show(_images.WriteBytes("broken.png", [1, 2, 3, 4]));

        frame.AssertPixel(RenderedFrame.Backdrop, Width / 2, Height / 2);
    }

    [Fact]
    public void Image_DrawnAtHalfOpacity_LetsTheBackdropThrough()
    {
        Show(_images.SaveSolid("large.png", Width * 2, Height * 2, Teal, ImageFormat.Png));

        RenderedFrame frame = _gpu.Capture(() => _renderer.Render(Width, Height, opacity: 0.5f));

        frame.AssertPixel(Color.FromArgb(210, 0, 64, 64), Width / 2, Height / 2, 2);
    }

    // Red top-left pixel, teal elsewhere: 8×4 centered in 640×480 starts at (316, 238).
    [Fact]
    public void ImageSmallerThanTheWindow_IsDrawnCenteredPixelForPixel()
    {
        string path = _images.Save("small.png", 8, 4,
            (x, y) => x == 0 && y == 0 ? Color.Red : Teal, ImageFormat.Png);

        RenderedFrame frame = Show(path);

        frame.AssertPixel(Color.Red, 316, 238, 0);
        frame.AssertPixel(Teal, 317, 238, 0);
        frame.AssertPixel(Teal, 323, 241, 0);
        frame.AssertPixel(RenderedFrame.Backdrop, 315, 238);
        frame.AssertPixel(RenderedFrame.Backdrop, 324, 241);
        frame.AssertPixel(RenderedFrame.Backdrop, 316, 237);
        frame.AssertPixel(RenderedFrame.Backdrop, 316, 242);
    }

    // An 8×4 picture with its top-left pixel red and its top-right one blue, so that a turn shows.
    string MarkedPicture(string name) => _images.Save(name, 8, 4,
        (x, y) => (x, y) switch { (0, 0) => Color.Red, (7, 0) => Color.Blue, _ => Teal }, ImageFormat.Png);

    // The frame after the picture on screen has been turned a quarter to the right this many times.
    RenderedFrame Turned(int quarters)
    {
        for (int i = 0; i < quarters; i++) _renderer.RotateRight(Width, Height);
        _renderer.Update(0.016f, Width, Height);
        return _gpu.Capture(() => _renderer.Render(Width, Height));
    }

    // Upright the picture starts at (316, 238). On its side it is 4×8 and starts at (318, 236).
    [Theory]
    [InlineData(1, 321, 236, 321, 243)] // the top is now the right side
    [InlineData(2, 323, 241, 316, 241)] // upside down
    [InlineData(3, 318, 243, 318, 236)] // the top is now the left side
    [InlineData(4, 316, 238, 323, 238)] // as it was
    public void PictureTurnedToTheRight_HasItsCornersAQuarterFurtherRoundEachTime(
        int quarters, int redX, int redY, int blueX, int blueY)
    {
        Show(MarkedPicture("marked.png"));

        RenderedFrame frame = Turned(quarters);

        frame.AssertPixel(Color.Red, redX, redY, 0);
        frame.AssertPixel(Color.Blue, blueX, blueY, 0);
    }

    [Fact]
    public void PictureTurnedAQuarter_IsDrawnPixelForPixelInItsNewShape()
    {
        Show(MarkedPicture("marked.png"));

        RenderedFrame frame = Turned(1);

        frame.AssertPixel(Teal, 318, 236, 0);
        frame.AssertPixel(Teal, 318, 243, 0);
        frame.AssertPixel(Teal, 321, 240, 0);
        frame.AssertPixel(RenderedFrame.Backdrop, 317, 240);
        frame.AssertPixel(RenderedFrame.Backdrop, 322, 240);
        frame.AssertPixel(RenderedFrame.Backdrop, 320, 235);
        frame.AssertPixel(RenderedFrame.Backdrop, 320, 244);
    }

    // 1280×480 lies fitted at 640×240. On its side it is 480×1280, which fits at 180×480: 230 to 409 across.
    [Fact]
    public void LargePictureTurnedAQuarter_IsFittedAgainForItsNewShape()
    {
        Show(_images.SaveSolid("wide.png", Width * 2, Height, Teal, ImageFormat.Png));

        RenderedFrame frame = Turned(1);

        frame.AssertPixel(Teal, 231, 1);
        frame.AssertPixel(Teal, 408, 478);
        frame.AssertPixel(RenderedFrame.Backdrop, 228, Height / 2);
        frame.AssertPixel(RenderedFrame.Backdrop, 411, Height / 2);
    }

    // The turn belongs to the picture that was turned, not to the viewer.
    [Fact]
    public void PictureShownAfterOneThatWasTurned_IsUpright()
    {
        Show(MarkedPicture("first.png"));
        Turned(1);

        RenderedFrame frame = Show(MarkedPicture("second.png"));

        frame.AssertPixel(Color.Red, 316, 238, 0);
        frame.AssertPixel(Color.Blue, 323, 238, 0);
    }

    // 1280×480 at half size is 640×240, leaving 120 px of backdrop above and below.
    [Fact]
    public void ImageLargerThanTheWindow_IsScaledToFitAndLetterboxed()
    {
        string path = _images.SaveSolid("wide.png", Width * 2, Height, Teal, ImageFormat.Png);

        RenderedFrame frame = Show(path);

        frame.AssertPixel(RenderedFrame.Backdrop, Width / 2, 118);
        frame.AssertPixel(Teal, 0, 121);
        frame.AssertPixel(Teal, Width - 1, 358);
        frame.AssertPixel(RenderedFrame.Backdrop, Width / 2, 361);
    }

    // Premultiplied white at alpha 128 over the backdrop: 128 + 166 × (1 − 128/255).
    [Fact]
    public void TranslucentImagePixels_LetTheDesktopShowThrough()
    {
        string path = _images.SaveSolid("glass.png", 8, 4, Color.FromArgb(128, 255, 255, 255), ImageFormat.Png);

        RenderedFrame frame = Show(path);

        frame.AssertPixel(Color.FromArgb(211, 128, 128, 128), 318, 239, 2);
    }

    // A top bar that has faded in, with the cursor resting at the given x inside it.
    TopBar VisibleBar(int cursorX, bool windowMaximized = false)
    {
        var bar = new TopBar(_gpu.Graphics, InterfaceScale.One) { WindowMaximized = windowMaximized };
        for (int i = 0; i < 120; i++) bar.Update(0.016f, Width, cursorX, 5, true);
        return bar;
    }

    // The lit pixels of a caption button's symbol: the 10 px square in the middle of the 46 px button, where
    // `fromRight` counts the buttons from the window's right edge.
    static List<(int X, int Y)> Symbol(RenderedFrame frame, int fromRight)
    {
        int left = Width - (fromRight + 1) * 46 + 18, top = (BarHeight - 10) / 2;
        var lit = new List<(int, int)>();
        for (int y = top; y < top + 10; y++)
            for (int x = left; x < left + 10; x++)
                if (frame.At(x, y).R > 100) lit.Add((x - left, y - top));
        return lit;
    }

    [Fact]
    public void VisibleTopBar_ShadesTheTopOfTheWindowAndHighlightsTheHoveredCloseButton()
    {
        TopBar bar = VisibleBar(cursorX: Width - 5);

        RenderedFrame frame = _gpu.Capture(() => bar.Render(Width, Height));

        frame.AssertPixel(Color.FromArgb(242, 11, 11, 11), 10, 0, 2); // darkest along the window's edge
        frame.AssertPixel(BarShade(10), 10, 10, 2);
        frame.AssertPixel(BarShade(BarHeight + 10), 10, BarHeight + 10, 2); // and on below the buttons
        frame.AssertPixel(RenderedFrame.Backdrop, 10, BarHeight * 2);
        frame.AssertPixel(CloseHover, Width - 40, 4);
        frame.AssertPixel(CloseHover, Width - 46, BarHeight - 1);
        frame.AssertPixel(BarShade(4), Width - 47, 4, 2); // the maximize button beside it is not lit
        frame.AssertPixel(Color.White, Width - 23, BarHeight / 2, 16); // where the strokes of the X cross
    }

    // A shade that ended at the foot of its overlay drew a line across the picture there. It fades out instead:
    // from one row of pixels to the next it never changes by more than a few steps.
    [Fact]
    public void OverlayShades_FadeOutWithoutAnEdge()
    {
        TopBar bar = VisibleBar(cursorX: 100);
        ImageNavigator nav = Folder(1, current: 0);
        ThumbnailStrip strip = VisibleStrip(nav, Width);

        RenderedFrame frame = _gpu.Capture(() =>
        {
            strip.Render(Width, Height, nav);
            bar.Render(Width, Height);
        });

        for (int y = 1; y < Height; y++)
            Assert.InRange(Math.Abs(frame.At(10, y).A - frame.At(10, y - 1).A), 0, 3);
        frame.AssertPixel(RenderedFrame.Backdrop, 10, Height / 2);
        frame.AssertPixel(Color.FromArgb(242, 11, 11, 11), 10, Height - 1, 2);
    }

    // In eight bits each step of the slow shade is a band a dozen rows high, which shows as lines over the backdrop.
    // Noise of at most one step breaks them up: a row is then a mix of two neighbouring values, not one.
    [Fact]
    public void OverlayShade_IsDitheredSoThatItsStepsDoNotShowAsBands()
    {
        ImageNavigator nav = Folder(1, current: 0);
        ThumbnailStrip strip = VisibleStrip(nav, Width);

        RenderedFrame frame = _gpu.Capture(() => strip.Render(Width, Height, nav));

        int rows = 0, mixedRows = 0;
        for (int y = Height - StripHeight * 2 + 20; y < Height - 5; y++)
        {
            List<int> row = Enumerable.Range(0, 200).Select(x => (int)frame.At(x, y).R).ToList(); // left of thumbnail
            Assert.InRange(row.Max() - row.Min(), 0, 1);
            rows++;
            if (row.Max() != row.Min()) mixedRows++;
        }
        Assert.True(mixedRows > rows / 2, $"only {mixedRows} of {rows} rows are dithered");
    }

    // Minimize is one line a pixel thick, as on Windows' own caption buttons. Maximize is an outline and close a cross:
    // both reach every side of the square, and only close fills its middle. Around each the button is plain shade.
    [Fact]
    public void VisibleTopBar_DrawsAThinSymbolInTheMiddleOfEachOfItsThreeButtons()
    {
        TopBar bar = VisibleBar(cursorX: 100);

        RenderedFrame frame = _gpu.Capture(() => bar.Render(Width, Height));

        List<(int X, int Y)> minimize = Symbol(frame, fromRight: 2);
        Assert.Single(minimize.Select(pixel => pixel.Y).Distinct());
        Assert.True(minimize.Count >= 8);
        List<(int X, int Y)> maximize = Symbol(frame, fromRight: 1), close = Symbol(frame, fromRight: 0);
        foreach (List<(int X, int Y)> symbol in new[] { maximize, close })
        {
            Assert.Equal((0, 9), (symbol.Min(pixel => pixel.X), symbol.Max(pixel => pixel.X)));
            Assert.Equal((0, 9), (symbol.Min(pixel => pixel.Y), symbol.Max(pixel => pixel.Y)));
        }
        Assert.DoesNotContain((5, 5), maximize);
        Assert.Contains((5, 5), close);
        for (int button = 0; button < 3; button++)
        {
            int left = Width - (button + 1) * 46;
            frame.AssertPixel(BarShade(17), left + 14, 17, 2);
            frame.AssertPixel(BarShade(17), left + 31, 17, 2);
            frame.AssertPixel(BarShade(8), left + 23, 8, 2);
            frame.AssertPixel(BarShade(25), left + 23, 25, 2);
        }
    }

    // The lit pixels of a symbol at the bar's left end: the 16 px square in the middle of the 46 px button, where
    // `fromLeft` counts the buttons from the window's left edge.
    static List<(int X, int Y)> LeftSymbol(RenderedFrame frame, int fromLeft)
    {
        int left = fromLeft * 46 + 15, top = (BarHeight - 16) / 2;
        var lit = new List<(int, int)>();
        for (int y = top; y < top + 16; y++)
            for (int x = left; x < left + 16; x++)
                if (frame.At(x, y).R > 100) lit.Add((x - left, y - top));
        return lit;
    }

    // The menu is three bars, each nearly as wide as the symbol; rotate is a turn that fills the square, with no row
    // of it a bar. Around each symbol the button is the plain shade.
    [Fact]
    public void VisibleTopBar_DrawsAMenuAndARotateSymbolAtItsLeftEnd()
    {
        TopBar bar = VisibleBar(cursorX: 300);

        RenderedFrame frame = _gpu.Capture(() => bar.Render(Width, Height));

        List<(int X, int Y)> menu = LeftSymbol(frame, fromLeft: 0);
        List<int> rows = menu.Select(pixel => pixel.Y).Distinct().Order().ToList();
        Assert.Equal(3, rows.Count(y => !rows.Contains(y - 1)));
        Assert.All(rows, y => Assert.True(menu.Count(pixel => pixel.Y == y) >= 12, $"row {y} of the menu is short"));
        List<(int X, int Y)> rotate = LeftSymbol(frame, fromLeft: 1);
        Assert.True(rotate.Max(pixel => pixel.X) - rotate.Min(pixel => pixel.X) >= 11);
        Assert.True(rotate.Max(pixel => pixel.Y) - rotate.Min(pixel => pixel.Y) >= 11);
        Assert.All(rotate.GroupBy(pixel => pixel.Y), row => Assert.True(row.Count() < 12));
        for (int button = 0; button < 2; button++)
        {
            int left = button * 46;
            frame.AssertPixel(BarShade(17), left + 10, 17, 2);
            frame.AssertPixel(BarShade(17), left + 35, 17, 2);
            frame.AssertPixel(BarShade(4), left + 23, 4, 2);
            frame.AssertPixel(BarShade(29), left + 23, 29, 2);
        }
    }

    // The bin is as tall as the square, with its lid, wider than anything below it, across its upper half. Around the
    // symbol the button is the plain shade.
    [Fact]
    public void VisibleTopBar_DrawsABinAfterRotate()
    {
        TopBar bar = VisibleBar(cursorX: 300);

        RenderedFrame frame = _gpu.Capture(() => bar.Render(Width, Height));

        List<(int X, int Y)> bin = LeftSymbol(frame, fromLeft: 2);
        Assert.True(bin.Max(pixel => pixel.Y) - bin.Min(pixel => pixel.Y) >= 11);
        var lid = bin.GroupBy(pixel => pixel.Y).MaxBy(row => row.Count())!;
        Assert.True(lid.Count() >= 10, $"the lid is {lid.Count()} wide");
        Assert.True(lid.Key < 8, $"the lid is in row {lid.Key}");
        Assert.NotEqual(LeftSymbol(frame, fromLeft: 1), bin);
        frame.AssertPixel(BarShade(17), 2 * 46 + 10, 17, 2);
        frame.AssertPixel(BarShade(17), 2 * 46 + 35, 17, 2);
        frame.AssertPixel(BarShade(31), 2 * 46 + 23, 31, 2);
    }

    // Share is an arrow out of a box: it fills the square and is neither of the symbols before it. Around it the
    // button is the plain shade, and nothing is drawn after it.
    [Fact]
    public void VisibleTopBar_DrawsAShareSymbolAfterTheBin()
    {
        TopBar bar = VisibleBar(cursorX: 300);

        RenderedFrame frame = _gpu.Capture(() => bar.Render(Width, Height));

        List<(int X, int Y)> share = LeftSymbol(frame, fromLeft: 3);
        Assert.True(share.Max(pixel => pixel.X) - share.Min(pixel => pixel.X) >= 11);
        Assert.True(share.Max(pixel => pixel.Y) - share.Min(pixel => pixel.Y) >= 11);
        Assert.NotEqual(LeftSymbol(frame, fromLeft: 1), share);
        Assert.NotEqual(LeftSymbol(frame, fromLeft: 2), share);
        frame.AssertPixel(BarShade(17), 3 * 46 + 10, 17, 2);
        frame.AssertPixel(BarShade(17), 3 * 46 + 35, 17, 2);
        frame.AssertPixel(BarShade(31), 3 * 46 + 23, 31, 2);
        Assert.Empty(LeftSymbol(frame, fromLeft: 4));
    }

    [Theory]
    [InlineData(0)] // the menu
    [InlineData(1)] // rotate right
    [InlineData(2)] // delete
    [InlineData(3)] // share
    public void HoveredButtonAtTheLeftEnd_IsLitFaintlyAndAlone(int fromLeft)
    {
        int left = fromLeft * 46;
        TopBar bar = VisibleBar(cursorX: left + 20);

        RenderedFrame frame = _gpu.Capture(() => bar.Render(Width, Height));

        frame.AssertPixel(Lit(BarShade(0)), left, 0, 2);
        frame.AssertPixel(Lit(BarShade(BarHeight - 1)), left + 45, BarHeight - 1, 2);
        frame.AssertPixel(BarShade(BarHeight), left + 20, BarHeight, 2); // the light ends with the button
        for (int place = 0; place < 5; place++) // nor the other places, nor the bar beyond them
            if (place != fromLeft) frame.AssertPixel(BarShade(4), place * 46 + 4, 4, 2);
    }

    [Fact]
    public void TopBarOfAMaximizedWindow_OffersToRestoreItInsteadOfMaximizing()
    {
        TopBar restored = VisibleBar(cursorX: 100), maximized = VisibleBar(cursorX: 100, windowMaximized: true);

        RenderedFrame offersMaximize = _gpu.Capture(() => restored.Render(Width, Height));
        RenderedFrame offersRestore = _gpu.Capture(() => maximized.Render(Width, Height));

        Assert.NotEqual(Symbol(offersMaximize, fromRight: 1), Symbol(offersRestore, fromRight: 1));
        Assert.NotEmpty(Symbol(offersRestore, fromRight: 1));
        Assert.Equal(Symbol(offersMaximize, fromRight: 0), Symbol(offersRestore, fromRight: 0));
        Assert.Equal(Symbol(offersMaximize, fromRight: 2), Symbol(offersRestore, fromRight: 2));
    }

    [Theory]
    [InlineData(1)] // maximize
    [InlineData(2)] // minimize
    public void HoveredMinimizeOrMaximizeButton_IsLitFaintlyAndAlone(int fromRight)
    {
        int left = Width - (fromRight + 1) * 46;
        TopBar bar = VisibleBar(cursorX: left + 20);

        RenderedFrame frame = _gpu.Capture(() => bar.Render(Width, Height));

        frame.AssertPixel(Lit(BarShade(0)), left, 0, 2);
        frame.AssertPixel(Lit(BarShade(BarHeight - 1)), left + 45, BarHeight - 1, 2);
        frame.AssertPixel(BarShade(BarHeight), left + 20, BarHeight, 2); // the light ends with the button
        frame.AssertPixel(BarShade(4), left - 1, 4, 2);
        frame.AssertPixel(BarShade(4), left + 46, 4, 2);
    }

    [Fact]
    public void VisibleStrip_DrawsEachThumbnailInItsCellAndFramesTheCurrentOne()
    {
        ImageNavigator nav = Folder(5, current: 2);
        ThumbnailStrip strip = VisibleStrip(nav, Width);

        RenderedFrame frame = _gpu.Capture(() => strip.Render(Width, Height, nav));

        int centerY = Height - StripHeight / 2;
        for (int cell = -2; cell <= 2; cell++)
            frame.AssertPixel(Gray, Width / 2 + cell * 74, centerY, 0);
        frame.AssertPixel(StripShade(centerY), Width / 2 + 3 * 74, centerY, 2);  // past the last thumbnail
        frame.AssertPixel(StripShade(centerY), Width / 2 + 37, centerY, 2);      // gap between two cells
        frame.AssertPixel(Selection, Width / 2 - 33, centerY, 0);                // frame of the current one
        int aboveTheThumbnails = Height - StripHeight - 20;
        frame.AssertPixel(StripShade(aboveTheThumbnails), Width / 2, aboveTheThumbnails, 2); // the shade reaches higher
        frame.AssertPixel(RenderedFrame.Backdrop, Width / 2, Height - StripHeight * 2 - 1);
    }

    const float HalfFade = 0.05776f; // One update this long takes an overlay's fade half way: ln 2 / 12 s.

    // The symbols fade with the bar: white at half opacity over it.
    [Fact]
    public void FadingTopBar_IsDrawnPartlyTransparent()
    {
        var bar = new TopBar(_gpu.Graphics, InterfaceScale.One);
        bar.Update(HalfFade, Width, 300, 200, true);

        RenderedFrame frame = _gpu.Capture(() => bar.Render(Width, Height));

        frame.AssertPixel(BarShade(10, opacity: 0.5f), 10, 10, 2);
        (int x, int y) = Symbol(frame, fromRight: 2)[4]; // inside the minimize line, away from its softer ends
        frame.AssertPixel(Color.FromArgb(227, 130, 130, 130), Width - 3 * 46 + 18 + x, 12 + y, 3);
    }

    [Fact]
    public void FadingStrip_FadesItsBandAndItsThumbnailsTogether()
    {
        ImageNavigator nav = Folder(5, current: 2);
        var strip = new ThumbnailStrip(_gpu.Graphics, _cache, InterfaceScale.One);
        strip.SnapToIndex(nav.CurrentIndex, Width);
        strip.Update(HalfFade, Width, Height, 200, true, nav);

        RenderedFrame frame = _gpu.Capture(() => strip.Render(Width, Height, nav));

        int centerY = Height - StripHeight / 2;
        frame.AssertPixel(StripShade(centerY, opacity: 0.5f), Width / 2 + 37, centerY, 2); // between two cells
        frame.AssertPixel(Color.FromArgb(227, 66, 66, 66), Width / 2 + 74, centerY, 2);    // a gray thumbnail over it
    }

    [Fact]
    public void VisibleStrip_OnAVeryWideWindow_DrawsEveryThumbnailOnScreen()
    {
        const int wide = 2560;
        ImageNavigator nav = Folder(60, current: 30);
        ThumbnailStrip strip = VisibleStrip(nav, wide);

        RenderedFrame frame = _gpu.Capture(wide, Height, () => strip.Render(wide, Height, nav));

        int centerY = Height - StripHeight / 2;
        for (int cell = -17; cell <= 17; cell++)
            frame.AssertPixel(Gray, wide / 2 + cell * 74, centerY, 0);
    }

    // The strip sees the cursor in its band and the bar sees it on the close button, so both become fully visible.
    [Fact]
    public void Overlays_VisibleStripAndTopBar_AreAcceptedByTheGpu()
    {
        ImageNavigator nav = Folder(5, current: 2);
        var strip = new ThumbnailStrip(_gpu.Graphics, _cache, InterfaceScale.One);
        var bar = new TopBar(_gpu.Graphics, InterfaceScale.One);

        for (int i = 0; i < 120; i++)
        {
            strip.Update(0.016f, Width, Height,
                         Height - 5, true, nav);
            bar.Update(0.016f, Width, Width - 5, 5, true);
        }

        _gpu.Frame(() =>
        {
            strip.Render(Width, Height, nav);
            bar.Render(Width, Height);
        });

        Assert.True(strip.IsVisible);
        Assert.True(bar.IsVisible);
        _gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void Overlays_HiddenStripAndTopBar_DrawNothing()
    {
        ImageNavigator nav = Folder(1, current: 0);
        var strip = new ThumbnailStrip(_gpu.Graphics, _cache, InterfaceScale.One);
        var bar = new TopBar(_gpu.Graphics, InterfaceScale.One);
        for (int i = 0; i < 300; i++)
        {
            strip.Update(0.016f, Width, Height, 200, true, nav);
            bar.Update(0.016f, Width, 300, 200, true);
        }

        _gpu.Frame(() =>
        {
            strip.Render(Width, Height, nav);
            strip.Render(Width, Height, new ImageNavigator(new ImageFolder()));
            bar.Render(Width, Height);
        });

        Assert.False(strip.IsVisible);
        Assert.False(bar.IsVisible);
        _gpu.AssertDeviceHealthy();
    }

    static readonly InterfaceScale HalfAgain = InterfaceScale.FromDpi(144); // What Windows sets at 150 %.

    // The bar is 51 rows and its shade twice that; the hovered button is lit over 69 by 51 pixels. Its symbol is drawn
    // for 24 pixels, not 16: the three bars are longer and reach further down.
    [Fact]
    public void TopBarAtOneAndAHalfTimesTheScale_IsDrawnHalfAgainAsLarge()
    {
        var bar = new TopBar(_gpu.Graphics, HalfAgain);
        for (int i = 0; i < 120; i++) bar.Update(0.016f, Width, 20, 5, true); // the mouse rests on the menu button

        RenderedFrame frame = _gpu.Capture(() => bar.Render(Width, Height));

        frame.AssertPixel(Lit(Shade(50.5f, 102, 1f)), 68, 50, 2);
        frame.AssertPixel(Shade(50.5f, 102, 1f), 69, 50, 2);
        frame.AssertPixel(Shade(51.5f, 102, 1f), 20, 51, 2);
        var symbol = new List<(int X, int Y)>();
        for (int y = 0; y < 51; y++)
            for (int x = 0; x < 69; x++)
                if (frame.At(x, y).R > 100) symbol.Add((x, y));
        Assert.True(symbol.Max(pixel => pixel.X) - symbol.Min(pixel => pixel.X) >= 17);
        Assert.True(symbol.Max(pixel => pixel.Y) >= 31);
        bar.Dispose();
    }

    // Thumbnails of 96 px in cells of 112, in a band of 144 rows; the current one is framed three pixels thick.
    [Fact]
    public void StripAtOneAndAHalfTimesTheScale_DrawsItsThumbnailsHalfAgainAsLarge()
    {
        using var cache = new ThumbnailCache(_gpu.Graphics, HalfAgain);
        ImageNavigator nav = Folder(5, current: 2, cache);
        var strip = new ThumbnailStrip(_gpu.Graphics, cache, HalfAgain);
        strip.SnapToIndex(nav.CurrentIndex, Width);
        for (int i = 0; i < 120; i++) strip.Update(0.016f, Width, Height, Height - 5, true, nav);

        RenderedFrame frame = _gpu.Capture(() => strip.Render(Width, Height, nav));

        int centerY = Height - 144 / 2;
        Color shade = Shade(Height - centerY - 0.5f, 288, 1f);
        for (int cell = -2; cell <= 2; cell++)
            frame.AssertPixel(Gray, Width / 2 + cell * 112, centerY, 0);
        frame.AssertPixel(Gray, Width / 2 + 47, centerY, 0);        // still the current thumbnail, 48 px to a side
        frame.AssertPixel(Gray, Width / 2, Height - 117, 0);        // and 96 px tall, from 120 rows above the edge
        frame.AssertPixel(shade, Width / 2 + 56, centerY, 2);       // the gap between two cells
        frame.AssertPixel(Selection, Width / 2 - 49, centerY, 0);
        frame.AssertPixel(Selection, Width / 2 - 51, centerY, 0);
        frame.AssertPixel(shade, Width / 2 - 52, centerY, 2);
        _gpu.Graphics.WaitForGpu();
    }

    static readonly Color MenuPanel = Color.FromArgb(248, 12, 12, 12); // Overlay gray, a little more solid than the shade.

    // An open menu that has faded in, with the mouse at the given place.
    Menu OpenMenu(InterfaceScale scale, int top, int cursorX = 400, int cursorY = 300)
    {
        var menu = new Menu(_gpu.Graphics, scale, top);
        menu.Open();
        for (int i = 0; i < 120; i++) menu.Update(0.016f, cursorX, cursorY, true);
        return menu;
    }

    // How many light pixels a rectangle of the frame holds: those of a symbol or of a name.
    static int Light(RenderedFrame frame, int left, int top, int width, int height)
    {
        int light = 0;
        for (int y = top; y < top + height; y++)
            for (int x = left; x < left + width; x++)
                if (frame.At(x, y).R > 100) light++;
        return light;
    }

    // Five commands of 34 rows under the bar, 200 px wide, each a symbol in a column as wide as a bar button and a
    // name after it. "Open folder" is the longest name, 13 pixels from the top of its l to the foot of its p; a name
    // begins 41 px in, a little before the column of symbols ends.
    [Fact]
    public void OpenMenu_DrawsAPanelOfCommandsUnderTheBar()
    {
        Menu menu = OpenMenu(InterfaceScale.One, top: BarHeight);

        RenderedFrame frame = _gpu.Capture(() => menu.Render(Width, Height));

        frame.AssertPixel(MenuPanel, 0, 34, 2);
        frame.AssertPixel(MenuPanel, 199, 60, 2);
        frame.AssertPixel(MenuPanel, 100, 211, 2);
        frame.AssertPixel(RenderedFrame.Backdrop, 200, 60);
        frame.AssertPixel(RenderedFrame.Backdrop, 100, 212);
        frame.AssertPixel(RenderedFrame.Backdrop, 100, 33);
        var names = new List<int>();
        for (int command = 0; command < 5; command++)
        {
            int top = 38 + command * 34;
            Assert.True(Light(frame, 0, top, 36, 34) > 10, $"command {command} has no symbol");
            names.Add(Light(frame, 41, top, 159, 34));
            Assert.True(names[command] > 30, $"command {command} has no name");
        }
        Assert.Equal(names.Max(), names[1]);
        Assert.True(names[0] < names[1]);
        Assert.InRange(LightRows(frame, 41, 72, 159, 34), 11, 13);
        Assert.Equal(41, FirstLightColumn(frame, 36, 38, 164, 34));
        menu.Dispose();
    }

    [Fact]
    public void CommandUnderTheMouse_IsLitFaintlyAndAlone()
    {
        Menu menu = OpenMenu(InterfaceScale.One, top: BarHeight, cursorX: 100, cursorY: 80); // on the second

        RenderedFrame frame = _gpu.Capture(() => menu.Render(Width, Height));

        frame.AssertPixel(Lit(MenuPanel), 0, 72, 2);
        frame.AssertPixel(Lit(MenuPanel), 199, 105, 2);
        frame.AssertPixel(MenuPanel, 199, 71, 2);
        frame.AssertPixel(MenuPanel, 199, 106, 2);
        menu.Dispose();
    }

    [Fact]
    public void ClosedMenu_FadesOutAndDrawsNothing()
    {
        Menu menu = OpenMenu(InterfaceScale.One, top: BarHeight);
        menu.Close();
        for (int i = 0; i < 120; i++) menu.Update(0.016f, 400, 300, true);

        RenderedFrame frame = _gpu.Capture(() => menu.Render(Width, Height));

        frame.AssertPixel(RenderedFrame.Backdrop, 100, 100);
        menu.Dispose();
    }

    // Under a bar of 51 rows: 300 px wide, commands of 51 rows with 6 rows of room above and below. The symbol is drawn
    // for 24 pixels in the middle of a column of 69, the name for 20 beginning 62 px in.
    [Fact]
    public void MenuAtOneAndAHalfTimesTheScale_IsDrawnHalfAgainAsLarge()
    {
        Menu menu = OpenMenu(HalfAgain, top: 51);

        RenderedFrame frame = _gpu.Capture(() => menu.Render(Width, Height));

        frame.AssertPixel(MenuPanel, 299, 60, 2);
        frame.AssertPixel(RenderedFrame.Backdrop, 300, 60);
        frame.AssertPixel(MenuPanel, 150, 317, 2);
        frame.AssertPixel(RenderedFrame.Backdrop, 150, 318);
        Assert.True(LightRows(frame, 0, 57, 50, 51) >= 19, "the symbol is not larger");
        Assert.True(LightRows(frame, 62, 57, 238, 51) >= 16, "the name is not larger");
        Assert.InRange(FirstLightColumn(frame, 50, 57, 250, 51), 62, 63);
        Assert.InRange(FirstLightColumn(frame, 0, 57, 50, 51), 21, 26);
        menu.Dispose();
    }

    // The first column of a rectangle of the frame that holds a light pixel, or -1: where what is drawn there begins.
    static int FirstLightColumn(RenderedFrame frame, int left, int top, int width, int height)
        => Enumerable.Range(left, width).Where(x => Light(frame, x, top, 1, height) > 0).DefaultIfEmpty(-1).First();

    // How many rows of a rectangle of the frame hold a light pixel: how tall what is drawn there is.
    static int LightRows(RenderedFrame frame, int left, int top, int width, int height)
        => Enumerable.Range(top, height).Count(y => Light(frame, left, y, width, 1) > 0);

    // The mouse is where the second command is, but outside the window or dragging the picture.
    [Fact]
    public void CommandUnderAMouseThatIsNotThere_IsNotLit()
    {
        var menu = new Menu(_gpu.Graphics, InterfaceScale.One, top: BarHeight);
        menu.Open();
        for (int i = 0; i < 120; i++) menu.Update(0.016f, 100, 80, cursorAvailable: false);

        RenderedFrame frame = _gpu.Capture(() => menu.Render(Width, Height));

        frame.AssertPixel(MenuPanel, 199, 80, 2);
        menu.Dispose();
    }

    [Fact]
    public void TopBarWhileItsMenuIsOpen_KeepsTheMenuButtonLit()
    {
        var bar = new TopBar(_gpu.Graphics, InterfaceScale.One) { MenuOpen = true };
        for (int i = 0; i < 120; i++) bar.Update(0.016f, Width, 300, 5, true); // over the bar, off the buttons

        RenderedFrame frame = _gpu.Capture(() => bar.Render(Width, Height));

        frame.AssertPixel(Lit(BarShade(0)), 0, 0, 2);
        frame.AssertPixel(Lit(BarShade(BarHeight - 1)), 45, BarHeight - 1, 2);
        frame.AssertPixel(BarShade(4), 46 + 4, 4, 2); // and the button beside it is not
        bar.Dispose();
    }
}
