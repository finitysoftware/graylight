using Graylight.Application.Navigation;
using Graylight.Desktop.Overlay;
using Graylight.Desktop.Rendering;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop;

// Mouse and keyboard input. Zoom and pan are changed here; window actions and navigation go through the callbacks.
// Positions are in client pixels, and only the left mouse button is reported.
sealed class ViewerInput(Scene scene, ImageNavigator nav)
{
    int _lastMouseX, _lastMouseY;

    public Action? Changed; // Something changed that the next frames must show.

    public Action<int>? NavigateTo; // The index may lie past either end of the folder.

    public Action? Close, ToggleMaximized, Minimize;

    public Action? Delete, Share, OpenFile, ShowInFolder, Copy, Print, ShowInfo;

    public Action<string>? OpenLink; // The address of a web page.

    public Action<bool>? DragChanged; // True when a drag of the picture begins, false when it ends.

    public bool IsDragging { get; private set; }

    // Splits input only: above the strip's band the mouse belongs to the image, which is drawn under both bars.
    bool InMainView(int y) => y >= 0 && y < scene.Height - scene.Strip.StripHeight;

    public void MouseWheel(int x, int y, int delta)
    {
        if (!InMainView(y) || scene.Info.HitTest(x, y) != InfoPanel.Hit.None) return;

        scene.Image.ZoomAt(delta, x, y, scene.Width, scene.Height);
        Changed?.Invoke();
    }

    // The bar's buttons are tested first because the bar overlays everything; the rest of the bar is caption, so its
    // clicks never arrive here. Without a picture only the words in the window's middle take a press. The strip's
    // thumbnails come next, since the info panel ends above the strip; an open panel takes any other press.
    public void MouseDown(int x, int y)
    {
        if (scene.Menu.IsOpen)
        {
            PressInOpenMenu(x, y);
            return;
        }

        switch (scene.TopBar.HitTest(x, y, scene.Width))
        {
            case TopBar.Hit.Close:
                Close?.Invoke();
                return;
            case TopBar.Hit.Maximize:
                ToggleMaximized?.Invoke();
                return;
            case TopBar.Hit.Minimize:
                Minimize?.Invoke();
                return;
            case TopBar.Hit.RotateRight:
                scene.Image.RotateRight(scene.Width, scene.Height);
                Changed?.Invoke();
                return;
            case TopBar.Hit.Delete:
                Delete?.Invoke();
                return;
            case TopBar.Hit.Share:
                if (nav.HasFiles) Share?.Invoke();
                return;
            case TopBar.Hit.Menu:
                scene.Menu.Open();
                Changed?.Invoke();
                return;
        }

        if (!nav.HasFiles)
        {
            if (scene.Prompt.HitTest(x, y)) OpenFile?.Invoke();
            return;
        }

        int thumbnail = scene.Strip.HitTest(x, y, scene.Height, nav.Count);
        if (thumbnail >= 0)
        {
            NavigateTo?.Invoke(thumbnail);
        }
        else if (scene.Info.IsOpen)
        {
            PressInOpenInfo(x, y);
        }
        else if (InMainView(y))
        {
            IsDragging = true;
            _lastMouseX = x;
            _lastMouseY = y;
            DragChanged?.Invoke(true);
            Changed?.Invoke();
        }
    }

    // An open menu takes any press and closes, at once when the press chose a command. Without a picture only Open has
    // something to do.
    void PressInOpenMenu(int x, int y)
    {
        Menu.Command command = scene.Menu.HitTest(x, y);
        if (command == Menu.Command.None) scene.Menu.Close();
        else scene.Menu.CloseAtOnce();
        Changed?.Invoke();
        if (!nav.HasFiles && command != Menu.Command.Open) return;

        switch (command)
        {
            case Menu.Command.Open:
                OpenFile?.Invoke();
                break;
            case Menu.Command.OpenFolder:
                ShowInFolder?.Invoke();
                break;
            case Menu.Command.Copy:
                Copy?.Invoke();
                break;
            case Menu.Command.Print:
                Print?.Invoke();
                break;
            case Menu.Command.Info:
                if (scene.Info.IsOpen) scene.Info.Close();
                else ShowInfo?.Invoke();
                break;
        }
    }

