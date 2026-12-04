using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.WIC;

namespace Graylight.Desktop.Platform;

// Direct2D, which draws pages for printing, and the WIC factory it reads pictures through. Direct2D draws on
// Direct3D 11, so a device of that is made beside the viewer's Direct3D 12 one.
sealed partial class Direct2DDevice : IDisposable
{
    const int Hardware = 1; // D3D_DRIVER_TYPE_HARDWARE.
    const uint BgraSupport = 0x20; // D3D11_CREATE_DEVICE_BGRA_SUPPORT, which Direct2D needs.
    const uint SdkVersion = 7; // D3D11_SDK_VERSION.

    readonly ID2D1Factory1 _factory = D2D1.D2D1CreateFactory<ID2D1Factory1>();

    public IWICImagingFactory Imaging { get; } = new();
    public ID2D1Device Device { get; }
    public ID2D1DeviceContext Context { get; }

    public Direct2DDevice()
    {
        Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero, Hardware, IntPtr.Zero, BgraSupport, IntPtr.Zero, 0,
                                                      SdkVersion, out IntPtr direct3D, IntPtr.Zero, IntPtr.Zero));
        using var device = new ComObject(direct3D);
        using var dxgi = device.QueryInterface<IDXGIDevice>();
        Device = _factory.CreateDevice(dxgi);
        Context = Device.CreateDeviceContext(DeviceContextOptions.None);
    }

    [LibraryImport("d3d11")]
    private static partial int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags,
                                                 IntPtr featureLevels, uint featureLevelCount, uint sdkVersion,
                                                 out IntPtr device, IntPtr featureLevel, IntPtr immediateContext);

    public void Dispose()
    {
        Context.Dispose();
        Device.Dispose();
        Imaging.Dispose();
        _factory.Dispose();
    }
}
