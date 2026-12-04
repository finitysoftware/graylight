using Vortice.Direct3D12;

namespace Graylight.Desktop.Graphics;

// Pixels that become a texture when a frame first draws them. They cannot become one sooner: what draws them is built
// before the device exists.
sealed class LazyTexture(GraphicsDevice graphics, byte[] pixels, int width, int height) : IDisposable
{
    ID3D12Resource? _texture;
    int _slot;

    // The slot to draw the texture from. Call between BeginFrame and EndFrame: the first call records the upload.
    public int Slot()
    {
        if (_texture is null)
        {
            _slot = graphics.Srv.Allocate();
            _texture = StagingTexture.UploadPixels(graphics, pixels, width, height, _slot);
        }
        return _slot;
    }

    // A frame in flight may still be drawing it.
    public void Dispose()
    {
        if (_texture is not null) graphics.DeferRelease(_texture, _slot);
    }
}
