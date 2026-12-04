using System.Drawing;
using System.Drawing.Imaging;
using Graylight.Desktop.Graphics;
using Graylight.Desktop.Platform;
using Graylight.Desktop.Rendering;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Rendering;

[Trait("Category", "Gpu")]
public sealed class StartupTests
{
    // At launch the first decode is started before Direct3D is initialized, so that the two overlap.
    [Fact]
    public void Load_StartedBeforeTheDeviceExists_ArrivesOnceItDoes()
    {
        using var images = new TestImages();
        string path = images.SaveSolid("first.png", 8, 4, Color.Teal, ImageFormat.Png);
        IntPtr hwnd = NativeMethods.CreateWindowEx(
            NativeMethods.WS_EX_NOREDIRECTIONBITMAP, "STATIC", "Graylight startup test",
            NativeMethods.WS_POPUP, 0, 0, 64, 64,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandle(null), IntPtr.Zero);
        IntPtr stage = NativeMethods.CreateWindowEx(
            NativeMethods.WS_EX_NOREDIRECTIONBITMAP, "STATIC", "Graylight startup test",
            NativeMethods.WS_POPUP, 0, 0, 64, 64,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandle(null), IntPtr.Zero);
        var graphics = new GraphicsDevice();
        var renderer = new ImageRenderer(graphics);

        renderer.LoadImageAsync(path);
        Thread.Sleep(300); // far longer than decoding 32 pixels takes
        graphics.Init(hwnd, stage, 64, 64);

        Assert.True(SpinWait.SpinUntil(renderer.PollDecodedImage, TimeSpan.FromSeconds(5)));

        renderer.Dispose();
        graphics.Dispose();
        NativeMethods.DestroyWindow(stage);
        NativeMethods.DestroyWindow(hwnd);
    }
}
