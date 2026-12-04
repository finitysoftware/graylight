using System.Diagnostics;
using Graylight.Application.Navigation;
using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;
using Graylight.Desktop.Platform;
using Graylight.Desktop.Rendering;
using Graylight.Desktop.Windowing;
using Graylight.Infrastructure.Decoding;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop;

// Owns the window, wires the parts together and runs the render loop, which draws on demand: while nothing is
// animating, loading or being dragged it sleeps instead of presenting the same frame again.
sealed class Viewer : IDisposable
{
    const int RestoredWidth = 1400, RestoredHeight = 900;

    readonly ViewerWindow _window;
    readonly GraphicsDevice _graphics = new();
    readonly ImageNavigator _nav;
    readonly Scene _scene;
    readonly ViewerInput _input;
    readonly ShareSheet _share;
    readonly PrintSheet _print;
    readonly PictureClipboard _clipboard = new();

    readonly WindowAnimations _animations = new(); // App-drawn: the window keeps its geometry, the scene animates inside it.

    readonly MonitorColour _monitorColour;

    bool _running = true, _needsResize;

    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _lastFrameTime;

    int _forcedFrames = 3; // Frames still owed after an event, so the state it leaves behind reaches the screen.

    TaskbarPicture? _pictureForTaskbar; // The frame from before the way down, shown by the taskbar while minimized.

    // Without a picture the window opens empty and offers to open one. The window is created on the cursor's monitor,
    // whose bounds size the scene before it is shown, so the resize after showing normally has nothing to do. The
    // first decode starts before Direct3D initializes, so the two overlap. The buffers start as large as the virtual
    // screen: growing them when a resize parks the window across it would leave the window empty for several
    // compositions, a flicker on the first press of an edge.
    public Viewer(string? imagePath, ImageNavigator navigator)
    {
        _nav = navigator;
        if (imagePath is not null) _nav.ScanFolder(imagePath);

        RECT screen = Monitors.BoundsAtCursor();
        _window = new ViewerWindow(
            screen.Left + Math.Max(0, (screen.Width - RestoredWidth) / 2),
            screen.Top + Math.Max(0, (screen.Height - RestoredHeight) / 2),
            RestoredWidth, RestoredHeight);

        _scene = new Scene(_graphics, _nav, screen.Width, screen.Height, _window.Scale);
        if (_nav.HasFiles) _scene.Image.LoadImageAsync(_nav.CurrentFile);
        RECT virtualScreen = Monitors.VirtualScreen();
        _graphics.Init(_window.Handle, _window.MaximizeAndRestore.Stage.Handle, virtualScreen.Width, virtualScreen.Height);
        _monitorColour = new MonitorColour(_graphics);

        _window.Resized = () => { _needsResize = true; Wake(); };
        _window.LiveResize = OnLiveResize;
        _window.Resize.Began = OnFrozenResizeBegin;
        _window.Resize.Moved = OnFrozenResizeTick;
        _window.Resize.Ended = OnFrozenResizeEnd;
        _window.CloseRequested = () => _running = false;
        _window.MaximizeAndRestore.MaximizeFromRestored = BeginMaximize;
        _window.MaximizeAndRestore.RestoreFromMaximized = BeginRestore;
        _window.MaximizeAndRestore.PictureToStage = _graphics.ShowThroughStage;
        _window.MaximizeAndRestore.PictureToWindow = _graphics.ShowInWindow;
        _window.MinimizeAndReturn.MinimizeFromMaximized = BeginMinimize;
        _window.MinimizeAndReturn.ReturnedFromMinimized = BeginReturn;

        _share = new ShareSheet(_window.Handle);
        _print = new PrintSheet(_window.Handle);
        _input = new ViewerInput(_scene, _nav)
        {
            Changed = Wake,
            NavigateTo = Navigate,
            Close = () => _running = false,
            ToggleMaximized = _window.ToggleMaximized,
            Minimize = _window.Minimize,
            Delete = DeleteCurrent,
            Share = () => _share.Show(_nav.CurrentFile),
            OpenFile = OpenChosenFile,
            ShowInFolder = () => FileExplorer.ShowSelected(_nav.CurrentFile),
            Copy = CopyCurrent,
            Print = () => _print.Show(_nav.CurrentFile),
            ShowInfo = ShowCurrentInfo,
            OpenLink = WebPage.Open,
            DragChanged = _window.SetDragCursor,
        };
        _window.MouseWheel = _input.MouseWheel;
        _window.MouseDown = _input.MouseDown;
        _window.MouseMove = _input.MouseMove;
        _window.MouseDoubleClick = _input.MouseDoubleClick;
        _window.CaptureLost = _input.EndDrag;
        _window.KeyHandler = _input.Key;

        _window.HitTestHandler = _input.HitTest;
        _window.NonClientMouseMove = Wake; // so the top bar's hover logic runs

        _scene.PrefetchNeighbours();
        UpdateTitle();
    }

