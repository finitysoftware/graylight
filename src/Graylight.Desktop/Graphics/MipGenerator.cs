using System.Numerics;
using Vortice;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Graylight.Desktop.Graphics;

// Direct3D 12 has no call for mip generation. It runs on the GPU because the pixels are only there: decoders
// write straight into write-combined upload memory, far too slow to read back.
sealed class MipGenerator : IDisposable
{
    readonly GraphicsDevice _graphics;
    readonly ID3D12PipelineState _state;
    readonly ID3D12DescriptorHeap _target; // One view, rewritten per level: OMSetRenderTargets copies it when recorded.

    public MipGenerator(GraphicsDevice graphics, ID3D12RootSignature rootSignature)
    {
        _graphics = graphics;
        _target = graphics.Device.CreateDescriptorHeap(
            new DescriptorHeapDescription(DescriptorHeapType.RenderTargetView, 1));
        _state = graphics.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
        {
            RootSignature = rootSignature,
            VertexShader = Shaders.Compile("VSWholeTarget", "vs_5_1"),
            PixelShader = Shaders.Compile("PSHalve", "ps_5_1"),
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RasterizerState = RasterizerDescription.CullNone,
            BlendState = BlendDescription.Opaque,
            DepthStencilState = DepthStencilDescription.None,
            SampleMask = uint.MaxValue,
            RenderTargetFormats = [GraphicsDevice.TextureFormat],
            SampleDescription = new SampleDescription(1, 0),
        });
    }

    public static int LevelCount(int width, int height) => BitOperations.Log2((uint)Math.Max(width, height)) + 1;

    // Level 0 comes filled and every level in CopyDest; all leave in PixelShaderResource. Each pass reads the
    // level above through a view of that level alone, since the others are not readable. The frame's pipeline,
    // target, viewport and scissor are left changed.
    public void Generate(ID3D12Resource texture, int width, int height, int levels)
    {
        ID3D12GraphicsCommandList commandList = _graphics.CommandList;
        commandList.SetPipelineState(_state);
        CpuDescriptorHandle target = _target.GetCPUDescriptorHandleForHeapStart();

        for (int level = 1; level < levels; level++)
        {
            commandList.ResourceBarrierTransition(
                texture, level == 1 ? ResourceStates.CopyDest : ResourceStates.RenderTarget,
                ResourceStates.PixelShaderResource, (uint)(level - 1));
            commandList.ResourceBarrierTransition(
                texture, ResourceStates.CopyDest, ResourceStates.RenderTarget, (uint)level);

            int source = _graphics.Srv.Allocate();
            _graphics.DeferRelease(null, source);
            _graphics.Srv.CreateView(source, texture, mostDetailedLevel: level - 1, levels: 1);
            _graphics.Device.CreateRenderTargetView(texture,
                new RenderTargetViewDescription
                {
                    Format = GraphicsDevice.TextureFormat,
                    ViewDimension = RenderTargetViewDimension.Texture2D,
                    Texture2D = new Texture2DRenderTargetView { MipSlice = (uint)level },
                },
                target);

            int levelWidth = Math.Max(1, width >> level), levelHeight = Math.Max(1, height >> level);
            commandList.OMSetRenderTargets(target);
            commandList.RSSetViewport(new Viewport(0, 0, levelWidth, levelHeight, 0f, 1f));
            commandList.RSSetScissorRect(new RawRect(0, 0, levelWidth, levelHeight));
            commandList.SetGraphicsRootDescriptorTable(QuadPipeline.TextureParameter, _graphics.Srv.GpuHandle(source));
            commandList.DrawInstanced(3, 1, 0, 0);
        }

        commandList.ResourceBarrierTransition(
            texture, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource, (uint)(levels - 1));
    }

    public void Dispose()
    {
        _state.Dispose();
        _target.Dispose();
    }
}
