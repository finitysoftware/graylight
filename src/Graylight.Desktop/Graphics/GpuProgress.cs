using Vortice.Direct3D12;

namespace Graylight.Desktop.Graphics;

// How far the GPU has got: a fence value is signalled behind each batch of work. What an earlier batch may still use is
// released once its value has passed, so steady-state cleanup never blocks the CPU on the GPU. Render thread only.
sealed class GpuProgress(ID3D12Device device, ID3D12CommandQueue queue, SrvHeap srv) : IDisposable
{
    readonly ID3D12Fence _fence = device.CreateFence(0);
    readonly AutoResetEvent _fenceEvent = new(false);
    ulong _nextFenceValue = 1;
    readonly Queue<(ulong Fence, ID3D12Resource? Resource, int SrvSlot)> _deferred = new();

    // Releases the resource, and frees its slot, once the GPU has finished everything submitted so far.
    public void DeferRelease(ID3D12Resource? resource, int srvSlot)
        => _deferred.Enqueue((_nextFenceValue, resource, srvSlot));

    public ulong Signal()
    {
        ulong value = _nextFenceValue++;
        queue.Signal(_fence, value);
        return value;
    }

    public void WaitFor(ulong fenceValue)
    {
        if (_fence.CompletedValue >= fenceValue) return;
        _fence.SetEventOnCompletion(fenceValue, _fenceEvent);
        _fenceEvent.WaitOne();
    }

    public void WaitForAll()
    {
        WaitFor(Signal());
        ReleaseCompleted();
    }

    public void ReleaseCompleted()
    {
        ulong completed = _fence.CompletedValue;
        while (_deferred.Count > 0 && _deferred.Peek().Fence <= completed)
        {
            var (_, resource, srvSlot) = _deferred.Dequeue();
            resource?.Dispose();
            if (srvSlot >= 0) srv.Free(srvSlot);
        }
    }

    public void Dispose()
    {
        _fence.Dispose();
        _fenceEvent.Dispose();
    }
}
