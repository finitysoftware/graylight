using Graylight.Domain.Pixels;
using Vortice.Direct3D12;

namespace Graylight.Desktop.Graphics;

// A texture on its way to the GPU. Creating it, mapping its upload buffer and writing the pixels may happen on a worker
// thread, since D3D12 resource creation and Map are free-threaded; the render thread only records the copy and any
// mip passes.
sealed class StagingTexture
{
    readonly GraphicsDevice _graphics;
    readonly ID3D12Resource _texture;
    readonly UploadBuffer _upload;
    readonly int _levels;

    public int Width { get; }
    public int Height { get; }
    public IntPtr Mapped => _upload.Mapped;
    public uint RowPitch => _upload.RowPitch;

    // Mip levels are drawn into, so a mipmapped texture must allow render targets.
    public StagingTexture(GraphicsDevice graphics, int width, int height, bool mipmapped = false)
    {
        _graphics = graphics;
        _levels = mipmapped ? MipGenerator.LevelCount(width, height) : 1;
        ID3D12Device2 device = graphics.WaitForDevice();
        var description = ResourceDescription.Texture2D(
            GraphicsDevice.TextureFormat, (uint)width, (uint)height, 1, (ushort)_levels,
            flags: _levels > 1 ? ResourceFlags.AllowRenderTarget : ResourceFlags.None);
        _texture = device.CreateCommittedResource(
            new HeapProperties(HeapType.Default), HeapFlags.None, description, ResourceStates.CopyDest);
        _upload = new UploadBuffer(device, description);
        Width = width;
        Height = height;
    }

    // The pixels are tightly packed BGRA.
    public static ID3D12Resource UploadPixels(GraphicsDevice graphics, ReadOnlySpan<byte> pixels, int width, int height,
                                              int srvSlot)
    {
        var staging = new StagingTexture(graphics, width, height);
        BgraRows.Copy(pixels, width, height, staging.Mapped, staging.RowPitch);
        return staging.Upload(srvSlot);
    }

    // Destroys a texture whose copy was never recorded. The GPU has not seen it, so any thread may do this.
    public void Abandon()
    {
        _upload.Detach().Dispose();
        _texture.Dispose();
    }

    // Draws recorded afterwards on the same queue see the finished texture, so nothing waits for the GPU.
    public ID3D12Resource Upload(int srvSlot)
    {
        ID3D12GraphicsCommandList commandList = _graphics.CommandList;
        _upload.CopyTo(commandList, _texture);
        if (_levels > 1) _graphics.GenerateMips(_texture, Width, Height, _levels);
        else commandList.ResourceBarrierTransition(_texture, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        _graphics.DeferRelease(_upload.Detach());

        _graphics.Srv.CreateView(srvSlot, _texture, mostDetailedLevel: 0, _levels);
        return _texture;
    }
}
