using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// The system's print window for one picture, the one the Photos app shows. The Windows Runtime is called by hand, as
// for the share window.
sealed class PrintSheet(IntPtr window)
{
    static readonly Guid Interop = new("C5435A42-8D43-4E7B-A68A-EF311E392087");
    static readonly Guid PrintManager = new("FF2A9694-8C99-44FD-AE4A-19D9AA9A0F0A");
    static readonly Guid AsyncBoolean = new("CDB5EFB3-5788-509D-9BE1-71CCB8A3362A"); // IAsyncOperation<bool>.

    const int GetForWindow = 6, ShowPrintUIForWindowAsync = 7, AddPrintTaskRequested = 6; // In the interop and manager.

    RuntimeObject? _manager; // Fetched on the first print, not at launch, for a command that may never be chosen.

    // The window opens without waiting: the picture is decoded and drawn later, when the print window asks for its
    // pages on threads of its own. Does nothing where the system refuses, as a Windows without printing does: a menu
    // command must not end the program.
    public void Show(string path)
    {
        try
        {
            PrintDocument.Offer(path);

            using RuntimeObject print = RuntimeObject.Factory("Windows.Graphics.Printing.PrintManager", Interop);
            if (_manager is null)
            {
                _manager = print.Get(GetForWindow, window, PrintManager);
                _manager.Value.Subscribe(AddPrintTaskRequested, PrintTaskHandler.TaskRequested);
            }
            print.Get(ShowPrintUIForWindowAsync, window, AsyncBoolean).Dispose();
        }
        catch (COMException)
        {
        }
    }
}