    // Never renders while minimized: DWM stops consuming a minimized window's frames, the flip queue fills and a
    // present would block this thread away from the message pump. When idle the overlays are still polled, since a
    // steadily visible one asks for no frames yet its timer and hover state must advance. The present does not wait;
    // DwmFlush paces the frames by blocking until the next composition.
    public void Run()
    {
        _window.MaximizeAndRestore.ShowMaximized();

        _needsResize = false;
        HandleResize(); // normally a no-op: the scene already has the predicted maximized size
        _scene.Strip.SnapToIndex(_nav.CurrentIndex, _scene.Width);

        _lastFrameTime = _clock.Elapsed.TotalSeconds;

        while (true)
        {
            _window.PumpMessages();
            if (!_running) break; // a message asked the window to close

            if (_monitorColour.Follow(_window.Handle)) Wake();

            if (_needsResize)
            {
                HandleResize();
                _needsResize = false;
            }

            if (_window.IsMinimized)
            {
                Thread.Sleep(4);
                _lastFrameTime = _clock.Elapsed.TotalSeconds;
                continue;
            }

            if (!NeedsFrame())
            {
                float idleTime = ElapsedSinceLastFrame();
                _window.GetCursorClientPosition(out int cursorX, out int cursorY, out bool inside);
                if (!_scene.PollOverlays(idleTime, cursorX, cursorY, !_input.IsDragging && inside)) Thread.Sleep(4);
                continue;
            }

            if (_forcedFrames > 0) _forcedFrames--;

            Update();
            RenderFrame();

            DwmFlush();

            if (_animations.TakeEndedRestore()) FinishRestore();
            if (_animations.TakeEndedMinimize()) FinishMinimize();
        }
    }

    bool NeedsFrame()
        => _animations.IsRunning
        || _forcedFrames > 0
        || _input.IsDragging
        || _scene.NeedsFrame(_clock.Elapsed.TotalSeconds);

    // Keeps the loop rendering for at least two more frames.
    void Wake() => _forcedFrames = Math.Max(_forcedFrames, 2);

    float ElapsedSinceLastFrame()
    {
        double now = _clock.Elapsed.TotalSeconds;
        float dt = Math.Clamp((float)(now - _lastFrameTime), 0.0001f, 0.1f);
        _lastFrameTime = now;
        return dt;
    }

    // The cursor is polled because the caption zone gets no client mouse moves and the mouse can leave the window
    // without a message. A drag hides it from the overlays, so a pan near an edge raises neither bar.
    void Update()
    {
        float dt = ElapsedSinceLastFrame();
        UpdateAnimations(_lastFrameTime);

        _scene.PollImage();

        _window.GetCursorClientPosition(out int cursorX, out int cursorY, out bool inside);
        _scene.TopBar.WindowMaximized = _window.IsMaximized;
        _scene.Update(dt, cursorX, cursorY, !_input.IsDragging && inside);
    }

    void RenderFrame()
    {
        DrawScene();
        _graphics.EndFrame();
    }

    // Like RenderCompleteFrame, but hands back the frame's pixels.
    byte[] RenderAndReadFrame()
    {
        Update();
        DrawScene();
        return _graphics.EndFrameAndRead(_scene.Width, _scene.Height);
    }

    void DrawScene()
    {
        _graphics.BeginFrame();
        _scene.Draw(_clock.Elapsed.TotalSeconds, _window.InSizeMove);
    }

    // Draws a frame and waits until the GPU has finished it, for when the window's geometry changes right afterwards or
    // a modal dialog holds up the loop.
    void RenderCompleteFrame()
    {
        Update();
        RenderFrame();
        _graphics.WaitForGpu();
    }

