using System.Numerics;
using Vortice.Direct3D12;
using Vortice.DirectComposition;
using Vortice.DXGI;

namespace Graylight.Desktop.Graphics;

// Where finished frames go. A composition swap chain with premultiplied alpha sits in a DirectComposition tree, so DWM
// blends every pixel with the desktop; a flip-model swap chain bound to the window would always be opaque.
// The stage is a second window that stays put while the viewer's window changes its rectangle. A new rectangle and a
// frame reach the screen separately with no reliable timing, but a tree change, and a frame with its shift, each land
// as one. So while the window changes the picture is shown through the stage, and frames are shifted by as much as the
// window moves: each step leaves the picture where it is on screen, whenever it lands.
sealed class Presentation : IDisposable
{
    readonly ID3D12Device _device;
    readonly Format _format;
    readonly IDCompositionDevice _compositionDevice;
    readonly IDCompositionTarget _compositionTarget;
    readonly IDCompositionTarget _stageTarget;
    readonly IDCompositionVisual _compositionVisual;

    Vector2 _shift, _inWindow; // Frames' translation in the visual, and the visual's offset that cancels it in the window.

    readonly ID3D12Resource[] _targets = new ID3D12Resource[GraphicsDevice.FrameCount];
    readonly ID3D12DescriptorHeap _targetViews;
    readonly int _targetViewSize;

    IDXGISwapChain3 SwapChain { get; }

    public int BufferWidth { get; private set; } // The swap chain's buffers may be larger than the window; see Grow.
    public int BufferHeight { get; private set; }

    // DirectComposition gets no IDXGIDevice: D3D12 exposes none, and hosting swap chain content needs none.
    public Presentation(IDXGIFactory4 factory, ID3D12Device device, ID3D12CommandQueue queue, Format format,
                        IntPtr hwnd, IntPtr stage, int width, int height)
    {
        _device = device;
        _format = format;

        using (IDXGISwapChain1 swapChain = factory.CreateSwapChainForComposition(queue, new SwapChainDescription1
        {
            Width = (uint)width,
            Height = (uint)height,
            Format = format,
            BufferCount = GraphicsDevice.FrameCount,
            BufferUsage = Usage.RenderTargetOutput,
            SwapEffect = SwapEffect.FlipDiscard,
            SampleDescription = new SampleDescription(1, 0),
            Scaling = Scaling.Stretch, // the only scaling a composition swap chain accepts
            AlphaMode = AlphaMode.Premultiplied,
        }, null))
        {
            SwapChain = swapChain.QueryInterface<IDXGISwapChain3>();
        }
        BufferWidth = width;
        BufferHeight = height;

        _compositionDevice = DComp.DCompositionCreateDevice2<IDCompositionDevice>(null!);
        _compositionDevice.CreateTargetForHwnd(hwnd, false, out _compositionTarget).CheckError();
        _compositionDevice.CreateTargetForHwnd(stage, false, out _stageTarget).CheckError();
        _compositionVisual = _compositionDevice.CreateVisual();
        _compositionVisual.SetContent(SwapChain).CheckError();
        _compositionTarget.SetRoot(_compositionVisual).CheckError();
        _compositionDevice.Commit().CheckError();

        _targetViews = device.CreateDescriptorHeap(
            new DescriptorHeapDescription(DescriptorHeapType.RenderTargetView, GraphicsDevice.FrameCount));
        _targetViewSize = (int)device.GetDescriptorHandleIncrementSize(DescriptorHeapType.RenderTargetView);
        CreateTargets();
    }

    public int FrameIndex => (int)SwapChain.CurrentBackBufferIndex;

    public ID3D12Resource Target(int frameIndex) => _targets[frameIndex];

    public CpuDescriptorHandle TargetView(int frameIndex)
        => _targetViews.GetCPUDescriptorHandleForHeapStart() + frameIndex * _targetViewSize;

    // Sync interval 0: DWM composes a composition swap chain at its own pace, so nothing can tear, while Present(1)
    // would hold this thread until vblank and away from the message pump. The render loop paces frames itself with
    // DwmFlush.
    public void Present() => SwapChain.Present(0, PresentFlags.None);

    // Moves the visual to the stage without moving it on screen; (x, y) is the window's corner in the stage.
    public void ShowThroughStage(int x, int y)
    {
        _compositionTarget.SetRoot(null!).CheckError();
        PlaceVisual(new Vector2(x, y) + _inWindow);
        _stageTarget.SetRoot(_compositionVisual).CheckError();
        _compositionDevice.Commit().CheckError();
    }

    // Offsets frames from the next one presented on by as much as the window moves, so what they draw stays put on
    // screen.
    public void ShiftFrames(int dx, int dy)
    {
        _shift += new Vector2(dx, dy);
        SwapChain.MatrixTransform = Matrix3x2.CreateTranslation(_shift);
    }

    // Moves the visual back into the window, offset against the frames' shift so frames sit in the window's corner.
    public void ShowInWindow()
    {
        _inWindow = -_shift;
        _stageTarget.SetRoot(null!).CheckError();
        PlaceVisual(_inWindow);
        _compositionTarget.SetRoot(_compositionVisual).CheckError();
        _compositionDevice.Commit().CheckError();
    }

    void PlaceVisual(Vector2 at)
    {
        _compositionVisual.SetOffsetX(at.X).CheckError();
        _compositionVisual.SetOffsetY(at.Y).CheckError();
    }

    public bool Holds(int width, int height) => width <= BufferWidth && height <= BufferHeight;

    // Grows the buffers to at least this size; the GPU must have finished every frame drawn into them. They never
    // shrink: a buffer larger than the window is valid because the window clips it, and not reallocating on the way
    // down avoids the composition between old buffers discarded and new frame presented, where DWM shows an empty
    // window. Steps of 256 px make a run of small increases cost one reallocation.
    public void Grow(int width, int height)
    {
        int newWidth = width > BufferWidth ? (width + 255) & ~255 : BufferWidth;
        int newHeight = height > BufferHeight ? (height + 255) & ~255 : BufferHeight;

        foreach (ID3D12Resource target in _targets) target.Dispose();
        SwapChain.ResizeBuffers(GraphicsDevice.FrameCount, (uint)newWidth, (uint)newHeight, _format,
                                SwapChainFlags.None);
        CreateTargets();
        BufferWidth = newWidth;
        BufferHeight = newHeight;
    }

    void CreateTargets()
    {
        for (int i = 0; i < _targets.Length; i++)
        {
            _targets[i] = SwapChain.GetBuffer<ID3D12Resource>((uint)i);
            _device.CreateRenderTargetView(_targets[i], null, TargetView(i));
        }
    }

    // The composition tree goes before the swap chain: its visual holds a reference to it.
    public void Dispose()
    {
        foreach (ID3D12Resource target in _targets) target.Dispose();
        _targetViews.Dispose();
        _compositionVisual.Dispose();
        _stageTarget.Dispose();
        _compositionTarget.Dispose();
        _compositionDevice.Dispose();
        SwapChain.Dispose();
    }
}
