using System.Runtime.CompilerServices;
using Vortice.Direct3D12;

namespace Graylight.Desktop.Graphics;

// Each frame in flight has its own region: the GPU may still read the previous frame's constants.
sealed unsafe class FrameConstants : IDisposable
{
    const int QuadsPerFrame = 256; // Far more than a frame draws: a strip across an 8K-wide window is about 120 thumbnails.
    const int SlotSize = 256; // A constant buffer view must be 256-byte aligned.

    readonly ID3D12Resource _buffer;
    readonly byte* _mapped;
    int _frameIndex;
    int _next;

    public FrameConstants(ID3D12Device device, int frameCount)
    {
        _buffer = UploadHeap.CreateMapped(device, (ulong)(SlotSize * QuadsPerFrame * frameCount), out void* mapped);
        _mapped = (byte*)mapped;
    }

    public void BeginFrame(int frameIndex)
    {
        _frameIndex = frameIndex;
        _next = 0;
    }

    public ulong Add(in ViewConstants constants)
    {
        if (_next == QuadsPerFrame) throw new InvalidOperationException("Too many quads in one frame");

        int offset = (_frameIndex * QuadsPerFrame + _next++) * SlotSize;
        Unsafe.Write(_mapped + offset, constants);
        return _buffer.GPUVirtualAddress + (ulong)offset;
    }

    public void Dispose()
    {
        _buffer.Unmap(0);
        _buffer.Dispose();
    }
}
