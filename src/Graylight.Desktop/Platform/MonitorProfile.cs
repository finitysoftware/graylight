using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Platform;

// The colour profile set for a monitor in Colour Management, or the system's default, sRGB.
static unsafe class MonitorProfile
{
    const int MaxPath = 260;

    // Null when Windows names no profile or its file cannot be read. With HDR on Windows manages colour itself and
    // names none: pixels are then sRGB to the program. Only a DC opened on the monitor's own device answers for that
    // monitor; a window's DC answers for the primary one.
    public static byte[]? Of(IntPtr monitor)
    {
        var info = new MONITORINFOEX { Info = { cbSize = (uint)sizeof(MONITORINFOEX) } };
        if (!GetMonitorInfo(monitor, &info)) return null;

        IntPtr dc = CreateDC(info.DeviceName, null, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return null;
        try
        {
            char* path = stackalloc char[MaxPath];
            uint length = MaxPath;
            return GetICMProfile(dc, ref length, path) ? File.ReadAllBytes(new string(path)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            DeleteDC(dc);
        }
    }
}
