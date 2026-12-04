using System.Runtime.CompilerServices;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Graylight.Desktop.Graphics;

// Two pipeline states that differ only in the pixel shader: colours as they are, or converted for a monitor
// that is not sRGB.
sealed class QuadPipeline : IDisposable
{
    readonly ID3D12RootSignature _rootSignature;
    readonly ID3D12PipelineState _state;
    readonly Lazy<ID3D12PipelineState> _monitorState;
    readonly ID3D12Resource _vertexBuffer;
    readonly VertexBufferView _vertexBufferView;

    public QuadPipeline(ID3D12Device device, Format renderTargetFormat)
    {
        _rootSignature = CreateRootSignature(device);
        _state = CreateState(device, _rootSignature, renderTargetFormat, "PSMain");
        _monitorState = new(() => CreateState(device, _rootSignature, renderTargetFormat, "PSForMonitor"));
        _vertexBuffer = CreateQuad(device, out _vertexBufferView);
    }

    public ID3D12PipelineState State => _state;
    public ID3D12PipelineState MonitorState => _monitorState.Value; // Compiled on first need: most monitors are sRGB.
    public ID3D12RootSignature RootSignature => _rootSignature;

    public void Bind(ID3D12GraphicsCommandList commandList)
    {
        commandList.SetGraphicsRootSignature(_rootSignature);
        commandList.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
        commandList.IASetVertexBuffers(0, _vertexBufferView);
    }

    public const int TextureParameter = 0;
    public const int ViewConstantsParameter = 1;
    public const int MonitorConstantsParameter = 2; // Bound once a frame, only for a monitor that is not sRGB.

    // The sampler is trilinear. Anisotropic filtering would buy nothing: every quad faces the screen squarely, so a
    // pixel never covers a stretched patch of the texture.
    static ID3D12RootSignature CreateRootSignature(ID3D12Device device)
    {
        var parameters = new RootParameter1[]
        {
            new(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 0)),
                ShaderVisibility.Pixel),
            new(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.All),
            new(RootParameterType.ConstantBufferView, new RootDescriptor1(1, 0), ShaderVisibility.Pixel),
        };

        var sampler = new StaticSamplerDescription(ShaderVisibility.Pixel, 0, 0)
        {
            Filter = Filter.MinMagMipLinear,
            MaxAnisotropy = 1,
            AddressU = TextureAddressMode.Clamp,
            AddressV = TextureAddressMode.Clamp,
            AddressW = TextureAddressMode.Clamp,
            ComparisonFunction = ComparisonFunction.Never,
            MinLOD = 0,
            MaxLOD = float.MaxValue,
        };

        return device.CreateRootSignature(new VersionedRootSignatureDescription(new RootSignatureDescription1(
            RootSignatureFlags.AllowInputAssemblerInputLayout, parameters, [sampler])));
    }

    // Blends premultiplied alpha over the target, the alpha channel included: DWM reads it to blend the window with
    // the desktop.
    static ID3D12PipelineState CreateState(ID3D12Device device, ID3D12RootSignature rootSignature,
                                           Format renderTargetFormat, string pixelShader)
    {
        var inputLayout = new InputElementDescription[]
        {
            new("POSITION", 0, Format.R32G32_Float, 0, 0, InputClassification.PerVertexData, 0),
            new("TEXCOORD", 0, Format.R32G32_Float, 8, 0, InputClassification.PerVertexData, 0),
        };

        return device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
        {
            RootSignature = rootSignature,
            VertexShader = Shaders.Compile("VSMain", "vs_5_1"),
            PixelShader = Shaders.Compile(pixelShader, "ps_5_1"),
            InputLayout = new InputLayoutDescription(inputLayout),
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RasterizerState = RasterizerDescription.CullNone,
            BlendState = new BlendDescription(Blend.One, Blend.InverseSourceAlpha, Blend.One, Blend.InverseSourceAlpha),
            DepthStencilState = DepthStencilDescription.None,
            SampleMask = uint.MaxValue,
            RenderTargetFormats = [renderTargetFormat],
            SampleDescription = new SampleDescription(1, 0),
        });
    }

    static ID3D12Resource CreateQuad(ID3D12Device device, out VertexBufferView view)
    {
        ReadOnlySpan<Vertex> vertices =
        [
            new(-1, -1, 0, 1),
            new(-1, 1, 0, 0),
            new(1, -1, 1, 1),
            new(1, 1, 1, 0),
        ];
        ID3D12Resource buffer = UploadHeap.CreateFilled(device, vertices);

        int vertexSize = Unsafe.SizeOf<Vertex>();
        view = new VertexBufferView(buffer.GPUVirtualAddress, (uint)(vertexSize * vertices.Length), (uint)vertexSize);
        return buffer;
    }

    public void Dispose()
    {
        _vertexBuffer.Dispose();
        if (_monitorState.IsValueCreated) _monitorState.Value.Dispose();
        _state.Dispose();
        _rootSignature.Dispose();
    }
}
