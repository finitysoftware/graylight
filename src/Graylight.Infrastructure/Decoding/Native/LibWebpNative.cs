using System.Runtime.InteropServices;

namespace Graylight.Infrastructure.Decoding.Native;

// libwebp's C API: the simple decoder (decode.h) for stills and WebPAnimDecoder (demux.h) for animations. The advanced
// decoder is unbound on purpose: its config struct changes layout between releases. The dlls come from the
// Imazen.WebP.NativeRuntime.win-x64 package.
static unsafe partial class LibWebpNative
{
    const string Dll = "libwebp";
    const string DemuxDll = "libwebpdemux";

    public const int DemuxAbiVersion = 0x0107; // WEBP_DEMUX_ABI_VERSION; a dll built for another fails the Internal calls.

    public const int ModeBgra = 3; // MODE_BGRA: straight alpha, like every other decoder here.

    [LibraryImport(Dll, EntryPoint = "WebPGetDecoderVersion")]
    public static partial int GetDecoderVersion();

    // Reads the dimensions from the header alone. Zero on failure.
    [LibraryImport(Dll, EntryPoint = "WebPGetInfo")]
    public static partial int GetInfo(byte* data, nuint dataSize, out int width, out int height);

    // Null on failure, and for an animated file.
    [LibraryImport(Dll, EntryPoint = "WebPDecodeBGRAInto")]
    public static partial byte* DecodeBgraInto(byte* data, nuint dataSize,
                                               byte* outputBuffer, nuint outputBufferSize, int outputStride);

    [LibraryImport(DemuxDll, EntryPoint = "WebPGetDemuxVersion")]
    public static partial int GetDemuxVersion();

    // WebPData: the file bytes, which the demuxer reads lazily, so they must outlive the decoder.
    [StructLayout(LayoutKind.Sequential)]
    public struct WebPData
    {
        public byte* Bytes;
        public nuint Size;
    }

    // WebPAnimDecoderOptions
    [StructLayout(LayoutKind.Sequential)]
    public struct AnimDecoderOptions
    {
        public int ColorMode;
        public int UseThreads;
        public fixed uint Padding[7];
    }

    // WebPAnimInfo. The canvas size is the size of every composited frame.
    [StructLayout(LayoutKind.Sequential)]
    public struct AnimInfo
    {
        public uint CanvasWidth;
        public uint CanvasHeight;
        public uint LoopCount;
        public uint BgColor;
        public uint FrameCount;
        public fixed uint Padding[4];
    }

    [LibraryImport(DemuxDll, EntryPoint = "WebPAnimDecoderOptionsInitInternal")]
    public static partial int AnimDecoderOptionsInit(ref AnimDecoderOptions options, int abiVersion);

    [LibraryImport(DemuxDll, EntryPoint = "WebPAnimDecoderNewInternal")]
    public static partial IntPtr AnimDecoderNew(in WebPData data, in AnimDecoderOptions options, int abiVersion);

    [LibraryImport(DemuxDll, EntryPoint = "WebPAnimDecoderGetInfo")]
    public static partial int AnimDecoderGetInfo(IntPtr decoder, out AnimInfo info);

    // The next composited frame, stride width × 4, in memory the decoder owns until the next call. The timestamp is
    // the frame's end in milliseconds from the start. Zero when no frame is left.
    [LibraryImport(DemuxDll, EntryPoint = "WebPAnimDecoderGetNext")]
    public static partial int AnimDecoderGetNext(IntPtr decoder, out byte* buffer, out int timestampMs);

    [LibraryImport(DemuxDll, EntryPoint = "WebPAnimDecoderReset")]
    public static partial void AnimDecoderReset(IntPtr decoder);

    [LibraryImport(DemuxDll, EntryPoint = "WebPAnimDecoderDelete")]
    public static partial void AnimDecoderDelete(IntPtr decoder);
}
