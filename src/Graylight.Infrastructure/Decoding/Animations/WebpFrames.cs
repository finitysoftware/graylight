using System.Runtime.InteropServices;
using Graylight.Domain.Pixels;
using Graylight.Infrastructure.Decoding.Native;

namespace Graylight.Infrastructure.Decoding.Animations;

// Animated WebP frames, composited by libwebp. Its decoder is strictly sequential: starting over is Reset and replay.
sealed unsafe class WebpFrames : IFrameSource
{
    readonly int _width, _height;
    readonly IntPtr _decoder;
    readonly void* _fileBytes; // Native memory: the decoder keeps pointers into it for as long as it lives.
    int _lastStatedEndMs;

    WebpFrames(IntPtr decoder, void* fileBytes, int width, int height)
    {
        _decoder = decoder;
        _fileBytes = fileBytes;
        _width = width;
        _height = height;
    }

    // Null when the bytes are not a WebP animation, or the demux library does not match the version bound here.
    public static Animation? TryOpen(byte[] fileBytes)
    {
        var options = default(LibWebpNative.AnimDecoderOptions);
        if (LibWebpNative.AnimDecoderOptionsInit(ref options, LibWebpNative.DemuxAbiVersion) == 0) return null;
        options.ColorMode = LibWebpNative.ModeBgra;
        options.UseThreads = 1;

        void* native = NativeMemory.Alloc((nuint)fileBytes.Length);
        fileBytes.CopyTo(new Span<byte>(native, fileBytes.Length));
        var data = new LibWebpNative.WebPData { Bytes = (byte*)native, Size = (nuint)fileBytes.Length };

        IntPtr decoder = LibWebpNative.AnimDecoderNew(in data, in options, LibWebpNative.DemuxAbiVersion);
        if (decoder != IntPtr.Zero
            && LibWebpNative.AnimDecoderGetInfo(decoder, out var info) != 0
            && info is { CanvasWidth: > 0, CanvasHeight: > 0, FrameCount: > 0 })
        {
            int width = (int)info.CanvasWidth, height = (int)info.CanvasHeight;
            return new Animation(width, height, (int)info.FrameCount,
                                 new WebpFrames(decoder, native, width, height));
        }

        if (decoder != IntPtr.Zero) LibWebpNative.AnimDecoderDelete(decoder);
        NativeMemory.Free(native);
        return null;
    }

    // The demuxer reports where a frame ends, counted from the animation's start, so the duration is a difference.
    public bool TryDecodeNext(IntPtr destination, uint rowPitch, out int statedDurationMs)
    {
        statedDurationMs = 0;

        if (LibWebpNative.AnimDecoderGetNext(_decoder, out byte* canvas, out int statedEndMs) == 0) return false;

        BgraRows.Copy(new ReadOnlySpan<byte>(canvas, _width * 4 * _height), _width, _height, destination, rowPitch);

        statedDurationMs = statedEndMs - _lastStatedEndMs;
        _lastStatedEndMs = statedEndMs;
        return true;
    }

    public void Rewind()
    {
        LibWebpNative.AnimDecoderReset(_decoder);
        _lastStatedEndMs = 0;
    }

    public void Dispose()
    {
        LibWebpNative.AnimDecoderDelete(_decoder);
        NativeMemory.Free(_fileBytes);
    }
}
