using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// The print manager's two requests: its PrintTaskRequested event asks for a task, made under the offered picture's
// file name, and the task then asks for its document. There is one of each for the life of the program: it has one
// window, and the callbacks are static.
static unsafe class PrintTaskHandler
{
    static readonly Guid TaskInterface = new("8A8CB877-70C5-54CE-8B42-D790E2914859"); // The event's handler.
    static readonly Guid SourceInterface = new("6C109FA8-5CB6-4B3A-8663-F39CB02DC9B4"); // The task's handler.

    const int GetRequest = 6, CreatePrintTask = 7, SetSource = 7; // Vtable slots in the arguments and the request.

    public static IntPtr TaskRequested { get; } =
        CallbackObject.New(TaskInterface, (delegate* unmanaged<IntPtr, IntPtr, IntPtr, int>)&RequestTask);

    public static IntPtr SourceRequested { get; } =
        CallbackObject.New(SourceInterface, (delegate* unmanaged<IntPtr, IntPtr, int>)&RequestSource);

    // No exception may cross into the system's code: its HRESULT is the answer, and the print window says it cannot
    // print.
    [UnmanagedCallersOnly]
    static int RequestTask(IntPtr handler, IntPtr sender, IntPtr arguments)
    {
        try
        {
            using RuntimeObject request = new RuntimeObject(arguments).Get(GetRequest);
            request.Get(CreatePrintTask, PrintDocument.Title, SourceRequested).Dispose();
            return 0;
        }
        catch (Exception e)
        {
            return e.HResult;
        }
    }

    [UnmanagedCallersOnly]
    static int RequestSource(IntPtr handler, IntPtr arguments)
    {
        try
        {
            new RuntimeObject(arguments).Put(SetSource, PrintDocument.Pointer);
            return 0;
        }
        catch (Exception e)
        {
            return e.HResult;
        }
    }
}
