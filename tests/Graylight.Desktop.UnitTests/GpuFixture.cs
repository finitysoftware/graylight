using Graylight.Desktop.Graphics;
using Graylight.Desktop.Platform;
using Xunit;

namespace Graylight.Desktop.UnitTests;

// One real Direct3D 12 device (hardware, or WARP where there is none) bound to a window that is never shown. Every GPU
// test shares it: the tests of one collection run one at a time, which is the single render thread the code assumes.
public sealed class GpuFixture : IDisposable
{
    internal const int Width = 640;
    internal const int Height = 480;

    readonly IntPtr _hwnd, _stage;

    internal GraphicsDevice Graphics { get; } = new();

    public GpuFixture()
    {
        _hwnd = NativeMethods.CreateWindowEx(
            NativeMethods.WS_EX_NOREDIRECTIONBITMAP, "STATIC", "Graylight tests",
            NativeMethods.WS_POPUP, 0, 0, Width, Height,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandle(null), IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero, _hwnd);
        _stage = NativeMethods.CreateWindowEx(
            NativeMethods.WS_EX_NOREDIRECTIONBITMAP, "STATIC", "Graylight tests",
            NativeMethods.WS_POPUP, 0, 0, Width, Height,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandle(null), IntPtr.Zero);

        Graphics.Init(_hwnd, _stage, Width, Height);
    }

    internal void Frame(Action record)
        => Capture(Width, Height, record, read: false);

    // Renders one frame and reads its pixels back, the way the program itself reads a frame.
    internal RenderedFrame Capture(Action record)
        => Capture(Width, Height, record, read: true)!;

    internal RenderedFrame Capture(int width, int height, Action record)
        => Capture(width, height, record, read: true)!;

    RenderedFrame? Capture(int width, int height, Action record, bool read)
    {
        Graphics.Resize(width, height);
        Graphics.BeginFrame();
        Graphics.SetViewportAndScissor(0, 0, width, height);
        record();

        if (!read)
        {
            Graphics.EndFrame();
            return null;
        }

        return new RenderedFrame(width, Graphics.EndFrameAndRead(width, height));
    }

    // A lost device is how D3D12 reports commands it rejected.
    internal void AssertDeviceHealthy()
    {
        Graphics.WaitForGpu();
        Assert.True(Graphics.Device.DeviceRemovedReason.Success);
    }

    public void Dispose()
    {
        Graphics.Dispose();
        NativeMethods.DestroyWindow(_stage);
        NativeMethods.DestroyWindow(_hwnd);
    }
}
