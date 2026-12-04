using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Graylight.Desktop.Platform;
using Graylight.Desktop.Windowing;
using Xunit;

namespace Graylight.Desktop.UnitTests;

// The viewer's window, created hidden. A window's messages are handled by the thread that created it, so the
// window lives on a thread of its own and everything a test does with it runs there. There can be only one: the
// window class is registered once per process.
public sealed class WindowFixture : IDisposable
{
    internal const int Left = 100, Top = 100, Width = 1000, Height = 700;

    readonly BlockingCollection<Action> _work = [];

    internal ViewerWindow Window { get; private set; } = null!;

    // A window never shown keeps the frame it was created with; SWP_FRAMECHANGED recalculates it as showing would,
    // which is where the window claims its whole area as client area.
    public WindowFixture()
    {
        var thread = new Thread(() =>
        {
            foreach (Action action in _work.GetConsumingEnumerable()) action();
        })
        { IsBackground = true };
        thread.Start();

        Run(() =>
        {
            Window = new ViewerWindow(Left, Top, Width, Height);
            NativeMethods.SetWindowPos(Window.Handle, IntPtr.Zero, 0, 0, 0, 0,
                NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE
                | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        });
    }

    // Runs the action on the window's thread and waits for it; a failure in it surfaces in the calling test.
    internal void Run(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        using var done = new ManualResetEventSlim();
        _work.Add(() =>
        {
            try { action(); }
            catch (Exception e) { failure = ExceptionDispatchInfo.Capture(e); }
            finally { done.Set(); }
        });
        done.Wait();
        failure?.Throw();
    }

    public void Dispose()
    {
        Run(Window.Dispose);
        _work.CompleteAdding();
    }
}

[CollectionDefinition(Name)]
public sealed class WindowCollection : ICollectionFixture<WindowFixture>
{
    public const string Name = "Window";
}
