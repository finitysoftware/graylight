using Vortice.Direct3D12;

namespace Graylight.Desktop.Graphics;

// The copy is recorded after the frame's draws; the pixels can be read once the GPU has finished it.
sealed unsafe class FrameCopy : IDisposable
{
    readonly ID3D12Resource _readback;
    readonly int _rowPitch;

    public FrameCopy(ID3D12Device device, ID3D12GraphicsCommandList commands, ID3D12Resource target)
    {
        var layouts = new PlacedSubresourceFootPrint[1];
        device.GetCopyableFootprints(target.Description, 0, 1, 0, layouts, new uint[1], new ulong[1], out ulong size);
        _rowPitch = (int)layouts[0].Footprint.RowPitch;
        _readback = device.CreateCommittedResource(
            new HeapProperties(HeapType.Readback), HeapFlags.None,
            ResourceDescription.Buffer(size), ResourceStates.CopyDest);

        commands.ResourceBarrierTransition(target, ResourceStates.RenderTarget, ResourceStates.CopySource);
        commands.CopyTextureRegion(new TextureCopyLocation(_readback, layouts[0]), 0, 0, 0,
                                   new TextureCopyLocation(target, 0));
        commands.ResourceBarrierTransition(target, ResourceStates.CopySource, ResourceStates.RenderTarget);
    }

    // Top row first, in the frame buffer's channel order.
    public byte[] Pixels(int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        void* mapped;
        _readback.Map(0u, &mapped);
        for (int y = 0; y < height; y++)
            new ReadOnlySpan<byte>((byte*)mapped + (long)y * _rowPitch, width * 4).CopyTo(pixels.AsSpan(y * width * 4));
        _readback.Unmap(0u);
        return pixels;
    }

    public void Dispose() => _readback.Dispose();
}
