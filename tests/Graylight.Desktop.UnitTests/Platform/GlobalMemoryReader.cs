using System.Runtime.InteropServices;
using Xunit;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.UnitTests.Platform;

// Reads back the global memory a clipboard format was put into, then frees it, as the clipboard would.
static unsafe partial class GlobalMemoryReader
{
    [LibraryImport("kernel32", EntryPoint = "GlobalSize")]
    private static partial nuint GlobalSize(IntPtr memory);

    public static byte[] ReadAndFree(IntPtr block)
    {
        Assert.NotEqual(IntPtr.Zero, block);
        try
        {
            byte* start = (byte*)GlobalLock(block);
            byte[] bytes = new ReadOnlySpan<byte>(start, checked((int)GlobalSize(block))).ToArray();
            GlobalUnlock(block);
            return bytes;
        }
        finally
        {
            GlobalFree(block);
        }
    }
}
