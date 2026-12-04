using System.Drawing;
using System.Drawing.Imaging;
using Graylight.Application.Navigation;
using Graylight.Application.Viewing;
using Graylight.Desktop.Overlay;
using Graylight.Desktop.Rendering;
using Graylight.Infrastructure.Decoding;
using Graylight.Infrastructure.Files;
using Graylight.TestSupport;
using Xunit;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.UnitTests;

// What the mouse and the keyboard do, through a real scene: where the picture ends up is read back from the frame,
// and what is asked of the window is recorded.
[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class ViewerInputTests : IDisposable
{
    const int Width = GpuFixture.Width;
    const int Height = GpuFixture.Height;

    static readonly Color Teal = Color.FromArgb(255, 0, 128, 128);

    static readonly Point OnThePicture = new(320, 240); // Points of the 640 × 480 window.
    static readonly Point OnMenu = new(10, 10), OnRotateRight = new(56, 10), OnDelete = new(102, 10), OnShare = new(148, 10);
    static readonly Point OnClose = new(Width - 10, 10), OnMaximize = new(Width - 56, 10), OnMinimize = new(Width - 102, 10);
    static readonly Point OnSecondThumbnail = new(380, 450), BesideTheThumbnails = new(5, 450);
    static readonly Point OnOpenInTheMenu = new(100, 55), OnOpenFolderInTheMenu = new(100, 89), OnCopyInTheMenu = new(100, 123);
    static readonly Point OnPrintInTheMenu = new(100, 157), OnInfoInTheMenu = new(100, 191);
    static readonly Point OnTheWords = new(Width / 2, Height / 2), BesideTheWords = new(100, 300); // Click here to open image….
    static readonly Point InTheInfo = new(500, 300), BesideTheInfo = new(100, 240), OnTheInfosClose = new(Width - 28, 62);

    readonly GpuFixture _gpu;
    readonly TestImages _images = new();
    readonly ImageNavigator _nav = new(new ImageFolder());
    Scene? _scene;
    InterfaceScale _scale = InterfaceScale.One;

    int _changes, _closes, _maximizeToggles, _minimizes, _deletes, _shares, _opens, _folderShows, _copies, _prints, _infoShows;
    readonly List<int> _navigations = [];
    readonly List<bool> _dragChanges = [];
    readonly List<string> _openedLinks = [];

    public ViewerInputTests(GpuFixture gpu) => _gpu = gpu;

    public void Dispose()
    {
        _gpu.Graphics.WaitForGpu();
        _scene?.Dispose();
        _images.Dispose();
    }

    // The input of a scene that shows the first of three solid teal pictures of the given size.
    ViewerInput Open(int imageWidth, int imageHeight)
    {
        string[] paths = Enumerable.Range(0, 3)
            .Select(i => _images.SaveSolid($"image{i}.png", imageWidth, imageHeight, Teal, ImageFormat.Png)).ToArray();
        _nav.ScanFolder(paths[0]);

        var scene = _scene = new Scene(_gpu.Graphics, _nav, Width, Height, _scale);
        scene.Image.LoadImageAsync(paths[0]);
        Assert.True(SpinWait.SpinUntil(scene.PollImage, TimeSpan.FromSeconds(20)));
        Frames(cursor: OnThePicture);
        return Input();
    }

    // The input of a scene with no picture, as the viewer starts without a file.
    ViewerInput OpenNothing()
    {
        _scene = new Scene(_gpu.Graphics, _nav, Width, Height, _scale);
        Frames(cursor: BesideTheWords);
        return Input();
    }

    ViewerInput Input()
        => new(_scene!, _nav)
        {
            Changed = () => _changes++,
            NavigateTo = _navigations.Add,
            Close = () => _closes++,
            ToggleMaximized = () => _maximizeToggles++,
            Minimize = () => _minimizes++,
            Delete = () => _deletes++,
            Share = () => _shares++,
            OpenFile = () => _opens++,
            ShowInFolder = () => _folderShows++,
            Copy = () => _copies++,
            Print = () => _prints++,
            ShowInfo = () => _infoShows++,
            OpenLink = _openedLinks.Add,
            DragChanged = _dragChanges.Add,
        };

    // Shown pixel for pixel in the middle of the window: 270 to 369 across, 210 to 269 down.
    ViewerInput OpenSmall() => Open(100, 60);

    // Twice the size of the window, and therefore fitted into it.
    ViewerInput OpenLarge() => Open(Width * 2, Height * 2);

    // Runs enough frames for a fade, a scroll or a zoom to finish, with the cursor at one place. An overlay shows
    // while the cursor is over it.
    void Frames(Point cursor)
    {
        for (int i = 0; i < 90; i++)
        {
            _scene!.PollImage();
            _scene.Update(0.016f, cursor.X, cursor.Y, cursorAvailable: true);
            _gpu.Frame(() => _scene.Draw(nowSeconds: 0, inSizeMove: false));
        }
    }

    // Opens the menu, lets it fade in, and presses at the given point; the scene then takes the press in.
    ViewerInput PressInTheOpenMenu(Point at, bool withAPicture = true)
    {
        ViewerInput input = withAPicture ? OpenSmall() : OpenNothing();
        Frames(cursor: OnMenu);
        input.MouseDown(OnMenu.X, OnMenu.Y);
        Frames(cursor: OnMenu);
        _changes = 0;

        input.MouseDown(at.X, at.Y);
        _scene!.Update(0.016f, at.X, at.Y, cursorAvailable: true);
        return input;
    }

    // The rectangle the picture's pixels take up in the next frame, edges included, laid out first as the render loop
    // does. The strip's band is left out: the thumbnails in it are of the same colour.
    (int Left, int Top, int Right, int Bottom) Picture()
    {
        _scene!.Update(0.016f, OnThePicture.X, OnThePicture.Y, cursorAvailable: true);
        RenderedFrame frame = _gpu.Capture(Width, Height, () => _scene.Draw(nowSeconds: 0, inSizeMove: false));
        int left = Width, top = Height, right = -1, bottom = -1;
        for (int y = 0; y < Height - _scene.Strip.StripHeight; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                Color pixel = frame.At(x, y);
                if (pixel.A < 250 || pixel.R > 4 || Math.Abs(pixel.G - 128) > 4 || Math.Abs(pixel.B - 128) > 4) continue;

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
        }
        return (left, top, right, bottom);
    }

    int PictureWidth()
    {
        var (left, _, right, _) = Picture();
        return right - left + 1;
    }

    void AssertNothingAsked()
    {
        Assert.Equal(0, _changes);
        Assert.Equal(0, _closes + _maximizeToggles + _minimizes + _deletes + _shares + _opens + _folderShows + _copies + _infoShows);
        Assert.Empty(_navigations);
        Assert.Empty(_dragChanges);
        Assert.Empty(_openedLinks);
    }

    // The small picture with the info panel slid in over it, once the strip shown at launch has sunk: the card stands
    // from 232 to 631 across and from 42 to 471 down.
    ViewerInput OpenWithInfo()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnThePicture);
        Frames(cursor: OnThePicture);
        Assert.False(_scene!.Strip.IsVisible);
        _scene.Info.Show(_nav.CurrentFile, new PictureDetails { FileSize = 1, Modified = new DateTime(2026, 8, 14) });
        Frames(cursor: OnThePicture);
        _changes = 0;
        return input;
    }

    // The bar is the window's caption, so that Windows moves, snaps and restores the window for it.
    [Fact]
    public void TheBarBesideItsButtons_IsTheCaption()
    {
        ViewerInput input = OpenSmall();

        Assert.Equal(HTCaption, input.HitTest(Width / 2, 10));
    }

    [Fact]
    public void TheBarsButtonsAndThePicture_AreClientArea()
    {
        ViewerInput input = OpenSmall();

        Assert.Equal(HTClient, input.HitTest(OnMenu.X, OnMenu.Y));
        Assert.Equal(HTClient, input.HitTest(OnClose.X, OnClose.Y));
        Assert.Equal(HTClient, input.HitTest(OnThePicture.X, OnThePicture.Y));
    }

    // A press on the bar closes the open menu, which it could not if Windows took it for the start of a drag.
    [Fact]
    public void TheBarWhileTheMenuIsOpen_IsClientArea()
    {
        ViewerInput input = OpenSmall();
        input.MouseDown(OnMenu.X, OnMenu.Y);

        Assert.Equal(HTClient, input.HitTest(Width / 2, 10));
    }

    [Fact]
    public void APressOnTheCloseButton_AsksToClose()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnClose);

        input.MouseDown(OnClose.X, OnClose.Y);

        Assert.Equal((1, 0, 0), (_closes, _maximizeToggles, _minimizes));
        Assert.False(input.IsDragging);
    }

    [Fact]
    public void APressOnTheMaximizeButton_AsksToMaximizeOrRestore()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnMaximize);

        input.MouseDown(OnMaximize.X, OnMaximize.Y);

        Assert.Equal((0, 1, 0), (_closes, _maximizeToggles, _minimizes));
    }

    [Fact]
    public void APressOnTheMinimizeButton_AsksToMinimize()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnMinimize);

        input.MouseDown(OnMinimize.X, OnMinimize.Y);

        Assert.Equal((0, 0, 1), (_closes, _maximizeToggles, _minimizes));
    }

    // The picture lies under the button, and a press on it is not a press on the picture.
    [Fact]
    public void APressOnTheMenuButton_OpensTheMenu()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnMenu);

        input.MouseDown(OnMenu.X, OnMenu.Y);

        Assert.True(_scene!.Menu.IsOpen);
        Assert.True(_changes > 0);
        Assert.False(input.IsDragging);
        Assert.Empty(_dragChanges);
    }

    // A press closes the menu wherever it lands, and is a press on nothing else: not on the picture, not on a button of
    // the bar, and not on the menu's own button, which would open it again.
    [Theory]
    [InlineData(320, 240)] // the picture
    [InlineData(100, 157)] // Print, which does nothing yet
    [InlineData(56, 10)]   // rotate
    [InlineData(102, 10)]  // delete
    [InlineData(10, 10)]   // the menu button
    public void APressWhileTheMenuIsOpen_ClosesItAndIsAPressOnNothingElse(int x, int y)
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnMenu);
        input.MouseDown(OnMenu.X, OnMenu.Y);
        _changes = 0;

        input.MouseDown(x, y);

        Assert.False(_scene!.Menu.IsOpen);
        Assert.True(_changes > 0);
        Assert.False(input.IsDragging);
        Assert.Equal(0, _closes + _maximizeToggles + _minimizes + _deletes + _shares + _opens + _folderShows + _copies + _infoShows);
        Assert.Equal((270, 210, 369, 269), Picture());
    }

    // Explorer is the system's to open; the press only asks for it.
    [Fact]
    public void APressOnOpenFolderInTheMenu_ClosesItAtOnceAndAsksToShowThePictureInItsFolder()
    {
        PressInTheOpenMenu(OnOpenFolderInTheMenu);

        Assert.Equal((1, 0), (_folderShows, _opens));
        Assert.False(_scene!.Menu.IsOpen);
        Assert.False(_scene.Menu.WantsFrames);
    }

    // Copying is the clipboard's to do; the press only asks for it.
    [Fact]
    public void APressOnCopyInTheMenu_ClosesItAtOnceAndAsksToCopyThePicture()
    {
        PressInTheOpenMenu(OnCopyInTheMenu);

        Assert.Equal((1, 0, 0), (_copies, _opens, _folderShows));
        Assert.False(_scene!.Menu.IsOpen);
        Assert.False(_scene.Menu.WantsFrames);
    }

    // Printing is the system's dialog to do; the press only asks for it.
    [Fact]
    public void APressOnPrintInTheMenu_ClosesItAtOnceAndAsksToPrintThePicture()
    {
        PressInTheOpenMenu(OnPrintInTheMenu);

        Assert.Equal((1, 0, 0), (_prints, _copies, _infoShows));
        Assert.False(_scene!.Menu.IsOpen);
        Assert.False(_scene.Menu.WantsFrames);
    }

    // Reading the file is the window's to do; the press only asks for it.
    [Fact]
    public void APressOnInfoInTheMenu_ClosesItAtOnceAndAsksToShowTheInfo()
    {
        PressInTheOpenMenu(OnInfoInTheMenu);

        Assert.Equal(1, _infoShows);
        Assert.False(_scene!.Menu.IsOpen);
        Assert.False(_scene.Menu.WantsFrames);
    }

    [Fact]
    public void APressOnInfoInTheMenuWhileTheInfoIsOpen_ClosesTheInfo()
    {
        ViewerInput input = OpenWithInfo();
        Frames(cursor: OnMenu);
        input.MouseDown(OnMenu.X, OnMenu.Y);
        Frames(cursor: OnMenu);
        Assert.True(_scene!.Info.IsOpen);

        input.MouseDown(OnInfoInTheMenu.X, OnInfoInTheMenu.Y);

        Assert.False(_scene.Info.IsOpen);
        Assert.Equal(0, _infoShows);
    }

    [Fact]
    public void APressOnTheInfosCloseButton_ClosesIt()
    {
        ViewerInput input = OpenWithInfo();

        input.MouseDown(OnTheInfosClose.X, OnTheInfosClose.Y);

        Assert.False(_scene!.Info.IsOpen);
        Assert.True(_changes > 0);
    }

    // As with the menu, the press is on nothing else: the picture under it is not dragged.
    [Fact]
    public void APressBesideTheInfo_ClosesIt()
    {
        ViewerInput input = OpenWithInfo();

        input.MouseDown(BesideTheInfo.X, BesideTheInfo.Y);

        Assert.False(_scene!.Info.IsOpen);
        Assert.True(_changes > 0);
        Assert.False(input.IsDragging);
    }

    [Fact]
    public void APressInTheInfo_LeavesItOpen()
    {
        ViewerInput input = OpenWithInfo();

        input.MouseDown(InTheInfo.X, InTheInfo.Y);

        Assert.True(_scene!.Info.IsOpen);
        Assert.False(input.IsDragging);
        AssertNothingAsked();
    }

    // Opening a page is the system's to do; the press only asks for it.
    [Fact]
    public void APressOnALinkInTheInfo_AsksToOpenItsPage()
    {
        ViewerInput input = OpenWithInfo();
        const int linksY = 444;
        int onTheWebsite = Enumerable.Range(InTheInfo.X, Width - InTheInfo.X).First(x =>
            _scene!.Info.HitTest(x, linksY) == InfoPanel.Hit.Website);

        input.MouseDown(onTheWebsite, linksY);
        input.MouseDown(Width - 30, linksY);

        Assert.Equal([InfoPanel.WebsiteAddress, InfoPanel.RepositoryAddress], _openedLinks);
        Assert.True(_scene!.Info.IsOpen);
    }

    [Fact]
    public void ADoubleClickInTheInfo_IsOneMorePressInIt()
    {
        ViewerInput input = OpenWithInfo();

        input.MouseDoubleClick(OnTheInfosClose.X, OnTheInfosClose.Y);

        Assert.False(_scene!.Info.IsOpen);
        Assert.True(_scene.Image.IsOneToOne);
    }

    // The small picture stays pixel for pixel, as zooming in would not leave it.
    [Fact]
    public void TheWheelOverTheInfo_DoesNothing()
    {
        ViewerInput input = OpenWithInfo();

        input.MouseWheel(InTheInfo.X, InTheInfo.Y, 120);
        Frames(cursor: InTheInfo);

        Assert.True(_scene!.Image.IsOneToOne);
        AssertNothingAsked();
    }

    // Brought up from beside the card, the strip lifts it and shows below it, so the panel goes on telling of the
    // picture chosen there.
    [Fact]
    public void APressOnAThumbnailWhileTheInfoIsOpen_AsksForThatPictureAndLeavesItOpen()
    {
        ViewerInput input = OpenWithInfo();
        Frames(cursor: BesideTheThumbnails);
        Frames(cursor: OnSecondThumbnail);

        input.MouseDown(OnSecondThumbnail.X, OnSecondThumbnail.Y);

        Assert.Equal([1], _navigations);
        Assert.True(_scene!.Info.IsOpen);
    }

    // So that the close button or a link under the mouse is lit.
    [Fact]
    public void AMoveWhileTheInfoIsOpen_AsksForAFrame()
    {
        ViewerInput input = OpenWithInfo();

        input.MouseMove(InTheInfo.X, InTheInfo.Y);

        Assert.Equal(1, _changes);
    }

    [Fact]
    public void EscapeWhileTheInfoIsOpen_ClosesIt_AndTheNextOneTheViewer()
    {
        ViewerInput input = OpenWithInfo();

        Assert.True(input.Key(VK_ESCAPE, repeated: false));
        Assert.False(_scene!.Info.IsOpen);
        Assert.Equal(0, _closes);

        Assert.True(input.Key(VK_ESCAPE, repeated: false));
        Assert.Equal(1, _closes);
    }

    [Fact]
    public void APressBesideTheOpenMenu_LetsItFadeOut()
    {
        PressInTheOpenMenu(OnThePicture);

        Assert.True(_scene!.Menu.WantsFrames);
    }

    // Choosing the file is the window's to do, with the same dialog as the words in an empty window; the press only
    // asks for it. The menu goes at once, since the dialog holds up the frames that would fade it out.
    [Fact]
    public void APressOnOpenInTheMenu_ClosesItAtOnceAndAsksToOpenAFile()
    {
        ViewerInput input = PressInTheOpenMenu(OnOpenInTheMenu);

        Assert.Equal(1, _opens);
        Assert.False(_scene!.Menu.IsOpen);
        Assert.False(_scene.Menu.WantsFrames);
        Assert.True(_changes > 0);
        Assert.False(input.IsDragging);
        Assert.Equal((270, 210, 369, 269), Picture());
    }

    [Fact]
    public void AMoveWhileTheMenuIsOpen_AsksForAFrame_SoThatTheCommandUnderTheMouseIsLit()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnMenu);
        input.MouseDown(OnMenu.X, OnMenu.Y);
        _changes = 0;

        input.MouseMove(100, 80);

        Assert.Equal(1, _changes);
    }

    // The small picture is 100×60 in the middle of the window; on its side it is 60×100 there.
    [Fact]
    public void APressOnTheRotateButton_TurnsThePictureOnItsSide()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnRotateRight);

        input.MouseDown(OnRotateRight.X, OnRotateRight.Y);

        Assert.Equal((290, 190, 349, 289), Picture());
        Assert.True(_changes > 0);
        Assert.False(input.IsDragging);
        Assert.Empty(_dragChanges);
    }

    // Deleting is not the input's to do; the picture lies under the button, and the press is not a press on it.
    [Fact]
    public void APressOnTheDeleteButton_AsksToDeleteThePicture()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnDelete);

        input.MouseDown(OnDelete.X, OnDelete.Y);

        Assert.Equal(1, _deletes);
        Assert.False(input.IsDragging);
        Assert.Empty(_dragChanges);
    }

    // Sharing is the system's to do; here the press only asks for it, and is not a press on the picture.
    [Fact]
    public void APressOnTheShareButton_AsksToShareThePicture()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnShare);

        input.MouseDown(OnShare.X, OnShare.Y);

        Assert.Equal((1, 0), (_shares, _deletes));
        Assert.False(input.IsDragging);
        Assert.Empty(_dragChanges);
    }

    [Fact]
    public void APressOnAThumbnail_AsksForThatPicture()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnSecondThumbnail);

        input.MouseDown(OnSecondThumbnail.X, OnSecondThumbnail.Y);

        Assert.Equal([1], _navigations);
        Assert.False(input.IsDragging);
    }

    [Fact]
    public void APressInTheStripsBandBesideTheThumbnails_DoesNothing()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: BesideTheThumbnails);

        input.MouseDown(BesideTheThumbnails.X, BesideTheThumbnails.Y);

        Assert.False(input.IsDragging);
        AssertNothingAsked();
    }

    [Fact]
    public void APressOnThePicture_BeginsADrag()
    {
        ViewerInput input = OpenSmall();

        input.MouseDown(OnThePicture.X, OnThePicture.Y);

        Assert.True(input.IsDragging);
        Assert.Equal([true], _dragChanges);
        Assert.True(_changes > 0);
    }

    [Fact]
    public void ADraggedPicture_GoesWhereTheMouseGoes()
    {
        ViewerInput input = OpenSmall();
        Assert.Equal((270, 210, 369, 269), Picture());

        input.MouseDown(320, 240);
        input.MouseMove(370, 270);
        Assert.Equal((320, 240, 419, 299), Picture());

        input.MouseMove(380, 250); // from where the mouse was last, not from where the drag began
        Assert.Equal((330, 220, 429, 279), Picture());
    }

    [Fact]
    public void EndingTheDrag_LeavesThePictureWhereItIs()
    {
        ViewerInput input = OpenSmall();
        input.MouseDown(320, 240);
        input.MouseMove(370, 270);
        _changes = 0;

        input.EndDrag();
        input.MouseMove(200, 200);

        Assert.False(input.IsDragging);
        Assert.Equal([true, false], _dragChanges);
        Assert.Equal(1, _changes);
        Assert.Equal((320, 240, 419, 299), Picture());
    }

    [Fact]
    public void EndingADragThatNeverBegan_DoesNothing()
    {
        ViewerInput input = OpenSmall();

        input.EndDrag();

        AssertNothingAsked();
    }

    // The overlays hover by position; a move near them gets a frame in which that is looked at.
    [Theory]
    [InlineData(10)]             // over the top bar
    [InlineData(Height - 10)]    // over the strip
    public void AMoveNearAnEdge_AsksForAFrame(int y)
    {
        ViewerInput input = OpenSmall();

        input.MouseMove(300, y);

        Assert.Equal(1, _changes);
    }

    [Fact]
    public void AMoveOverThePictureWithoutADrag_DoesNothing()
    {
        ViewerInput input = OpenSmall();

        input.MouseMove(300, 200);

        AssertNothingAsked();
        Assert.Equal((270, 210, 369, 269), Picture());
    }

    [Fact]
    public void ADoubleClickOnThePicture_GoesFromFittedToPixelForPixelAndBack()
    {
        ViewerInput input = OpenLarge();
        Assert.False(_scene!.Image.IsOneToOne);

        input.MouseDoubleClick(OnThePicture.X, OnThePicture.Y);
        Assert.True(_scene.Image.IsOneToOne);
        Assert.Equal(1, _changes);

        input.MouseDoubleClick(OnThePicture.X, OnThePicture.Y);
        Assert.False(_scene.Image.IsOneToOne);
    }

    [Fact]
    public void ADoubleClickOnABarButton_IsOneMorePressOfIt()
    {
        ViewerInput input = OpenLarge();
        Frames(cursor: OnMinimize);

        input.MouseDoubleClick(OnMinimize.X, OnMinimize.Y);

        Assert.Equal((0, 0, 1), (_closes, _maximizeToggles, _minimizes));
        Assert.False(_scene!.Image.IsOneToOne);
    }

    [Fact]
    public void ADoubleClickInTheStripsBand_DoesNothing()
    {
        ViewerInput input = OpenLarge();
        Frames(cursor: BesideTheThumbnails);

        input.MouseDoubleClick(BesideTheThumbnails.X, BesideTheThumbnails.Y);

        Assert.False(_scene!.Image.IsOneToOne);
        AssertNothingAsked();
    }

    [Theory]
    [InlineData(120, true)]
    [InlineData(-120, false)]
    public void TheWheelOverThePicture_ZoomsInOrOutByItsDirection(int delta, bool larger)
    {
        ViewerInput input = OpenSmall();

        input.MouseWheel(OnThePicture.X, OnThePicture.Y, delta);
        Frames(cursor: OnThePicture);

        Assert.Equal(larger, PictureWidth() > 100);
        Assert.NotEqual(100, PictureWidth());
        Assert.Equal(1, _changes);
    }

    // The point of the picture under the cursor stays under it: here the picture's left edge.
    [Fact]
    public void TheWheel_ZoomsAroundThePointUnderTheCursor()
    {
        ViewerInput input = OpenSmall();

        input.MouseWheel(270, 240, 120);
        Frames(cursor: OnThePicture);

        var (left, _, right, _) = Picture();
        Assert.InRange(left, 269, 271);
        Assert.True(right > 375, $"right edge at {right}");
    }

    [Fact]
    public void TheWheelOverTheStripsBand_DoesNothing()
    {
        ViewerInput input = OpenSmall();

        input.MouseWheel(BesideTheThumbnails.X, BesideTheThumbnails.Y, 120);
        Frames(cursor: OnThePicture);

        Assert.Equal(100, PictureWidth());
        AssertNothingAsked();
    }

    // Of three pictures the first is shown. Where a key leads past either end, the viewer stays where it is; that
    // is the navigator's rule, not the keyboard's.
    [Theory]
    [InlineData(VK_LEFT, -1)]
    [InlineData(VK_RIGHT, 1)]
    [InlineData(VK_HOME, 0)]
    [InlineData(VK_END, 2)]
    public void AnArrowHomeOrEnd_AsksForThePictureItLeadsTo(int key, int index)
    {
        ViewerInput input = OpenSmall();

        Assert.True(input.Key(key, repeated: false));

        Assert.Equal([index], _navigations);
        Assert.True(_changes > 0);
    }

    [Theory]
    [InlineData(VK_1, VK_0)]
    [InlineData(VK_NUMPAD1, VK_NUMPAD0)]
    public void OneShowsThePicturePixelForPixel_AndZeroFitsItAgain(int one, int zero)
    {
        ViewerInput input = OpenLarge();

        Assert.True(input.Key(one, repeated: false));
        Assert.True(_scene!.Image.IsOneToOne);

        Assert.True(input.Key(zero, repeated: false));
        Assert.False(_scene.Image.IsOneToOne);
        Assert.Equal(2, _changes);
    }

    [Theory]
    [InlineData(VK_ADD, true)]
    [InlineData(VK_OEM_PLUS, true)]
    [InlineData(VK_SUBTRACT, false)]
    [InlineData(VK_OEM_MINUS, false)]
    public void PlusAndMinus_ZoomInAndOut(int key, bool larger)
    {
        ViewerInput input = OpenSmall();

        Assert.True(input.Key(key, repeated: false));
        Frames(cursor: OnThePicture);

        Assert.Equal(larger, PictureWidth() > 100);
        Assert.NotEqual(100, PictureWidth());
    }

    [Fact]
    public void Delete_AsksToDeleteThePicture()
    {
        ViewerInput input = OpenSmall();

        Assert.True(input.Key(VK_DELETE, repeated: false));

        Assert.Equal(1, _deletes);
        Assert.True(_changes > 0);
    }

    // Held down, the key would otherwise send picture after picture to the bin. Its repeats are still the
    // viewer's, not the system's.
    [Fact]
    public void DeleteHeldDown_AsksOnce()
    {
        ViewerInput input = OpenSmall();

        Assert.True(input.Key(VK_DELETE, repeated: false));
        Assert.True(input.Key(VK_DELETE, repeated: true));
        Assert.True(input.Key(VK_DELETE, repeated: true));

        Assert.Equal(1, _deletes);
    }

    // The arrows are held to run through a folder.
    [Fact]
    public void AnArrowHeldDown_AsksAgainWithEveryRepeat()
    {
        ViewerInput input = OpenSmall();

        Assert.True(input.Key(VK_RIGHT, repeated: false));
        Assert.True(input.Key(VK_RIGHT, repeated: true));

        Assert.Equal([1, 1], _navigations);
    }

    [Fact]
    public void EscapeWhileTheMenuIsOpen_ClosesTheMenu_AndTheNextOneTheViewer()
    {
        ViewerInput input = OpenSmall();
        Frames(cursor: OnMenu);
        input.MouseDown(OnMenu.X, OnMenu.Y);

        Assert.True(input.Key(VK_ESCAPE, repeated: false));
        Assert.False(_scene!.Menu.IsOpen);
        Assert.Equal(0, _closes);

        Assert.True(input.Key(VK_ESCAPE, repeated: false));
        Assert.Equal(1, _closes);
    }

    [Fact]
    public void Escape_AsksToClose()
    {
        ViewerInput input = OpenSmall();

        Assert.True(input.Key(VK_ESCAPE, repeated: false));

        Assert.Equal(1, _closes);
    }

    // The system handles what the viewer does not, such as Alt+F4.
    [Fact]
    public void AnyOtherKey_IsLeftToTheSystem()
    {
        ViewerInput input = OpenSmall();

        Assert.False(input.Key(0x41, repeated: false)); // A

        AssertNothingAsked();
    }

    static readonly InterfaceScale HalfAgain = InterfaceScale.FromDpi(144); // 150 %: bar 51, buttons 69 wide, strip 113 rows.

    [Fact]
    public void AtALargerScale_APressLowerInTheLargerBar_IsAPressOfTheButtonThere()
    {
        _scale = HalfAgain;
        ViewerInput input = OpenSmall();
        var onRotateRight = new Point(100, 40);
        Frames(cursor: onRotateRight);

        input.MouseDown(onRotateRight.X, onRotateRight.Y);

        Assert.Equal((290, 190, 349, 289), Picture());
        Assert.False(input.IsDragging);
    }

    [Fact]
    public void AtALargerScale_AMoveOverTheLargerBar_AsksForAFrame()
    {
        _scale = HalfAgain;
        ViewerInput input = OpenSmall();

        input.MouseMove(300, 40);

        Assert.Equal(1, _changes);
    }

    [Fact]
    public void AtALargerScale_TheWheelOverTheLargerStripsBand_DoesNothing()
    {
        _scale = HalfAgain;
        ViewerInput input = OpenSmall();

        input.MouseWheel(5, Height - 100, 120);
        Frames(cursor: OnThePicture);

        Assert.Equal(100, PictureWidth());
        AssertNothingAsked();
    }

    // An empty window offers to open a picture in its middle, with the same dialog as Open in the menu.
    [Fact]
    public void APressOnOpenImage_WithoutAPicture_AsksToOpenAFile()
    {
        ViewerInput input = OpenNothing();

        input.MouseDown(OnTheWords.X, OnTheWords.Y);

        Assert.Equal(1, _opens);
        Assert.False(input.IsDragging);
    }

    // There is nothing to drag.
    [Fact]
    public void APressBesideOpenImage_WithoutAPicture_DoesNothing()
    {
        ViewerInput input = OpenNothing();

        input.MouseDown(BesideTheWords.X, BesideTheWords.Y);

        Assert.Equal(0, _opens);
        Assert.False(input.IsDragging);
        Assert.Empty(_dragChanges);
    }

    [Fact]
    public void AMoveWithoutAPicture_AsksForAFrame_SoThatOpenImageUnderTheMouseIsLit()
    {
        ViewerInput input = OpenNothing();

        input.MouseMove(OnTheWords.X, OnTheWords.Y);

        Assert.Equal(1, _changes);
    }

    [Fact]
    public void APressOnTheShareButton_WithoutAPicture_AsksForNothing()
    {
        ViewerInput input = OpenNothing();
        Frames(cursor: OnShare);

        input.MouseDown(OnShare.X, OnShare.Y);

        Assert.Equal(0, _shares);
    }

    // Of the menu's commands only Open has something to do without a picture.
    [Theory]
    [InlineData(100, 89)]  // Open folder
    [InlineData(100, 123)] // Copy
    [InlineData(100, 157)] // Print
    [InlineData(100, 191)] // Info
    public void ACommandForThePictureInTheMenu_WithoutAPicture_AsksForNothing(int x, int y)
    {
        PressInTheOpenMenu(new Point(x, y), withAPicture: false);

        Assert.Equal((0, 0, 0, 0), (_folderShows, _copies, _prints, _infoShows));
        Assert.False(_scene!.Menu.IsOpen);
    }

    [Fact]
    public void APressOnOpenInTheMenu_WithoutAPicture_AsksToOpenAFile()
    {
        PressInTheOpenMenu(OnOpenInTheMenu, withAPicture: false);

        Assert.Equal(1, _opens);
    }
}
