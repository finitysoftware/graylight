using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// The system's share window for one file. The Windows Runtime is called by hand because Microsoft's projection is
// ten times the size of the viewer.
sealed class ShareSheet(IntPtr window)
{
    static readonly Guid Interop = new("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8");
    static readonly Guid DataTransferManager = new("A5CAEE9B-8708-49D1-8D36-67D25A8DA00C");

    const int GetForWindow = 3, ShowShareUIForWindow = 4, AddDataRequested = 6; // Vtable slots in the interop and manager.

    RuntimeObject? _manager; // Fetched on the first share, not at launch, for a button that may never be pressed.

    // Does nothing for a file Windows does not find or where the system refuses, as a Windows without the share
    // window does: a button press must not end the program.
    public void Show(string path)
    {
        try
        {
            if (SharedFile.Open(path) is not { } file) return;

            DataRequestedHandler.Offer(file);

            using RuntimeObject share = RuntimeObject.Factory(
                "Windows.ApplicationModel.DataTransfer.DataTransferManager", Interop);
            if (_manager is null)
            {
                _manager = share.Get(GetForWindow, window, DataTransferManager);
                _manager.Value.Subscribe(AddDataRequested, DataRequestedHandler.Pointer);
            }
            share.Put(ShowShareUIForWindow, window);
        }
        catch (COMException)
        {
        }
    }
}
