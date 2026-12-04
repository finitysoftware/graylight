using Vortice.Direct3D12;

namespace Graylight.Desktop.Graphics;

// The memory is write-combined: write its rows front to back and never read them.
sealed unsafe class UploadBuffer
{
    readonly ID3D12Resource _buffer;
    readonly PlacedSubresourceFootPrint _footprint;

    public IntPtr Mapped { get; }
    public uint RowPitch => _footprint.Footprint.RowPitch;

    // A whole pitch for every row, the last one included, so RowPitch times height is what a row writer may fill.
    public UploadBuffer(ID3D12Device device, ResourceDescription texture)
    {
        var footprints = new PlacedSubresourceFootPrint[1];
        device.GetCopyableFootprints(texture, 0, 1, 0, footprints, new uint[1], new ulong[1], out _);
        _footprint = footprints[0];

        _buffer = UploadHeap.CreateMapped(device, (ulong)RowPitch * texture.Height, out void* mapped);
        Mapped = (IntPtr)mapped;
    }

    public void CopyTo(ID3D12GraphicsCommandList commandList, ID3D12Resource texture)
        => commandList.CopyTextureRegion(new TextureCopyLocation(texture, 0), 0, 0, 0,
                                         new TextureCopyLocation(_buffer, _footprint));

    // The caller releases it once the GPU is done with it.
    public ID3D12Resource Detach()
    {
        _buffer.Unmap(0u);
        return _buffer;
    }
}
