using System.Runtime.InteropServices;

namespace Graylight.Infrastructure.Decoding.Native;

// LibRaw's C API (libraw.h, 0.21). Only functions are bound, never offsets into libraw_data_t, so a newer dll cannot
// silently read the wrong memory. raw_r.dll is the thread-safe build, from the Sdcb.LibRaw.runtime.win64 package.
static partial class LibRawNative
{
    const string Dll = "raw_r";

    public const int Success = 0;
    public const int CancelledByCallback = -100010; // From unpack and processing once the progress handler said stop.

    public const int ImageJpeg = 1;   // libraw_processed_image_t.type; the payload is a complete JPEG stream
    public const int ImageBitmap = 2; // the payload is interleaved pixels

    // The fixed part of libraw_processed_image_t; the payload follows it directly.
    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessedImageHeader
    {
        public int Type;
        public ushort Height;
        public ushort Width;
        public ushort Colors;
        public ushort Bits;
        public uint DataSize;
    }

    public const int ProcessedDataOffset = 16;

    [LibraryImport(Dll, EntryPoint = "libraw_init")]
    public static partial IntPtr Init(uint flags);

    [LibraryImport(Dll, EntryPoint = "libraw_open_wfile", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int OpenFile(IntPtr handle, string path);

    // Reads and decodes the sensor data.
    [LibraryImport(Dll, EntryPoint = "libraw_unpack")]
    public static partial int Unpack(IntPtr handle);

    // Extracts the largest embedded preview without touching the sensor data.
    [LibraryImport(Dll, EntryPoint = "libraw_unpack_thumb")]
    public static partial int UnpackThumb(IntPtr handle);

    // Demosaic, white balance and gamma; the result is already turned upright.
    [LibraryImport(Dll, EntryPoint = "libraw_dcraw_process")]
    public static partial int DcrawProcess(IntPtr handle);

    // Both return a libraw_processed_image_t* that ClearMem frees.
    [LibraryImport(Dll, EntryPoint = "libraw_dcraw_make_mem_image")]
    public static partial IntPtr MakeMemImage(IntPtr handle, out int errorCode);

    [LibraryImport(Dll, EntryPoint = "libraw_dcraw_make_mem_thumb")]
    public static partial IntPtr MakeMemThumb(IntPtr handle, out int errorCode);

    [LibraryImport(Dll, EntryPoint = "libraw_dcraw_clear_mem")]
    public static partial void ClearMem(IntPtr processedImage);

    [LibraryImport(Dll, EntryPoint = "libraw_close")]
    public static partial void Close(IntPtr handle);

    [LibraryImport(Dll, EntryPoint = "libraw_versionNumber")]
    public static partial int VersionNumber();

    [LibraryImport(Dll, EntryPoint = "libraw_strerror")]
    private static partial IntPtr StrErrorPtr(int errorCode);

    public static string StrError(int errorCode)
        => Marshal.PtrToStringAnsi(StrErrorPtr(errorCode)) ?? $"LibRaw error {errorCode}";

    // The sensor picture's size before it is turned upright; valid as soon as the file is open.
    [LibraryImport(Dll, EntryPoint = "libraw_get_iwidth")]
    public static partial int GetWidth(IntPtr handle);

    [LibraryImport(Dll, EntryPoint = "libraw_get_iheight")]
    public static partial int GetHeight(IntPtr handle);

    // The camera's white balance multiplier for channel 0..3; zero when it recorded none.
    [LibraryImport(Dll, EntryPoint = "libraw_get_cam_mul")]
    public static partial float GetCamMul(IntPtr handle, int index);

    [LibraryImport(Dll, EntryPoint = "libraw_set_user_mul")]
    public static partial void SetUserMul(IntPtr handle, int index, float value);

    // The handler runs between stages of unpacking and processing, on their thread, with `data`, the stage and its
    // progress; a nonzero return stops the work. Nothing is asked within a stage, and interpolation, the longest
    // stage, is about half of a demosaic.
    [LibraryImport(Dll, EntryPoint = "libraw_set_progress_handler")]
    public static unsafe partial void SetProgressHandler(
        IntPtr handle, delegate* unmanaged[Cdecl]<IntPtr, int, int, int, int> handler, IntPtr data);
}
