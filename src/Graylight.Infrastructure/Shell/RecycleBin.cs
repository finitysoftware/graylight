using System.Runtime.InteropServices;

namespace Graylight.Infrastructure.Shell;

// Moves files to the Recycle Bin through the shell, the way Explorer's own delete does.
static unsafe partial class RecycleBin
{
    // False when the file is still there. The path must be full: given a relative one, the shell deletes for good.
    // A file the bin cannot take (no bin on the drive, or too large) would be deleted for good, so the shell asks
    // first, owned by the active window. Success is read from the folder, because the shell's return codes are its
    // own and a "no" to its question need not be one of them.
    public static bool Send(string path)
    {
        fixed (char* from = path + '\0') // pFrom is a double-null-terminated list
        {
            var operation = new FileOperation
            {
                Owner = GetActiveWindow(),
                Function = FO_DELETE,
                From = from,
                Flags = FOF_ALLOWUNDO | FOF_WANTNUKEWARNING | FOF_NOCONFIRMATION | FOF_NOERRORUI,
            };
            SHFileOperation(&operation);
        }

        return !File.Exists(path);
    }

    const uint FO_DELETE = 3;
    const ushort FOF_NOCONFIRMATION = 0x0010;
    const ushort FOF_ALLOWUNDO = 0x0040;
    const ushort FOF_NOERRORUI = 0x0400;
    const ushort FOF_WANTNUKEWARNING = 0x4000;

    // SHFILEOPSTRUCTW in the 64-bit layout, the only one this is built for.
    [StructLayout(LayoutKind.Sequential)]
    struct FileOperation
    {
        public IntPtr Owner;
        public uint Function;
        public char* From;
        public char* To;
        public ushort Flags;
        public int AnyOperationsAborted;
        public IntPtr NameMappings;
        public char* ProgressTitle;
    }

    [LibraryImport("shell32", EntryPoint = "SHFileOperationW")]
    private static partial int SHFileOperation(FileOperation* operation);

    [LibraryImport("user32")]
    private static partial IntPtr GetActiveWindow();
}
