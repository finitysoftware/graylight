using System.Drawing.Imaging;
using System.Drawing;
using Graylight.Application.Navigation;
using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;
using Graylight.Desktop.Overlay;
using Graylight.Desktop.Thumbnails;
using Graylight.Infrastructure.Decoding;
using Graylight.Infrastructure.Files;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Overlay;

// The hover, fade and hit-test logic of the top bar, its menu and the thumbnail strip. None of it draws, so a
// GraphicsDevice that was never initialized is enough.
public sealed class OverlayTests : IDisposable
{
    const int WindowWidth = 1000;
    const int WindowHeight = 600;

    readonly TestImages _images = new();
    readonly GraphicsDevice _graphics = new();
    readonly ThumbnailCache _cache;

    public OverlayTests() => _cache = new ThumbnailCache(_graphics, InterfaceScale.One);

    public void Dispose()
    {
        _cache.Dispose();
        _images.Dispose();
    }

    ImageNavigator Folder(int fileCount, int current)
    {
        string opened = "";
        for (int i = 0; i < fileCount; i++)
        {
            string path = _images.SaveSolid($"image{i:D2}.png", 4, 4, Color.Gray, ImageFormat.Png);
            if (i == current) opened = path;
        }
        var nav = new ImageNavigator(new ImageFolder());
        nav.ScanFolder(opened);
        return nav;
    }

    // Runs enough frames for any fade or scroll to finish.
    static void Settle(Action<float> frame)
    {
        for (int i = 0; i < 200; i++) frame(0.016f);
    }

    static readonly PictureDetails SomeDetails = new() { FileSize = 1, Modified = new DateTime(2026, 8, 14) };

    InfoPanel ShownInfoPanel()
    {
        var panel = new InfoPanel(_graphics, InterfaceScale.One, top: 34);
        panel.Show(@"C:\Pictures\picture.png", SomeDetails);
        Settle(dt => panel.Update(dt, 0, 0, cursorAvailable: false, WindowWidth, WindowHeight, stripHeight: 0));
        return panel;
    }

    static void Run(CopyNotice notice, float seconds)
    {
        for (float time = 0f; time < seconds; time += 0.016f) notice.Update(0.016f);
    }

    [Fact]
    public void TopBar_AtLaunch_RevealsItselfThenHides()
    {
        var bar = new TopBar(_graphics, InterfaceScale.One);

        bar.Update(0.016f, WindowWidth, 500, 300, cursorAvailable: true);
        Assert.True(bar.WantsFrames); // fading in

        Settle(dt => bar.Update(dt, WindowWidth, 500, 300, cursorAvailable: true));

        Assert.False(bar.IsVisible); // the startup reveal has run out
        Assert.False(bar.WantsFrames);
    }

    [Fact]
    public void TopBar_CursorInsideTheBarZone_FadesInAndStopsRequestingFrames()
    {
        var bar = new TopBar(_graphics, InterfaceScale.One);

        Settle(dt => bar.Update(dt, WindowWidth, 500, 10, cursorAvailable: true));

        Assert.True(bar.IsVisible);
        Assert.False(bar.WantsFrames);
    }

    [Fact]
    public void TopBar_CursorUnavailable_StaysHiddenEvenOverTheBarZone()
    {
        var bar = new TopBar(_graphics, InterfaceScale.One);

        Settle(dt => bar.Update(dt, WindowWidth, 500, 10, cursorAvailable: false));

        Assert.False(bar.IsVisible);
    }

    // The open menu keeps the bar up after the cursor has left the window across the close button.
    [Fact]
    public void TopBar_CursorUnavailable_LightsNoButton()
    {
        var bar = new TopBar(_graphics, InterfaceScale.One) { MenuOpen = true };

        Settle(dt => bar.Update(dt, WindowWidth, WindowWidth - 5, 10, cursorAvailable: false));

        Assert.Equal(TopBar.Hit.None, bar.Hovered);
    }

    [Fact]
    public void TopBar_Poll_ReportsWhenAFadeMustStart()
    {
        var bar = new TopBar(_graphics, InterfaceScale.One);
        Settle(dt => bar.Update(dt, WindowWidth, 500, 300, cursorAvailable: true)); // hidden, idle

        Assert.False(bar.Poll(0.016f, 300, cursorAvailable: true));
        Assert.True(bar.Poll(0.016f, 10, cursorAvailable: true));
    }