    // Draws the scene in part of the window and nothing around it: what the window appears to be while it is parked
    // larger, or while it is drawn growing or shrinking.
    void ShowSceneInside(int x, int y, int width, int height)
    {
        _graphics.ClearTransparent = true;
        _scene.SetView(x, y, width, height);
    }

    void ShowSceneOverWindow(int width, int height)
    {
        _graphics.ClearTransparent = false;
        _scene.SetView(0, 0, width, height);
    }

    // Skipped during the frozen resize, whose client area is the parked rectangle. A window moved onto a monitor with
    // another scale is resized by Windows and ends up here.
    void HandleResize()
    {
        if (_window.Resize.IsActive) return;

        _window.GetClientSize(out int width, out int height);
        if (width <= 0 || height <= 0) return; // minimized

        ResizeTo(width, height);
        _scene.SetScale(_window.Scale);
    }

    void ResizeTo(int width, int height)
    {
        _graphics.Resize(width, height);
        _scene.SetView(_scene.OffsetX, _scene.OffsetY, width, height);
    }

    // One step of the system's modal size loop, which holds Run back, before the geometry is applied. The frame is
    // finished on the GPU first; a DwmFlush here would put a composition between frame and geometry, in which DWM could
    // show the mismatched pair.
    void OnLiveResize(int width, int height)
    {
        ResizeTo(width, height);
        RenderCompleteFrame();
        Wake();
    }

    // The parked geometry is applied as soon as this returns, so the frame must be complete by then. A warm-up frame
    // of the unchanged state pays the extra cost of the first render after idle where lateness does not show. DwmFlush
    // returns right after a composition, so the offset frame and the parked geometry fall inside one interval.
    void OnFrozenResizeBegin(int parkedWidth, int parkedHeight, int offsetX, int offsetY, int width, int height)
    {
        RenderCompleteFrame();
        DwmFlush();

        _graphics.Resize(parkedWidth, parkedHeight);
        ShowSceneInside(offsetX, offsetY, width, height);

        RenderCompleteFrame();
        Wake();
    }

    // Changes state only; no modal loop holds the render loop back, so it draws the result. The strip scrolls in
    // window coordinates, so a jump of the view's origin, as on every move of a left or top edge, shifts its scroll
    // by the same amount to keep it in place on screen.
    void OnFrozenResizeTick(int offsetX, int offsetY, int width, int height)
    {
        _scene.Strip.CompensateViewShift(offsetX - _scene.OffsetX);
        _scene.SetView(offsetX, offsetY, width, height);
        Wake();
    }

    // The final rectangle is applied as soon as this returns; as at the start, frame and geometry share one interval.
    void OnFrozenResizeEnd(int width, int height)
    {
        DwmFlush();

        ShowSceneOverWindow(width, height);

        RenderCompleteFrame();
        Wake();
    }

    // The scene is drawn where the animation says with transparency around it, so the window appears to grow out of
    // the desktop or shrink into it. A resize during the entrance would fight it over the rectangle; the entrance
    // gives way.
    void UpdateAnimations(double now)
    {
        if (!_animations.IsRunning) return;

        if (_window.Resize.IsActive) _animations.StopLaunch();

        _window.GetClientSize(out int clientWidth, out int clientHeight);
        var placed = _animations.Advance(now, clientWidth, clientHeight, out bool wayInEnded);
        if (wayInEnded)
        {
            _graphics.FrameOpacity = 1f;
            ShowSceneOverWindow(_scene.Width, _scene.Height);
            HandleResize(); // the true client size back into the scene
        }
        if (placed is not var (x, y, width, height, opacity)) return;

        _graphics.FrameOpacity = opacity;
        ShowSceneInside(x, y, width, height);
    }

    // The frame for the window over its monitor, drawn before the window is put there: the scene where the window is
    // now and nothing around it, shifted back by as much as the window's corner will move. From there the scene
    // grows to cover the window.
    void BeginMaximize(int x, int y, int width, int height, int monitorWidth, int monitorHeight)
    {
        _graphics.ShiftFrames(-x, -y);
        _graphics.Resize(monitorWidth, monitorHeight);
        ShowSceneInside(x, y, width, height);

        RenderCompleteFrame();
        _animations.BeginMaximize(x, y, width, height, monitorWidth, monitorHeight);
        Wake();
    }