    // An open info panel closes on its close button or a press beside it, and asks for a link's page.
    void PressInOpenInfo(int x, int y)
    {
        switch (scene.Info.HitTest(x, y))
        {
            case InfoPanel.Hit.None or InfoPanel.Hit.Close:
                scene.Info.Close();
                Changed?.Invoke();
                break;
            case InfoPanel.Hit.Website:
                OpenLink?.Invoke(InfoPanel.WebsiteAddress);
                break;
            case InfoPanel.Hit.Repository:
                OpenLink?.Invoke(InfoPanel.RepositoryAddress);
                break;
        }
    }

    public void EndDrag()
    {
        if (!IsDragging) return;

        IsDragging = false;
        DragChanged?.Invoke(false);
        Changed?.Invoke();
    }

    // Without a drag, a move near the top or bottom edge, or any move while the menu or the info panel is open or while
    // there is no picture, gives the overlays' hover logic a frame to run.
    public void MouseMove(int x, int y)
    {
        if (!IsDragging)
        {
            if (y < scene.TopBar.BarHeight || !InMainView(y) || scene.Menu.IsOpen || scene.Info.IsOpen || !nav.HasFiles)
                Changed?.Invoke();
            return;
        }

        scene.Image.Pan(x - _lastMouseX, y - _lastMouseY);
        _lastMouseX = x;
        _lastMouseY = y;
    }

    // The bar is caption, so Windows runs moving, snapping, double-click restore and the system menu for it. Its
    // buttons stay client area, and so does the whole bar while the menu is open, so that a press there closes it.
    public int HitTest(int x, int y)
        => scene.TopBar.HitTest(x, y, scene.Width) == TopBar.Hit.Drag && !scene.Menu.IsOpen ? HTCaption : HTClient;

    // The second press of a quick pair on one of the bar's buttons, or in the info panel, is one more press there.
    public void MouseDoubleClick(int x, int y)
    {
        if (scene.TopBar.HitTest(x, y, scene.Width) != TopBar.Hit.None
            || scene.Info.HitTest(x, y) != InfoPanel.Hit.None)
        {
            MouseDown(x, y);
            return;
        }
        if (!InMainView(y)) return;

        if (scene.Image.IsOneToOne) scene.Image.FitToWindow(scene.Width, scene.Height);
        else scene.Image.SetOneToOne();
        Changed?.Invoke();
    }

    // False leaves the key to the system, as for Alt+F4.
    public bool Key(int key, bool repeated)
    {
        switch (key)
        {
            case VK_LEFT:
                NavigateTo?.Invoke(nav.CurrentIndex - 1);
                break;
            case VK_RIGHT:
                NavigateTo?.Invoke(nav.CurrentIndex + 1);
                break;
            case VK_HOME:
                NavigateTo?.Invoke(0);
                break;
            case VK_END:
                NavigateTo?.Invoke(nav.Count - 1);
                break;
            case VK_0 or VK_NUMPAD0:
                scene.Image.FitToWindow(scene.Width, scene.Height);
                break;
            case VK_1 or VK_NUMPAD1:
                scene.Image.SetOneToOne();
                break;
            case VK_ADD or VK_OEM_PLUS:
                scene.Image.ZoomIn();
                break;
            case VK_SUBTRACT or VK_OEM_MINUS:
                scene.Image.ZoomOut();
                break;
            case VK_DELETE:
                if (!repeated) Delete?.Invoke(); // held down, it would send the whole folder to the bin
                break;
            case VK_ESCAPE:
                if (scene.Menu.IsOpen) scene.Menu.Close();
                else if (scene.Info.IsOpen) scene.Info.Close();
                else Close?.Invoke();
                break;
            default:
                return false;
        }

        Changed?.Invoke();
        return true;
    }
}
