using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// All LibraryImport, whose marshalling is generated at compile time, so the layer is safe for trimming and Native AOT.
internal static unsafe partial class NativeMethods
{
    public const uint WM_SIZE = 0x0005;
    public const uint SIZE_RESTORED = 0, SIZE_MINIMIZED = 1, SIZE_MAXIMIZED = 2;
    public const uint WM_GETMINMAXINFO = 0x0024;
    public const uint WM_WINDOWPOSCHANGING = 0x0046;
    public const uint WM_SYSCOMMAND = 0x0112;

    public const uint SC_MINIMIZE = 0xF020; // The system uses WM_SYSCOMMAND wParam's low four bits; mask with 0xFFF0.
    public const uint SC_MAXIMIZE = 0xF030;
    public const uint SC_RESTORE = 0xF120;

    public const uint WM_APP_RESTORE_TRANSITIONS = 0x8000 + 2;
    public const uint WM_APP_ENFORCE_FULLSCREEN = 0x8000 + 1;

    public const uint WM_NCCALCSIZE = 0x0083;
    public const uint WM_CLOSE = 0x0010;
    public const uint WM_ERASEBKGND = 0x0014;
    public const uint WM_SETCURSOR = 0x0020;
    public const uint WM_SETICON = 0x0080;
    public const uint WM_NCHITTEST = 0x0084;
    public const uint WM_NCACTIVATE = 0x0086;
    public const uint WM_NCMOUSEMOVE = 0x00A0;
    public const uint WM_NCLBUTTONDOWN = 0x00A1;
    public const uint WM_NCLBUTTONUP = 0x00A2;
    public const uint WM_NCLBUTTONDBLCLK = 0x00A3;
    public const uint WM_KEYDOWN = 0x0100;
    public const nint KeyWasDown = 1 << 30; // Set in WM_KEYDOWN's lParam for an auto-repeat.
    public const uint WM_MOUSEMOVE = 0x0200;
    public const uint WM_LBUTTONDOWN = 0x0201;
    public const uint WM_LBUTTONUP = 0x0202;
    public const uint WM_LBUTTONDBLCLK = 0x0203;
    public const uint WM_MOUSEWHEEL = 0x020A;
    public const uint WM_CAPTURECHANGED = 0x0215;
    public const uint WM_ENTERSIZEMOVE = 0x0231;
    public const uint WM_EXITSIZEMOVE = 0x0232;
    public const uint WM_DPICHANGED = 0x02E0;

    public const int HTClient = 1;
    public const int HTCaption = 2;
    public const int HTLeft = 10;
    public const int HTRight = 11;
    public const int HTTop = 12;
    public const int HTTopLeft = 13;
    public const int HTTopRight = 14;
    public const int HTBottom = 15;
    public const int HTBottomLeft = 16;
    public const int HTBottomRight = 17;

    public const uint WS_POPUP = 0x80000000;
    public const uint WS_CAPTION = 0x00C00000;
    public const uint WS_SYSMENU = 0x00080000;
    public const uint WS_THICKFRAME = 0x00040000;
    public const uint WS_MINIMIZEBOX = 0x00020000;
    public const uint WS_MAXIMIZEBOX = 0x00010000;
    public const uint WS_CLIPCHILDREN = 0x02000000;
    public const uint WS_CLIPSIBLINGS = 0x04000000;

    public const uint WS_EX_NOREDIRECTIONBITMAP = 0x00200000; // No GDI surface: every pixel comes from the swap chain.
    public const uint WS_EX_APPWINDOW = 0x00040000; // a taskbar button for a WS_POPUP window

    public const uint CS_DBLCLKS = 0x0008;

    public const int SW_HIDE = 0;
    public const int SW_SHOWMAXIMIZED = 3;
    public const int SW_MINIMIZE = 6;
    public const int SW_RESTORE = 9;
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_FRAMECHANGED = 0x0020; // Resends WM_NCCALCSIZE, which a changed style needs to take effect.

    public const int GWL_STYLE = -16;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;

    public const int IDC_ARROW = 32512;
    public const int IDC_SIZEALL = 32646;
    public const int IDC_SIZENWSE = 32642;
    public const int IDC_SIZENESW = 32643;
    public const int IDC_SIZEWE = 32644;
    public const int IDC_SIZENS = 32645;
    public const int ICON_SMALL = 0;
    public const int ICON_BIG = 1;

    public const int SM_CXDRAG = 68;
    public const int SM_CYDRAG = 69;

