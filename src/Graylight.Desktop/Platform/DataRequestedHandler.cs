using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// The share manager's DataRequested handler, answering with the file last offered. There is one for the life of the
// program: it has one window, and the callback is static.
static unsafe class DataRequestedHandler
{
    static readonly Guid Interface = new("EC6F9CC8-46D0-5E0E-B4D2-7D7773AE37A0"); // The DataRequested TypedEventHandler.

    const int GetRequest = 6, GetData = 6; // Vtable slots in IDataRequestedEventArgs and IDataRequest.

    static SharedFile? _offered;

    public static IntPtr Pointer { get; } =
        CallbackObject.New(Interface, (delegate* unmanaged<IntPtr, IntPtr, IntPtr, int>)&Requested);

    public static void Offer(SharedFile file)
    {
        _offered?.Dispose();
        _offered = file;
    }

    // The share window asks for what is shared. No exception may cross into the system's code: its HRESULT is the
    // answer, and the share window says it cannot share.
    [UnmanagedCallersOnly]
    static int Requested(IntPtr handler, IntPtr sender, IntPtr arguments)
    {
        try
        {
            using RuntimeObject request = new RuntimeObject(arguments).Get(GetRequest);
            using RuntimeObject data = request.Get(GetData);
            _offered!.PutInto(data);
            return 0;
        }
        catch (Exception e)
        {
            return e.HResult;
        }
    }
}
