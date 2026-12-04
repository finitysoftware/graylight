using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// File Explorer, asked through the shell rather than by starting explorer.exe with a command line: a window that
// already shows the folder is reused, and no path is ever parsed out of an argument string.
static partial class FileExplorer
{
    [LibraryImport("shell32", EntryPoint = "ILCreateFromPathW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr ILCreateFromPath(string path);

    [LibraryImport("shell32")]
    private static partial int SHOpenFolderAndSelectItems(IntPtr item, uint count, IntPtr children, uint flags);

    [LibraryImport("shell32")]
    private static partial void ILFree(IntPtr item);

    // Opens the file's folder with the file selected. The shell call lasts until Explorer's window is up, so it runs on
    // a thread of its own, in the single-threaded apartment the shell expects, while the viewer keeps drawing.
    public static void ShowSelected(string path)
    {
        var thread = new Thread(() => Select(path)) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    // With no children given, the shell selects the item itself in its parent. Does nothing for a file Windows no
    // longer finds: a menu command must not end the program.
    static void Select(string path)
    {
        IntPtr item = ILCreateFromPath(path);
        if (item == IntPtr.Zero) return;

        SHOpenFolderAndSelectItems(item, 0, IntPtr.Zero, 0);
        ILFree(item);
    }
}