    public const int SM_CXSIZEFRAME = 32; // Size frame plus padded border is a standard sizing border's thickness.
    public const int SM_CYSIZEFRAME = 33;
    public const int SM_CXPADDEDBORDER = 92;

    public const int SM_XVIRTUALSCREEN = 76;
    public const int SM_YVIRTUALSCREEN = 77;
    public const int SM_CXVIRTUALSCREEN = 78;
    public const int SM_CYVIRTUALSCREEN = 79;

    public const int VK_LBUTTON = 0x01;
    public const int VK_ESCAPE = 0x1B;
    public const int VK_END = 0x23;
    public const int VK_HOME = 0x24;
    public const int VK_LEFT = 0x25;
    public const int VK_RIGHT = 0x27;
    public const int VK_DELETE = 0x2E;
    public const int VK_0 = 0x30;
    public const int VK_1 = 0x31;
    public const int VK_NUMPAD0 = 0x60;
    public const int VK_NUMPAD1 = 0x61;
    public const int VK_ADD = 0x6B;
    public const int VK_SUBTRACT = 0x6D;
    public const int VK_OEM_PLUS = 0xBB;
    public const int VK_OEM_MINUS = 0xBD;

    public const uint MB_OK = 0x0;
    public const uint MB_ICONERROR = 0x10;
    public const uint MB_ICONINFORMATION = 0x40;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr Hwnd;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public POINT Pt;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc; // a pointer to an UnmanagedCallersOnly method
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public IntPtr lpszMenuName;
        public IntPtr lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS
    {
        public IntPtr Hwnd;
        public IntPtr HwndInsertAfter;
        public int X;
        public int Y;
        public int Cx;
        public int Cy;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MINMAXINFO
    {
        public POINT Reserved;
        public POINT MaxSize;
        public POINT MaxPosition;
        public POINT MinTrackSize;
        public POINT MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPLACEMENT
    {
        public uint Length; // has to be sizeof(WINDOWPLACEMENT) before a call
        public uint Flags;
        public uint ShowCmd;
        public POINT MinPosition;
        public POINT MaxPosition;
        public RECT NormalPosition; // In workspace coordinates, not screen; only its size is the same in both.
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFOEX
    {
        public MONITORINFO Info;
        public fixed char DeviceName[32];
    }

    [LibraryImport("user32", EntryPoint = "RegisterClassExW", SetLastError = true)]
    public static partial ushort RegisterClassEx(ref WNDCLASSEXW wndClass);

    [LibraryImport("user32", EntryPoint = "CreateWindowExW",
        StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    public static partial IntPtr CreateWindowEx(
        uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [LibraryImport("user32", EntryPoint = "DefWindowProcW")]
    public static partial nint DefWindowProc(IntPtr hwnd, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32", EntryPoint = "DestroyWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyWindow(IntPtr hwnd);

    [LibraryImport("user32", EntryPoint = "ShowWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(IntPtr hwnd, int cmdShow);

    [LibraryImport("user32", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PeekMessage(out MSG msg, IntPtr hwnd,
        uint filterMin, uint filterMax, uint removeMsg);

    public const uint PM_REMOVE = 1;

    public const nint HWND_MESSAGE = -3; // The parent of a message-only window.

    // Waits for the next message; 0 once WM_QUIT arrives, -1 on failure.
    [LibraryImport("user32", EntryPoint = "GetMessageW")]
    public static partial int GetMessage(out MSG msg, IntPtr hwnd, uint filterMin, uint filterMax);

    [LibraryImport("user32", EntryPoint = "PostQuitMessage")]
    public static partial void PostQuitMessage(int exitCode);

    [LibraryImport("user32", EntryPoint = "TranslateMessage")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TranslateMessage(in MSG msg);

    [LibraryImport("user32", EntryPoint = "DispatchMessageW")]
    public static partial nint DispatchMessage(in MSG msg);

    [LibraryImport("user32", EntryPoint = "SetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowText(IntPtr hwnd, string text);

    [LibraryImport("user32", EntryPoint = "SendMessageW")]
    public static partial nint SendMessage(IntPtr hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32", EntryPoint = "GetWindowLongPtrW")]
    public static partial nint GetWindowLongPtr(IntPtr hwnd, int index);

    [LibraryImport("user32", EntryPoint = "SetWindowLongPtrW")]
    public static partial nint SetWindowLongPtr(IntPtr hwnd, int index, nint newValue);

    [LibraryImport("user32", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessage(IntPtr hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32", EntryPoint = "SetWindowPos")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);

    [LibraryImport("user32", EntryPoint = "GetWindowRect")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [LibraryImport("user32", EntryPoint = "GetWindowPlacement")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);

    [LibraryImport("user32", EntryPoint = "SetWindowPlacement")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);

    [LibraryImport("user32", EntryPoint = "GetSystemMetrics")]
    public static partial int GetSystemMetrics(int index);

    // The high bit is set while the key is down.
    [LibraryImport("user32", EntryPoint = "GetKeyState")]
    public static partial short GetKeyState(int virtualKey);

    [LibraryImport("user32", EntryPoint = "GetClientRect")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetClientRect(IntPtr hwnd, out RECT rect);

    [LibraryImport("user32", EntryPoint = "IsZoomed")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsZoomed(IntPtr hwnd);

    [LibraryImport("user32", EntryPoint = "IsIconic")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(IntPtr hwnd);

    [LibraryImport("user32", EntryPoint = "GetCursorPos")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCursorPos(out POINT point);

    [LibraryImport("user32", EntryPoint = "ScreenToClient")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ScreenToClient(IntPtr hwnd, ref POINT point);

    [LibraryImport("user32", EntryPoint = "SetCapture")]
    public static partial IntPtr SetCapture(IntPtr hwnd);

    [LibraryImport("user32", EntryPoint = "ReleaseCapture")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ReleaseCapture();

    [LibraryImport("user32", EntryPoint = "LoadCursorW")]
    public static partial IntPtr LoadCursor(IntPtr instance, IntPtr cursorName);

    [LibraryImport("user32", EntryPoint = "SetCursor")]
    public static partial IntPtr SetCursor(IntPtr cursor);

    public static void ShowSystemCursor(int cursor) => SetCursor(LoadCursor(IntPtr.Zero, (IntPtr)cursor));

    public const uint MONITOR_DEFAULTTONEAREST = 2;

    [LibraryImport("user32", EntryPoint = "MonitorFromPoint")]
    public static partial IntPtr MonitorFromPoint(POINT point, uint flags);

    [LibraryImport("user32", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [LibraryImport("user32", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(IntPtr monitor, MONITORINFOEX* info);

    [LibraryImport("user32", EntryPoint = "MonitorFromWindow")]
    public static partial IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [LibraryImport("gdi32", EntryPoint = "CreateDCW")]
    public static partial IntPtr CreateDC(char* driver, char* device, char* output, IntPtr mode);

    // Writes the profile's file path; the length is in characters.
    [LibraryImport("gdi32", EntryPoint = "GetICMProfileW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetICMProfile(IntPtr dc, ref uint length, char* path);

    [LibraryImport("user32", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MessageBox(IntPtr owner, string text, string caption, uint type);

    // The dots per inch of the monitor the window is on: 96 where Windows scales to 100 %.
    [LibraryImport("user32")]
    public static partial uint GetDpiForWindow(IntPtr hwnd);

    public const int FW_NORMAL = 400;
    public const uint DEFAULT_CHARSET = 1;
    public const uint ANTIALIASED_QUALITY = 4; // grey levels, never the coloured fringes of ClearType
    public const int TRANSPARENT = 1;

    public const uint DT_CENTER = 0x0001;
    public const uint DT_SINGLELINE = 0x0020;
    public const uint DT_CALCRECT = 0x0400;   // measures the text into the rectangle and draws nothing
    public const uint DT_NOPREFIX = 0x0800;   // an ampersand is a character, not the mark of an access key
    public const uint DT_END_ELLIPSIS = 0x8000;

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth, biHeight; // a negative height puts the first row at the top
        public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage;
        public int biXPelsPerMeter, biYPelsPerMeter;
        public uint biClrUsed, biClrImportant;
    }

    [LibraryImport("gdi32", EntryPoint = "CreateCompatibleDC")]
    public static partial IntPtr CreateCompatibleDC(IntPtr dc);

    [LibraryImport("gdi32", EntryPoint = "DeleteDC")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteDC(IntPtr dc);

    [LibraryImport("gdi32", EntryPoint = "CreateDIBSection")]
    private static partial IntPtr CreateDIBSection(IntPtr dc, BITMAPINFOHEADER* header, uint usage, byte** bits,
        IntPtr section, uint offset);

    // A bitmap whose pixels the caller can reach: 32-bit rows of blue, green, red and a fourth byte, the top row
    // first. Its memory starts out black.
    public static IntPtr CreateTopDownBitmap(IntPtr dc, int width, int height, out byte* bits)
    {
        var header = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = width,
            biHeight = -height,
            biPlanes = 1,
            biBitCount = 32,
        };
        byte* memory;
        IntPtr bitmap = CreateDIBSection(dc, &header, 0, &memory, IntPtr.Zero, 0);
        bits = memory;
        return bitmap;
    }

    [LibraryImport("gdi32", EntryPoint = "CreateFontW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight,
        uint italic, uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision,
        uint quality, uint pitchAndFamily, string faceName);

    public const int LF_FACESIZE = 32; // the longest face name, terminator included

    // The name of the font the device context really draws with.
    [LibraryImport("gdi32", EntryPoint = "GetTextFaceW")]
    public static partial int GetTextFace(IntPtr dc, int capacity, char* faceName);

    [LibraryImport("gdi32", EntryPoint = "SelectObject")]
    public static partial IntPtr SelectObject(IntPtr dc, IntPtr gdiObject);

    [LibraryImport("gdi32", EntryPoint = "DeleteObject")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteObject(IntPtr gdiObject);

    [LibraryImport("gdi32", EntryPoint = "SetTextColor")]
    public static partial uint SetTextColor(IntPtr dc, uint color);

    [LibraryImport("gdi32", EntryPoint = "SetBkMode")]
    public static partial int SetBkMode(IntPtr dc, int mode);

    // Makes sure everything drawn so far is in the bitmap's pixels.
    [LibraryImport("gdi32", EntryPoint = "GdiFlush")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GdiFlush();

    [LibraryImport("user32", EntryPoint = "DrawTextW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int DrawText(IntPtr dc, string text, int length, ref RECT rect, uint format);

    // Blocks until DWM has composed the desktop once more.
    [LibraryImport("dwmapi", EntryPoint = "DwmFlush")]
    public static partial int DwmFlush();

    public const uint DWMWA_TRANSITIONS_FORCEDISABLED = 3; // 1 turns off the appear zoom and minimize/restore animations.

    public const uint DWMWA_FORCE_ICONIC_REPRESENTATION = 7; // 1 for both: taskbar pictures come by the messages below.
    public const uint DWMWA_HAS_ICONIC_BITMAP = 10;

    public const uint WM_DWMSENDICONICTHUMBNAIL = 0x0323; // lParam: maximum width in the high word, height in the low.
    public const uint WM_DWMSENDICONICLIVEPREVIEWBITMAP = 0x0326;

    [LibraryImport("dwmapi", EntryPoint = "DwmSetIconicThumbnail")]
    public static partial int DwmSetIconicThumbnail(IntPtr hwnd, IntPtr bitmap, uint flags);

    [LibraryImport("dwmapi", EntryPoint = "DwmSetIconicLivePreviewBitmap")]
    public static partial int DwmSetIconicLivePreviewBitmap(IntPtr hwnd, IntPtr bitmap, POINT* clientOffset, uint flags);

    // Has DWM ask again for pictures it may still hold from before.
    [LibraryImport("dwmapi", EntryPoint = "DwmInvalidateIconicBitmaps")]
    public static partial int DwmInvalidateIconicBitmaps(IntPtr hwnd);

    [LibraryImport("dwmapi", EntryPoint = "DwmSetWindowAttribute")]
    public static partial int DwmSetWindowAttribute(IntPtr hwnd, uint attribute,
        ref int value, uint size);

    public static void SetTransitionsDisabled(IntPtr hwnd, bool disabled)
    {
        int value = disabled ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref value, sizeof(int));
    }

    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr GetModuleHandle(string? moduleName);

    public const uint GMEM_MOVEABLE = 0x0002, GMEM_ZEROINIT = 0x0040; // The clipboard takes only movable memory.

    [LibraryImport("kernel32", EntryPoint = "GlobalAlloc")]
    public static partial IntPtr GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32", EntryPoint = "GlobalLock")]
    public static partial IntPtr GlobalLock(IntPtr memory);

    [LibraryImport("kernel32", EntryPoint = "GlobalUnlock")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GlobalUnlock(IntPtr memory);

    [LibraryImport("kernel32", EntryPoint = "GlobalFree")]
    public static partial IntPtr GlobalFree(IntPtr memory);

    // Returns 0 when the file holds no icon and 1 when it is not a kind of file that holds icons.
    [LibraryImport("shell32", EntryPoint = "ExtractIconW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr ExtractIcon(IntPtr instance, string exeFileName, int iconIndex);

    [LibraryImport("user32", EntryPoint = "DestroyIcon")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyIcon(IntPtr icon);
}
