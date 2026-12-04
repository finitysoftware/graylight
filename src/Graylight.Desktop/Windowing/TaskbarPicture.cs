using Graylight.Domain.Pixels;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Windowing;

// The frame from before the app's own minimize, for the taskbar thumbnail and live preview. DWM would otherwise show
// the minimized window's last frame, which is empty.
sealed unsafe class TaskbarPicture(byte[] frame, int width, int height)
{
    readonly byte[] _pixels = SolidBgra.FromFrame(frame);

    public void SendSmall(IntPtr hwnd, int maxWidth, int maxHeight)
    {
        byte[] small = PixelShrink.ToFit(_pixels, width, height, maxWidth, maxHeight,
                                         out int smallWidth, out int smallHeight);
        IntPtr bitmap = Bitmap(small, smallWidth, smallHeight);
        DwmSetIconicThumbnail(hwnd, bitmap, 0);
        DeleteObject(bitmap);
    }

    public void SendWhole(IntPtr hwnd)
    {
        IntPtr bitmap = Bitmap(_pixels, width, height);
        DwmSetIconicLivePreviewBitmap(hwnd, bitmap, null, 0);
        DeleteObject(bitmap);
    }

    // A GDI bitmap holding the pixels; zero when it cannot be allocated, and DWM is then handed none.
    static IntPtr Bitmap(byte[] pixels, int width, int height)
    {
        IntPtr bitmap = CreateTopDownBitmap(IntPtr.Zero, width, height, out byte* bits);
        if (bitmap != IntPtr.Zero) pixels.CopyTo(new Span<byte>(bits, pixels.Length));
        return bitmap;
    }
}
