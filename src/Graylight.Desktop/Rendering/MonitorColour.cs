using Graylight.Desktop.Graphics;
using Graylight.Desktop.Platform;
using Graylight.Domain.Colour;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Rendering;

// Reading the profile takes a few milliseconds, and the first monitor that is not sRGB a shader compile, so a
// worker thread prepares it. A profile changed in Windows while the window stays on its monitor is not noticed.
sealed class MonitorColour(GraphicsDevice graphics)
{
    IntPtr _monitor;
    Task<PreparedMonitor?>? _preparing;

    // Cheap enough for every turn of the render loop, and right however the window got there. A preparation for a
    // monitor left before it finished is never shown, so it is disposed here. True when a frame has to be drawn.
    public bool Follow(IntPtr window)
    {
        IntPtr monitor = MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST);
        if (monitor != _monitor)
        {
            _monitor = monitor;
            _preparing?.ContinueWith(abandoned => abandoned.Result?.Constants.Dispose(),
                                     TaskContinuationOptions.OnlyOnRanToCompletion);
            _preparing = Task.Run(() => graphics.PrepareMonitor(DisplayTransform.From(MonitorProfile.Of(monitor))));
        }

        if (_preparing is not { IsCompleted: true } prepared) return false;

        _preparing = null;
        graphics.ShowOnMonitor(prepared.Result);
        return true;
    }
}
