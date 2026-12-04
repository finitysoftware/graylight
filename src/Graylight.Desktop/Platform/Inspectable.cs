using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// The three methods every Windows Runtime object has after IUnknown's, for hand-written objects that list no
// interfaces, have no class name and are fully trusted.
static unsafe class Inspectable
{
    public static void Fill(void** methods)
    {
        methods[3] = (delegate* unmanaged<IntPtr, uint*, Guid**, int>)&GetInterfaces;
        methods[4] = (delegate* unmanaged<IntPtr, IntPtr*, int>)&GetClassName;
        methods[5] = (delegate* unmanaged<IntPtr, int*, int>)&GetTrustLevel;
    }

    [UnmanagedCallersOnly]
    static int GetInterfaces(IntPtr self, uint* count, Guid** interfaces)
    {
        *count = 0;
        *interfaces = null;
        return 0;
    }

    [UnmanagedCallersOnly]
    static int GetClassName(IntPtr self, IntPtr* name)
    {
        *name = IntPtr.Zero;
        return 0;
    }

    [UnmanagedCallersOnly]
    static int GetTrustLevel(IntPtr self, int* level)
    {
        *level = 0;
        return 0;
    }
}
