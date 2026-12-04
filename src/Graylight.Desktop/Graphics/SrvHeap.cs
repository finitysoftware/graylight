using Vortice.Direct3D12;

namespace Graylight.Desktop.Graphics;

sealed class SrvHeap : IDisposable
{
    public const int Capacity = 256;

    readonly ID3D12Device _device;
    readonly ID3D12DescriptorHeap _heap;
    readonly int _descriptorSize;
    readonly bool[] _used = new bool[Capacity];

    public SrvHeap(ID3D12Device device)
    {
        const DescriptorHeapType type = DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView;
        _device = device;
        _heap = device.CreateDescriptorHeap(new DescriptorHeapDescription(type, Capacity, DescriptorHeapFlags.ShaderVisible));
        _descriptorSize = (int)device.GetDescriptorHandleIncrementSize(type);
    }

    public ID3D12DescriptorHeap Heap => _heap;

    public int Allocate()
    {
        int slot = Array.IndexOf(_used, false);
        if (slot < 0) throw new InvalidOperationException("Out of SRV slots");
        _used[slot] = true;
        return slot;
    }

    public void Free(int slot) => _used[slot] = false;

    public void CreateView(int slot, ID3D12Resource texture, int mostDetailedLevel, int levels)
        => _device.CreateShaderResourceView(texture,
            new ShaderResourceViewDescription
            {
                Format = GraphicsDevice.TextureFormat,
                ViewDimension = ShaderResourceViewDimension.Texture2D,
                Shader4ComponentMapping = ShaderComponentMapping.Default,
                Texture2D = new Texture2DShaderResourceView
                {
                    MostDetailedMip = (uint)mostDetailedLevel,
                    MipLevels = (uint)levels,
                },
            },
            _heap.GetCPUDescriptorHandleForHeapStart() + slot * _descriptorSize);

    public GpuDescriptorHandle GpuHandle(int slot) => _heap.GetGPUDescriptorHandleForHeapStart() + slot * _descriptorSize;

    public void Dispose() => _heap.Dispose();
}
