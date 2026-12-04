using System.Numerics;
using System.Runtime.InteropServices;
using Graylight.Domain.Colour;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.Direct3D12.Debug;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Graylight.Desktop.Graphics;

// Render thread only, except WaitForDevice and PrepareMonitor.
sealed class GraphicsDevice : IDisposable
{
    public const int FrameCount = 2;
    const Format BackBufferFormat = Format.R8G8B8A8_UNorm;
    public const Format TextureFormat = Format.B8G8R8A8_UNorm; // What every decoder produces, so pixels upload as they are.
    public const float BackdropAlpha = 0.65f; // How dark the window is wherever no image covers it.

    public ID3D12Device2 Device { get; private set; } = null!;
    readonly ManualResetEventSlim _deviceCreated = new();
    public SrvHeap Srv { get; private set; } = null!;
    public ID3D12GraphicsCommandList CommandList { get; private set; } = null!;
    public bool IsWarp { get; private set; }

    public int BufferWidth => _presentation.BufferWidth;
    public int BufferHeight => _presentation.BufferHeight;

    public bool ClearTransparent { get; set; } // Instead of the backdrop, while the window is parked larger than it appears.
    public float FrameOpacity { get; set; } = 1f;

    int _whiteSrvSlot; // A 1×1 white texture, bound for solid-colour quads.
    ID3D12CommandQueue _queue = null!;
    Presentation _presentation = null!;
    GpuProgress _gpu = null!;
    QuadPipeline _pipeline = null!;
    MipGenerator _mips = null!;
    FrameConstants _constants = null!;
    PreparedMonitor? _monitor; // Null for an sRGB monitor.
    ID3D12Resource _whiteTexture = null!;

    readonly ID3D12CommandAllocator[] _allocators = new ID3D12CommandAllocator[FrameCount];
    readonly ulong[] _frameFenceValues = new ulong[FrameCount]; // What the GPU must finish before each buffer is reused.
    int _frameIndex;

    Viewport _viewport; // The last viewport and scissor, restored after mip generation draws into a texture.
    RawRect _scissor;

    public void Init(IntPtr hwnd, IntPtr stage, int width, int height)
    {
#if DEBUG
        if (D3D12.D3D12GetDebugInterface(out ID3D12Debug? debug).Success)
        {
            debug?.EnableDebugLayer();
            debug?.Dispose();
        }
#endif
        using var factory = DXGI.CreateDXGIFactory2<IDXGIFactory4>(false);
        Device = CreateDevice(factory);
        _deviceCreated.Set();
        _queue = Device.CreateCommandQueue(new CommandQueueDescription(CommandListType.Direct));

        _presentation = new Presentation(factory, Device, _queue, BackBufferFormat, hwnd, stage, width, height);
        _frameIndex = _presentation.FrameIndex;

        for (int i = 0; i < FrameCount; i++)
            _allocators[i] = Device.CreateCommandAllocator(CommandListType.Direct);
        CommandList = Device.CreateCommandList<ID3D12GraphicsCommandList>(0, CommandListType.Direct, _allocators[0]);
        CommandList.Close();

        Srv = new SrvHeap(Device);
        _gpu = new GpuProgress(Device, _queue, Srv);
        _pipeline = new QuadPipeline(Device, BackBufferFormat);
        _mips = new MipGenerator(this, _pipeline.RootSignature);
        _constants = new FrameConstants(Device, FrameCount);
        CreateWhiteTexture();
    }

    // Feature level 11_0 is all this needs, which lets older GPUs in. Without a hardware adapter WARP, the software
    // rasterizer that ships with Windows, takes over: slow, but the viewer runs.
    ID3D12Device2 CreateDevice(IDXGIFactory4 factory)
    {
        for (uint i = 0; factory.EnumAdapters1(i, out IDXGIAdapter1? adapter).Success; i++)
        {
            using (adapter)
            {
                if ((adapter.Description1.Flags & AdapterFlags.Software) == 0
                    && D3D12.D3D12CreateDevice(adapter, FeatureLevel.Level_11_0, out ID3D12Device2? device).Success)
                {
                    return device!;
                }
            }
        }

        using IDXGIAdapter warp = factory.EnumWarpAdapter<IDXGIAdapter>();
        if (D3D12.D3D12CreateDevice(warp, FeatureLevel.Level_11_0, out ID3D12Device2? software).Failure)
            throw new NotSupportedException("This PC does not support Direct3D 12.");
        IsWarp = true;
        return software!;
    }

    void CreateWhiteTexture()
    {
        _whiteSrvSlot = Srv.Allocate();
        var staging = new StagingTexture(this, 1, 1);
        Marshal.WriteInt32(staging.Mapped, -1);

        _allocators[0].Reset();
        CommandList.Reset(_allocators[0]);
        _whiteTexture = staging.Upload(_whiteSrvSlot);
        CommandList.Close();
        _queue.ExecuteCommandList(CommandList);
        WaitForGpu();
    }

    // The device for a worker thread. At launch the first decode starts before Init so the two overlap, and may get
    // here before the device exists.
    public ID3D12Device2 WaitForDevice()
    {
        _deviceCreated.Wait();
        return Device;
    }

