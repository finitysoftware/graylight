using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop.Platform;

// Puts a picture on the clipboard at the least cost: the file at once, as Explorer copies it, and its pixels only when
// an application pastes them. The clipboard asks for them from the window that offered them, so that window lives on
// a thread of its own: decoding for a paste holds up neither the viewer nor its frames. When the viewer closes, the
// clipboard asks for all the pixels at once and is not given them, so they go and the file stays.
sealed unsafe partial class PictureClipboard : IDisposable
{
    const string ClassName = "GraylightClipboard";
    const uint WM_DESTROY = 0x0002, WM_RENDERFORMAT = 0x0305;
    const uint WM_APP_OFFER = 0x8000; // Posted by Offer from the viewer's thread.

    static PictureClipboard? s_instance; // set before the window exists, whose messages already need it

    readonly ManualResetEventSlim _windowReady = new();
    Thread? _thread; // Started by the first copy, not at launch, for a command that may never be chosen.
    IntPtr _window;
    string _requested = ""; // Written by the viewer's thread, read by the clipboard's.
    string _offered = ""; // The file whose pixels a paste is given.

    public void Offer(string path)
    {
        Volatile.Write(ref _requested, path);
        if (_thread is null) Start();
        PostMessage(_window, WM_APP_OFFER, 0, 0);
    }

    // The single-threaded apartment is for WIC, which decodes for a paste on this thread.
    void Start()
    {
        s_instance = this;
        _thread = new Thread(Run) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _windowReady.Wait();
    }

    // A message-only window: nothing on screen, yet the clipboard's messages reach it.
    void Run()
    {
        IntPtr instance = GetModuleHandle(null);
        fixed (char* className = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, nuint, nint, nint>)&WndProc,
                hInstance = instance,
                lpszClassName = (IntPtr)className,
            };
            RegisterClassEx(ref wc);
        }
        _window = CreateWindowEx(0, ClassName, "", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, instance, IntPtr.Zero);
        _windowReady.Set();

        while (GetMessage(out MSG msg, IntPtr.Zero, 0, 0) > 0) DispatchMessage(msg);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static nint WndProc(IntPtr hwnd, uint msg, nuint wParam, nint lParam)
    {
        PictureClipboard self = s_instance!;
        switch (msg)
        {
            case WM_APP_OFFER:
                self.PutOnClipboard(hwnd);
                return 0;
            case WM_RENDERFORMAT:
                SetClipboardData(ClipboardBitmap.Format, ClipboardBitmap.Decode(self._offered));
                return 0;
            case WM_DESTROY:
                PostQuitMessage(0);
                return 0;
        }
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    // The bitmap is promised with no data; the clipboard asks for it when a paste needs it. Does nothing while
    // another program holds the clipboard open.
    void PutOnClipboard(IntPtr window)
    {
        _offered = Volatile.Read(ref _requested);
        if (!OpenClipboard(window)) return;

        EmptyClipboard();
        SetClipboardData(ClipboardFileDrop.Format, ClipboardFileDrop.For(_offered));
        SetClipboardData(ClipboardBitmap.Format, IntPtr.Zero);
        CloseClipboard();
    }

    // Closing the window ends its thread.
    public void Dispose()
    {
        if (_thread is null) return;

        PostMessage(_window, WM_CLOSE, 0, 0);
        _thread.Join();
    }

    [LibraryImport("user32", EntryPoint = "OpenClipboard")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(IntPtr owner);

    [LibraryImport("user32", EntryPoint = "EmptyClipboard")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32", EntryPoint = "SetClipboardData")]
    private static partial IntPtr SetClipboardData(uint format, IntPtr data);

    [LibraryImport("user32", EntryPoint = "CloseClipboard")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();
}
