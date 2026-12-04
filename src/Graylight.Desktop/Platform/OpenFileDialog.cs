using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// The classic open dialog: a plain C call that needs no COM, which keeps it safe for Native AOT.
static unsafe partial class OpenFileDialog
{
    [LibraryImport("comdlg32", EntryPoint = "GetOpenFileNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetOpenFileName(ref OPENFILENAMEW ofn);

    const uint OFN_HIDEREADONLY = 0x00000004;
    const uint OFN_NOCHANGEDIR = 0x00000008;   // without it the dialog changes the process's current directory
    const uint OFN_FILEMUSTEXIST = 0x00001000;

    // The owner, if any, takes no input while the dialog is up. The filter is '\0'-separated pairs, such as
    // "Image Files\0*.png;*.jpg\0All Files\0*.*\0"; the list's final terminator is added here. Null when the dialog was
    // cancelled or failed.
    public static string? Show(IntPtr owner, string title, string filterPairs)
    {
        char[] fileBuffer = new char[32768]; // the longest path Windows allows
        char[] filter = (filterPairs + "\0").ToCharArray();

        fixed (char* pFile = fileBuffer)
        fixed (char* pFilter = filter)
        fixed (char* pTitle = title)
        {
            var ofn = new OPENFILENAMEW
            {
                lStructSize = (uint)sizeof(OPENFILENAMEW),
                hwndOwner = owner,
                lpstrFilter = (IntPtr)pFilter,
                lpstrFile = (IntPtr)pFile,
                nMaxFile = (uint)fileBuffer.Length,
                lpstrTitle = (IntPtr)pTitle,
                Flags = OFN_FILEMUSTEXIST | OFN_HIDEREADONLY | OFN_NOCHANGEDIR,
            };

            return GetOpenFileName(ref ofn) ? new string(pFile) : null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct OPENFILENAMEW
    {
        public uint lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public IntPtr lpstrFilter;
        public IntPtr lpstrCustomFilter;
        public uint nMaxCustFilter;
        public uint nFilterIndex;
        public IntPtr lpstrFile;
        public uint nMaxFile;
        public IntPtr lpstrFileTitle;
        public uint nMaxFileTitle;
        public IntPtr lpstrInitialDir;
        public IntPtr lpstrTitle;
        public uint Flags;
        public ushort nFileOffset;
        public ushort nFileExtension;
        public IntPtr lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public IntPtr lpTemplateName;
        public IntPtr pvReserved;
        public uint dwReserved;
        public uint FlagsEx;
    }
}
