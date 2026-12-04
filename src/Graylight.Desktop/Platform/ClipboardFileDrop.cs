using System.Runtime.InteropServices;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Platform;

// A file as Explorer copies it (CF_HDROP): only its path goes on the clipboard, however large the file is.
static unsafe class ClipboardFileDrop
{
    public const uint Format = 15; // CF_HDROP

    // The zeroed memory behind the path ends both the path and the list.
    public static IntPtr For(string path)
    {
        IntPtr block = GlobalAlloc(GMEM_MOVEABLE | GMEM_ZEROINIT,
                                   (nuint)(sizeof(DROPFILES) + (path.Length + 2) * sizeof(char)));
        byte* start = (byte*)GlobalLock(block);
        *(DROPFILES*)start = new DROPFILES { ListOffset = (uint)sizeof(DROPFILES), Wide = 1 };
        path.CopyTo(new Span<char>(start + sizeof(DROPFILES), path.Length));
        GlobalUnlock(block);
        return block;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DROPFILES
    {
        public uint ListOffset;
        public POINT DropPoint;
        public int NonClient;
        public int Wide;
    }
}