    // Starts from where the scene is: over the whole window, or partway while a maximize is still drawn.
    void BeginRestore(int x, int y, int width, int height)
    {
        _animations.BeginRestore(_scene.OffsetX, _scene.OffsetY, _scene.Width, _scene.Height, x, y, width, height);
        Wake();
    }

    // The last frame showed the scene where the restored window will be. The frame for that window has the scene in
    // its corner, and is shifted to where the scene is now; around the scene it still shows nothing, because until
    // the window is restored it is seen across the whole monitor.
    void FinishRestore()
    {
        _window.MaximizeAndRestore.CompleteRestore(() =>
        {
            _graphics.ShiftFrames(_scene.OffsetX, _scene.OffsetY);
            ShowSceneInside(0, 0, _scene.Width, _scene.Height);

            RenderCompleteFrame();
        });
        ShowSceneOverWindow(_scene.Width, _scene.Height);
    }

    // The scene shrinks towards the taskbar and fades before the window is really minimized. A second request during
    // the way down keeps the first picture, since the scene is already partway down.
    void BeginMinimize()
    {
        _pictureForTaskbar ??= new TaskbarPicture(RenderAndReadFrame(), _scene.Width, _scene.Height);
        _animations.BeginMinimize(_scene.Width, _scene.Height);
        Wake();
    }

    // The last frame showed nothing, so it does not matter when DWM takes the window away. The state reset here is for
    // a window that comes back without its way back being drawn.
    void FinishMinimize()
    {
        _window.MinimizeAndReturn.CompleteMinimize(_pictureForTaskbar!);
        _pictureForTaskbar = null;

        _graphics.FrameOpacity = 1f;
        ShowSceneOverWindow(_scene.Width, _scene.Height);
    }

    // The window is back at once, empty like its last frame, and the scene grows into it from the bottom edge. The
    // size comes from the window, since the scene still has the size the way down ended on.
    void BeginReturn()
    {
        _window.GetClientSize(out int width, out int height);
        _animations.BeginRaise(width, height);
        Wake();
    }

    void Navigate(int index)
    {
        if (_nav.MoveTo(index)) ShowCurrent();
    }

    // With no picture left the window is empty, as it starts without a file.
    void DeleteCurrent()
    {
        if (_nav.RecycleCurrent()) ShowCurrent();
    }

    // The notice tells at once, though the pixels are decoded only when they are pasted.
    void CopyCurrent()
    {
        _clipboard.Offer(_nav.CurrentFile);
        _scene.CopyNotice.Show(_nav.CurrentFile);
    }

    // A picture gone since its folder was read has nothing to tell, so the panel closes rather than tell of another.
    void ShowCurrentInfo()
    {
        if (PictureDetails.Read(_nav.CurrentFile) is { } details) _scene.Info.Show(_nav.CurrentFile, details);
        else _scene.Info.Close();
    }

    // The frame without the menu is shown first, since the loop draws nothing while the dialog is up. The chosen
    // picture's folder takes the place of the one being browsed, so the strip starts over at the picture.
    void OpenChosenFile()
    {
        RenderCompleteFrame();
        if (ImageFileDialog.Show(_window.Handle) is not { } path) return;

        _nav.ScanFolder(path);
        _scene.Strip.SnapToIndex(_nav.CurrentIndex, _scene.Width);
        ShowCurrent();
    }

    // An open info panel is read again, so that it always tells of the picture on screen.
    void ShowCurrent()
    {
        _scene.ShowCurrentImage();
        if (_scene.Info.IsOpen) ShowCurrentInfo();
        UpdateTitle();
        Wake();
    }

    void UpdateTitle()
    {
        string picture = _nav.HasFiles
            ? $" - {Path.GetFileName(_nav.CurrentFile)}  [{_nav.CurrentIndex + 1}/{_nav.Count}]" : "";
        _window.SetTitle($"Graylight{picture}" + (_graphics.IsWarp ? "  [software rendering]" : ""));
    }

    // The window is hidden first, because the scene waits for running decodes and closing must never look stuck.
    public void Dispose()
    {
        _window.Hide();
        _clipboard.Dispose();
        _scene.Dispose();
        _graphics.Dispose();
        _window.Dispose();
    }
}
