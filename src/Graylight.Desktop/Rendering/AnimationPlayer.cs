using Graylight.Desktop.Graphics;
using Graylight.Infrastructure.Decoding.Animations;
using Vortice.Direct3D12;

namespace Graylight.Desktop.Rendering;

// Refills the texture that already shows the first frame; every frame has the canvas size. Each frame in
// flight has its own upload buffer, so the GPU has finished reading one before it comes round again. A restart of
// the cycle moves the clock's start forward by exactly one cycle, so playback does not drift.
sealed class AnimationPlayer
{
    readonly GraphicsDevice _graphics;
    readonly Animation _animation;
    readonly ID3D12Resource _texture;
    readonly UploadBuffer[] _buffers = new UploadBuffer[GraphicsDevice.FrameCount];
    int _nextBuffer;
    double? _cycleStart;

    public AnimationPlayer(GraphicsDevice graphics, Animation animation, ID3D12Resource texture)
    {
        _graphics = graphics;
        _animation = animation;
        _texture = texture;
        for (int i = 0; i < _buffers.Length; i++)
            _buffers[i] = new UploadBuffer(graphics.Device, texture.Description);
    }

    // A pure time check, so an idle render loop can ask it on every pass. The first tick is always due: it starts the
    // clock.
    public bool IsFrameDue(double nowSeconds)
        => _cycleStart is not { } start || (nowSeconds - start) * 1000.0 >= _animation.CurrentFrameEndMs;

    // Decodes forward into one buffer, so only the last frame is uploaded, for at most about two cycles; still
    // behind after that, the window was hidden long and the cycle starts over from now. False when the animation can no
    // longer be played: the texture keeps its last good frame.
    public bool Tick(double nowSeconds)
    {
        if (_cycleStart is not { } start)
        {
            _cycleStart = nowSeconds;
            return true;
        }

        double elapsedMs = (nowSeconds - start) * 1000.0;
        if (elapsedMs < _animation.CurrentFrameEndMs) return true;

        UploadBuffer buffer = _buffers[_nextBuffer];
        bool decoded = false;

        int stepsLeft = Math.Clamp(_animation.FrameCount * 2, 4, 240);
        while (elapsedMs >= _animation.CurrentFrameEndMs && stepsLeft-- > 0)
        {
            if (!_animation.HasMoreFrames)
            {
                int cycleMs = _animation.CurrentFrameEndMs;
                _animation.Reset();
                start += cycleMs / 1000.0;
                elapsedMs -= cycleMs;
                continue;
            }

            if (!_animation.TryCopyNextFrame(buffer.Mapped, buffer.RowPitch)) return false;
            decoded = true;
        }
        _cycleStart = start;

        if (elapsedMs >= _animation.CurrentFrameEndMs)
        {
            _animation.Reset();
            if (!_animation.TryCopyNextFrame(buffer.Mapped, buffer.RowPitch)) return false;
            decoded = true;
            _cycleStart = nowSeconds;
        }

        if (!decoded) return true;

        ID3D12GraphicsCommandList commandList = _graphics.CommandList;
        commandList.ResourceBarrierTransition(_texture, ResourceStates.PixelShaderResource, ResourceStates.CopyDest);
        buffer.CopyTo(commandList, _texture);
        commandList.ResourceBarrierTransition(_texture, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        _nextBuffer = (_nextBuffer + 1) % _buffers.Length;
        return true;
    }

    // A frame in flight may still be reading the buffers.
    public void Stop()
    {
        _animation.Dispose();
        foreach (UploadBuffer buffer in _buffers) _graphics.DeferRelease(buffer.Detach());
    }
}