    // Each button is 46 px wide: from the left edge the menu, rotate right, delete and share; from the right edge
    // close, maximize and minimize.
    [Fact]
    public void TopBar_HitTest_SplitsTheVisibleBarIntoItsButtonsAndTheDragAreaBetweenThem()
    {
        var bar = new TopBar(_graphics, InterfaceScale.One);
        Settle(dt => bar.Update(dt, WindowWidth, 500, 10, cursorAvailable: true));

        Assert.Equal(TopBar.Hit.Menu, bar.HitTest(0, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Menu, bar.HitTest(45, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.RotateRight, bar.HitTest(46, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.RotateRight, bar.HitTest(91, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Delete, bar.HitTest(92, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Delete, bar.HitTest(137, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Share, bar.HitTest(138, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Share, bar.HitTest(183, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Drag, bar.HitTest(184, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Close, bar.HitTest(WindowWidth - 1, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Close, bar.HitTest(WindowWidth - 46, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Maximize, bar.HitTest(WindowWidth - 47, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Maximize, bar.HitTest(WindowWidth - 92, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Minimize, bar.HitTest(WindowWidth - 93, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Minimize, bar.HitTest(WindowWidth - 138, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Drag, bar.HitTest(WindowWidth - 139, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.None, bar.HitTest(100, bar.BarHeight, WindowWidth));
        Assert.Equal(TopBar.Hit.None, bar.HitTest(-1, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.None, bar.HitTest(WindowWidth, 10, WindowWidth));
    }

    [Fact]
    public void TopBar_HiddenBar_HasNoButtonsButStillDragsTheWindow()
    {
        var bar = new TopBar(_graphics, InterfaceScale.One);
        Settle(dt => bar.Update(dt, WindowWidth, 500, 300, cursorAvailable: true));

        Assert.Equal(TopBar.Hit.Drag, bar.HitTest(WindowWidth - 5, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Drag, bar.HitTest(WindowWidth - 60, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Drag, bar.HitTest(WindowWidth - 110, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Drag, bar.HitTest(5, 10, WindowWidth));
        Assert.Equal(TopBar.Hit.Drag, bar.HitTest(60, 10, WindowWidth));
    }

    [Fact]
    public void Strip_AtLaunch_ShowsItselfThenHidesAfterTheHold()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);
        var nav = Folder(3, current: 1);

        strip.Update(0.016f, WindowWidth, WindowHeight, 300, true, nav);
        Assert.True(strip.WantsFrames);

        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, 300, true, nav));

        Assert.False(strip.IsVisible);
        Assert.False(strip.WantsFrames);
        Assert.True(strip.IsSettled);
    }

    [Fact]
    public void Strip_CursorInsideTheBand_StaysVisible()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);
        var nav = Folder(3, current: 1);

        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, WindowHeight - 5, true, nav));

        Assert.True(strip.IsVisible);
    }

    [Fact]
    public void Strip_Show_BringsAHiddenStripBackForTheHoldPeriod()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);
        var nav = Folder(3, current: 1);
        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, 300, true, nav));

        strip.Show();

        Assert.True(strip.Poll(0.016f, 300, cursorAvailable: true, WindowHeight));
        for (int i = 0; i < 30; i++) strip.Update(0.016f, WindowWidth, WindowHeight, 300, true, nav);
        Assert.True(strip.IsVisible);
    }

    [Fact]
    public void Strip_Poll_ReportsWhenAFadeMustStart()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);
        var nav = Folder(3, current: 1);
        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, 300, true, nav));

        Assert.False(strip.Poll(0.016f, 300, cursorAvailable: true, WindowHeight));
        Assert.True(strip.Poll(0.016f, WindowHeight - 5, cursorAvailable: true, WindowHeight));
    }

    [Fact]
    public void Strip_EmptyFolder_DoesNothing()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);

        strip.Update(0.016f, WindowWidth, WindowHeight, 300, true, new ImageNavigator(new ImageFolder()));

        Assert.False(strip.IsVisible);
        Assert.True(strip.IsSettled);
    }

    // The current thumbnail is centered; its neighbours sit one 74 px cell away.
    [Fact]
    public void Strip_HitTest_MapsAClickToTheThumbnailUnderIt()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);
        var nav = Folder(5, current: 2);
        int bandY = WindowHeight - 5;
        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, bandY, true, nav));

        Assert.Equal(2, strip.HitTest(WindowWidth / 2, bandY, WindowHeight, nav.Count));
        Assert.Equal(3, strip.HitTest(WindowWidth / 2 + 74, bandY, WindowHeight, nav.Count));
        Assert.Equal(1, strip.HitTest(WindowWidth / 2 - 74, bandY, WindowHeight, nav.Count));
    }

    [Fact]
    public void Strip_HitTest_OutsideTheThumbnails_ReturnsNoIndex()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);
        var nav = Folder(5, current: 2);
        int bandY = WindowHeight - 5;
        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, bandY, true, nav));

        Assert.Equal(-1, strip.HitTest(WindowWidth / 2, 300, WindowHeight, nav.Count));
        Assert.Equal(-1, strip.HitTest(5, bandY, WindowHeight, nav.Count));
        Assert.Equal(-1, strip.HitTest(WindowWidth - 5, bandY, WindowHeight, nav.Count));
        Assert.Equal(-1, strip.HitTest(WindowWidth / 2, WindowHeight, WindowHeight, nav.Count)); // the row below
    }

    [Fact]
    public void Strip_HitTest_WhileHidden_ReturnsNoIndex()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);
        var nav = Folder(5, current: 2);
        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, 300, true, nav));

        Assert.Equal(-1, strip.HitTest(WindowWidth / 2, WindowHeight - 5, WindowHeight, nav.Count));
    }

    [Fact]
    public void Strip_Navigation_ScrollsTheNewThumbnailToTheCenter()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);
        var nav = Folder(5, current: 0);
        int bandY = WindowHeight - 5;
        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, bandY, true, nav));

        nav.MoveTo(4);
        strip.Update(0.016f, WindowWidth, WindowHeight, bandY, true, nav);
        Assert.False(strip.IsSettled); // scrolling

        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, bandY, true, nav));

        Assert.True(strip.IsSettled);
        Assert.Equal(4, strip.HitTest(WindowWidth / 2, bandY, WindowHeight, nav.Count));
    }

    [Fact]
    public void Strip_SnapToIndex_CentersTheThumbnailWithoutScrolling()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);
        var nav = Folder(5, current: 3);

        strip.SnapToIndex(3, WindowWidth);
        strip.Update(0.016f, WindowWidth, WindowHeight, WindowHeight - 5, true, nav);

        Assert.True(strip.IsSettled);
    }

    [Fact]
    public void Strip_CompensateViewShift_MovesTheThumbnailsByTheShift()
    {
        var strip = new ThumbnailStrip(_graphics, _cache, InterfaceScale.One);
        var nav = Folder(5, current: 2);
        int bandY = WindowHeight - 5;
        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, bandY, true, nav));

        strip.CompensateViewShift(74);

        Assert.False(strip.IsSettled);
        Assert.Equal(3, strip.HitTest(WindowWidth / 2, bandY, WindowHeight, nav.Count));
    }

    static readonly InterfaceScale HalfAgain = InterfaceScale.FromDpi(144); // 150 %: lengths half again, in whole pixels.

    // Each button is 69 px wide.
    [Fact]
    public void TopBar_AtOneAndAHalfTimesTheScale_IsHalfAgainAsLarge()
    {
        var bar = new TopBar(_graphics, HalfAgain);
        Settle(dt => bar.Update(dt, WindowWidth, 500, 40, cursorAvailable: true)); // 40 is inside a bar of 51 rows

        Assert.Equal(51, bar.BarHeight);
        Assert.True(bar.IsVisible);
        Assert.Equal(TopBar.Hit.Menu, bar.HitTest(68, 50, WindowWidth));
        Assert.Equal(TopBar.Hit.RotateRight, bar.HitTest(69, 50, WindowWidth));
        Assert.Equal(TopBar.Hit.Delete, bar.HitTest(138, 50, WindowWidth));
        Assert.Equal(TopBar.Hit.Share, bar.HitTest(275, 50, WindowWidth));
        Assert.Equal(TopBar.Hit.Drag, bar.HitTest(276, 50, WindowWidth));
        Assert.Equal(TopBar.Hit.Close, bar.HitTest(WindowWidth - 69, 50, WindowWidth));
        Assert.Equal(TopBar.Hit.Maximize, bar.HitTest(WindowWidth - 70, 50, WindowWidth));
        Assert.Equal(TopBar.Hit.None, bar.HitTest(100, 51, WindowWidth));
    }

    // Thumbnails of 96 px with 8 px to either side, so cells of 112, in a band of 96 and twice 24.
    [Fact]
    public void Strip_AtOneAndAHalfTimesTheScale_IsHalfAgainAsLarge()
    {
        using var cache = new ThumbnailCache(_graphics, HalfAgain);
        var strip = new ThumbnailStrip(_graphics, cache, HalfAgain);
        var nav = Folder(5, current: 2);
        int bandY = WindowHeight - 100; // inside a band of 144 rows
        Settle(dt => strip.Update(dt, WindowWidth, WindowHeight, bandY, true, nav));

        Assert.Equal(96, cache.ThumbnailSize);
        Assert.Equal(144, strip.StripHeight);
        Assert.True(strip.IsVisible);
        Assert.Equal(2, strip.HitTest(WindowWidth / 2, bandY, WindowHeight, nav.Count));
        Assert.Equal(2, strip.HitTest(WindowWidth / 2 + 55, bandY, WindowHeight, nav.Count));
        Assert.Equal(3, strip.HitTest(WindowWidth / 2 + 56, bandY, WindowHeight, nav.Count));
        Assert.Equal(1, strip.HitTest(WindowWidth / 2 - 112, bandY, WindowHeight, nav.Count));
        Assert.Equal(-1, strip.HitTest(WindowWidth / 2, WindowHeight - 145, WindowHeight, nav.Count));
    }

    // The thumbnails stand on whole pixels at every scale Windows offers, or they would be drawn blurred.
    [Theory]
    [InlineData(96, 64, 96)]
    [InlineData(120, 80, 120)]
    [InlineData(144, 96, 144)]
    [InlineData(168, 112, 168)]
    [InlineData(192, 128, 192)]
    public void Strip_AtEveryScale_HasThumbnailsAndABandOfWholePixels(int dpi, int thumbnail, int band)
    {
        var scale = InterfaceScale.FromDpi(dpi);
        using var cache = new ThumbnailCache(_graphics, scale);

        Assert.Equal(thumbnail, cache.ThumbnailSize);
        Assert.Equal(band, new ThumbnailStrip(_graphics, cache, scale).StripHeight);
    }

    // The menu hangs under a bar of 34 rows: five commands of 34 rows each, 200 px wide, with 4 rows of room above
    // the first and below the last.
    Menu OpenMenu()
    {
        var menu = new Menu(_graphics, InterfaceScale.One, top: 34);
        menu.Open();
        return menu;
    }

    [Fact]
    public void Menu_IsClosedUntilItIsOpened_AndClosedAgainWhenToldTo()
    {
        var menu = new Menu(_graphics, InterfaceScale.One, top: 34);
        Assert.False(menu.IsOpen);

        menu.Open();
        Assert.True(menu.IsOpen);

        menu.Close();
        Assert.False(menu.IsOpen);
    }

    [Fact]
    public void Menu_HitTest_FindsTheCommandAtAPoint()
    {
        Menu menu = OpenMenu();

        Assert.Equal(Menu.Command.Open, menu.HitTest(0, 38));
        Assert.Equal(Menu.Command.Open, menu.HitTest(199, 71));
        Assert.Equal(Menu.Command.OpenFolder, menu.HitTest(100, 72));
        Assert.Equal(Menu.Command.Info, menu.HitTest(100, 174));
        Assert.Equal(Menu.Command.Info, menu.HitTest(100, 207));
    }

    [Fact]
    public void Menu_HitTest_BesideTheCommands_FindsNone()
    {
        Menu menu = OpenMenu();

        Assert.Equal(Menu.Command.None, menu.HitTest(200, 60));  // right of the menu
        Assert.Equal(Menu.Command.None, menu.HitTest(-1, 60));
        Assert.Equal(Menu.Command.None, menu.HitTest(100, 37));  // the room above the first command
        Assert.Equal(Menu.Command.None, menu.HitTest(100, 208)); // the room below the last
        Assert.Equal(Menu.Command.None, menu.HitTest(100, 20));  // the bar
    }

    [Fact]
    public void Menu_Closed_HasNoCommandsToHit()
    {
        Menu menu = OpenMenu();
        menu.Close();

        Assert.Equal(Menu.Command.None, menu.HitTest(100, 60));
    }

    // Under a bar of 51 rows: commands of 51 rows, 300 px wide, 6 rows of room above and below.
    [Fact]
    public void Menu_AtOneAndAHalfTimesTheScale_IsHalfAgainAsLarge()
    {
        var menu = new Menu(_graphics, HalfAgain, top: 51);
        menu.Open();

        Assert.Equal(Menu.Command.Open, menu.HitTest(299, 57));
        Assert.Equal(Menu.Command.None, menu.HitTest(300, 57));
        Assert.Equal(Menu.Command.None, menu.HitTest(100, 56));
        Assert.Equal(Menu.Command.OpenFolder, menu.HitTest(100, 108));
        Assert.Equal(Menu.Command.Info, menu.HitTest(100, 311));
        Assert.Equal(Menu.Command.None, menu.HitTest(100, 312));
    }

    [Fact]
    public void Menu_OpenedOrClosed_AsksForFramesUntilItHasFadedInOrOut()
    {
        var menu = new Menu(_graphics, InterfaceScale.One, top: 34);
        menu.Update(0.016f, 300, 300, true);
        Assert.False(menu.WantsFrames);

        menu.Open();
        menu.Update(0.016f, 300, 300, true);
        Assert.True(menu.WantsFrames);
        Settle(dt => menu.Update(dt, 300, 300, true));
        Assert.False(menu.WantsFrames);

        menu.Close();
        menu.Update(0.016f, 300, 300, true);
        Assert.True(menu.WantsFrames);
        Settle(dt => menu.Update(dt, 300, 300, true));
        Assert.False(menu.WantsFrames);
    }

    // A chosen command leaves no menu behind for the frame drawn before the command runs.
    [Fact]
    public void Menu_ClosedAtOnce_IsGoneWithoutFadingOut()
    {
        var menu = new Menu(_graphics, InterfaceScale.One, top: 34);
        menu.Open();
        Settle(dt => menu.Update(dt, 300, 300, true));

        menu.CloseAtOnce();
        menu.Update(0.016f, 300, 300, true);

        Assert.False(menu.IsOpen);
        Assert.False(menu.WantsFrames);
    }

    // Up in well under a second, held for close to two, and gone in well under one after that.
    [Fact]
    public void CopyNotice_Shown_FadesInHoldsAndFadesOut()
    {
        using var notice = new CopyNotice(_graphics, InterfaceScale.One);

        notice.Show(@"C:\Pictures\picture.png");
        notice.Update(0.016f);
        Assert.True(notice.WantsFrames);

        Run(notice, 1f);
        Assert.False(notice.WantsFrames); // up and held

        Run(notice, 1f);
        Assert.True(notice.WantsFrames); // fading out

        Run(notice, 1f);
        Assert.False(notice.WantsFrames);
    }

    // A second copy while the first is up names the new picture without the notice coming in again, and holds it for
    // the full time from then.
    [Fact]
    public void CopyNotice_ShownAgainWhileUp_StaysUpAndIsHeldAnew()
    {
        using var notice = new CopyNotice(_graphics, InterfaceScale.One);
        notice.Show(@"C:\Pictures\first.png");
        Run(notice, 1.5f);

        notice.Show(@"C:\Pictures\second.png");
        notice.Update(0.016f);
        Assert.False(notice.WantsFrames); // no second entrance

        Run(notice, 0.5f);
        Assert.False(notice.WantsFrames); // past the first copy's hold, still up

        Run(notice, 1.4f);
        Assert.True(notice.WantsFrames);
    }

    [Fact]
    public void InfoPanel_ShownOrClosed_AsksForFramesUntilItHasSlidInOrOut()
    {
        using var panel = new InfoPanel(_graphics, InterfaceScale.One, top: 34);
        void Frame() => panel.Update(0.016f, 0, 0, cursorAvailable: false, WindowWidth, WindowHeight, stripHeight: 0);

        panel.Show(@"C:\Pictures\picture.png", SomeDetails);
        Frame();
        Assert.True(panel.IsOpen);
        Assert.True(panel.WantsFrames);
        Settle(_ => Frame());
        Assert.False(panel.WantsFrames);

        panel.Close();
        Frame();
        Assert.False(panel.IsOpen);
        Assert.True(panel.WantsFrames);
        Settle(_ => Frame());
        Assert.False(panel.WantsFrames);
    }

    // A card 400 px wide, 8 px in from the right edge, from the bottom, and from the 34 px bar: 592 to 991 across, 42 to
    // 591 down. The close button is the 32 px square 4 px in from its top right corner. In the foot, 16 px from the
    // bottom, the links lie in a row 24 px tall, centred on the 32 px icon, and end 16 px in from the right.
    [Fact]
    public void InfoPanel_HitTest_FindsTheCloseButtonTheLinksAndThePanel()
    {
        using InfoPanel panel = ShownInfoPanel();

        Assert.Equal(InfoPanel.Hit.Close, panel.HitTest(970, 60));
        Assert.Equal(InfoPanel.Hit.Panel, panel.HitTest(970, 44)); // above the close button
        Assert.Equal(InfoPanel.Hit.Panel, panel.HitTest(800, 300));
        Assert.Equal(InfoPanel.Hit.Panel, panel.HitTest(592, 300)); // its left edge
        Assert.Equal(InfoPanel.Hit.None, panel.HitTest(591, 300));
        Assert.Equal(InfoPanel.Hit.None, panel.HitTest(992, 300)); // the margin on its right
        Assert.Equal(InfoPanel.Hit.None, panel.HitTest(800, 41)); // the margin below the bar
        Assert.Equal(InfoPanel.Hit.Panel, panel.HitTest(800, 591)); // its bottom edge
        Assert.Equal(InfoPanel.Hit.None, panel.HitTest(800, 592));
        Assert.Equal(InfoPanel.Hit.Repository, panel.HitTest(970, 564));
        Assert.Contains(Enumerable.Range(592, 400), x => panel.HitTest(x, 564) == InfoPanel.Hit.Website);
    }

    [Fact]
    public void InfoPanel_AboveAShownStrip_EndsItsMarginAboveIt()
    {
        using InfoPanel panel = ShownInfoPanel();

        panel.Update(0.016f, 0, 0, cursorAvailable: false, WindowWidth, WindowHeight, stripHeight: 100);

        Assert.Equal(InfoPanel.Hit.Panel, panel.HitTest(800, 491));
        Assert.Equal(InfoPanel.Hit.None, panel.HitTest(800, 492));
        Assert.Equal(InfoPanel.Hit.Repository, panel.HitTest(970, 464));
    }

    [Fact]
    public void InfoPanel_Closed_HasNothingToHit()
    {
        using var panel = new InfoPanel(_graphics, InterfaceScale.One, top: 34);
        Assert.Equal(InfoPanel.Hit.None, panel.HitTest(800, 300));

        using InfoPanel shown = ShownInfoPanel();
        shown.Close();
        Assert.Equal(InfoPanel.Hit.None, shown.HitTest(800, 300));
    }

    [Fact]
    public void TopBar_WhileItsMenuIsOpen_StaysShownWithTheMouseAway()
    {
        var bar = new TopBar(_graphics, InterfaceScale.One) { MenuOpen = true };

        Settle(dt => bar.Update(dt, WindowWidth, 300, 300, cursorAvailable: true));
        Assert.True(bar.IsVisible);
        Assert.False(bar.Poll(0.016f, 300, cursorAvailable: true));

        bar.MenuOpen = false;
        Settle(dt => bar.Update(dt, WindowWidth, 300, 300, cursorAvailable: true));
        Assert.False(bar.IsVisible);
    }
}
