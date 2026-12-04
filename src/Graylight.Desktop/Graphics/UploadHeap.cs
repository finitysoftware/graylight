using Vortice.Direct3D12;

namespace Graylight.Desktop.Graphics;

static unsafe class UploadHeap
{
    public static ID3D12Resource CreateMapped(ID3D12Device device, ulong size, out void* mapped)
    {
        ID3D12Resource buffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload), HeapFlags.None, ResourceDescription.Buffer(size),
            ResourceStates.GenericRead);

        void* address;
        buffer.Map(0u, &address);
        mapped = address;
        return buffer;
    }

    public static ID3D12Resource CreateFilled<T>(ID3D12Device device, ReadOnlySpan<T> values) where T : unmanaged
    {
        ID3D12Resource buffer = CreateMapped(device, (ulong)(values.Length * sizeof(T)), out void* mapped);
        values.CopyTo(new Span<T>(mapped, values.Length));
        buffer.Unmap(0u);
        return buffer;
    }
}