    public void BeginFrame()
    {
        _gpu.ReleaseCompleted();

        ID3D12CommandAllocator allocator = _allocators[_frameIndex];
        allocator.Reset();
        CommandList.Reset(allocator, State);
        _constants.BeginFrame(_frameIndex);

        CommandList.ResourceBarrierTransition(
            _presentation.Target(_frameIndex), ResourceStates.Present, ResourceStates.RenderTarget);
        CommandList.OMSetRenderTargets(FrameTarget);
        CommandList.ClearRenderTargetView(FrameTarget, new Color4(0f, 0f, 0f, ClearTransparent ? 0f : BackdropAlpha));

        _pipeline.Bind(CommandList);
        if (_monitor is not null)
            CommandList.SetGraphicsRootConstantBufferView(QuadPipeline.MonitorConstantsParameter,
                                                          _monitor.Constants.GPUVirtualAddress);
        CommandList.SetDescriptorHeaps(1, [Srv.Heap]);
    }

    public void EndFrame()
    {
        CommandList.ResourceBarrierTransition(
            _presentation.Target(_frameIndex), ResourceStates.RenderTarget, ResourceStates.Present);
        CommandList.Close();
        _queue.ExecuteCommandList(CommandList);
        _presentation.Present();

        _frameFenceValues[_frameIndex] = _gpu.Signal();
        _frameIndex = _presentation.FrameIndex;
        _gpu.WaitFor(_frameFenceValues[_frameIndex]);
    }

    // Waits for the GPU. The pixels are RGBA with premultiplied alpha.
    public byte[] EndFrameAndRead(int width, int height)
    {
        using var copy = new FrameCopy(Device, CommandList, _presentation.Target(_frameIndex));
        EndFrame();
        WaitForGpu();
        return copy.Pixels(width, height);
    }

    CpuDescriptorHandle FrameTarget => _presentation.TargetView(_frameIndex);

    // The mip passes draw into the texture, so the frame's state is restored afterwards.
    public void GenerateMips(ID3D12Resource texture, int width, int height, int levels)
    {
        _mips.Generate(texture, width, height, levels);

        CommandList.SetPipelineState(State);
        CommandList.OMSetRenderTargets(FrameTarget);
        CommandList.RSSetViewport(_viewport);
        CommandList.RSSetScissorRect(_scissor);
    }

    // Any thread may call this once the device exists, so the render thread does not stall on a shader
    // compile. Null for an sRGB monitor.
    public PreparedMonitor? PrepareMonitor(DisplayTransform? monitor)
        => monitor is null ? null : new PreparedMonitor(_pipeline.MonitorState, MonitorConstants.Create(Device, monitor));

    // Null is sRGB. The previous monitor's constants are released late: an unfinished frame may still read them.
    public void ShowOnMonitor(PreparedMonitor? monitor)
    {
        DeferRelease(_monitor?.Constants);
        _monitor = monitor;
    }

    ID3D12PipelineState State => _monitor?.State ?? _pipeline.State;

    public void DrawQuad(int srvSlot, ViewConstants constants)
    {
        constants.Opacity *= FrameOpacity;
        CommandList.SetGraphicsRootDescriptorTable(QuadPipeline.TextureParameter, Srv.GpuHandle(srvSlot));
        CommandList.SetGraphicsRootConstantBufferView(QuadPipeline.ViewConstantsParameter, _constants.Add(constants));
        CommandList.DrawInstanced(4, 1, 0, 0);
    }

    public void DrawSolid(ViewConstants constants, Vector4 color)
    {
        constants.TintColor = color;
        DrawQuad(_whiteSrvSlot, constants);
    }

    public void SetViewportAndScissor(float x, float y, float width, float height)
    {
        _viewport = new Viewport(x, y, width, height, 0f, 1f);
        CommandList.RSSetViewport(_viewport);
        SetScissor((int)x, (int)y, (int)width, (int)height);
    }

    public void SetScissor(int x, int y, int width, int height)
    {
        _scissor = new RawRect(x, y, x + width, y + height);
        CommandList.RSSetScissorRect(_scissor);
    }

    // Never shrinks; see Presentation.Grow.
    public void Resize(int width, int height)
    {
        if (_presentation.Holds(width, height)) return;

        WaitForGpu();
        _presentation.Grow(width, height);
        _frameIndex = _presentation.FrameIndex;
    }

    public void ShowThroughStage(int x, int y) => _presentation.ShowThroughStage(x, y);

    public void ShiftFrames(int dx, int dy) => _presentation.ShiftFrames(dx, dy);

    public void ShowInWindow() => _presentation.ShowInWindow();

    // Released only once the GPU has finished everything submitted so far.
    public void DeferRelease(ID3D12Resource? resource, int srvSlot = -1) => _gpu.DeferRelease(resource, srvSlot);

    public void WaitForGpu() => _gpu.WaitForAll();

    // Waits for the GPU first, which also releases everything that was deferred.
    public void Dispose()
    {
        WaitForGpu();

        _whiteTexture.Dispose();
        _monitor?.Constants.Dispose();
        _constants.Dispose();
        _mips.Dispose();
        _pipeline.Dispose();
        Srv.Dispose();
        CommandList.Dispose();
        foreach (ID3D12CommandAllocator allocator in _allocators) allocator.Dispose();
        _gpu.Dispose();
        _presentation.Dispose();
        _queue.Dispose();
        Device.Dispose();
        _deviceCreated.Dispose();
    }
}
