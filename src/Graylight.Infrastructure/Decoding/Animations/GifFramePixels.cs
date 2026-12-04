using Graylight.Domain.Formats;
using Vortice.WIC;

namespace Graylight.Infrastructure.Decoding.Animations;

// WIC decodes only the rectangle each GIF frame covers.
sealed class GifFramePixels : IDisposable
{
    readonly IReadOnlyList<CanvasFrame> _frames;
    readonly MemoryStream _file; // WIC reads frames from it on demand, so it lives as long as the decoder.
    readonly IWICImagingFactory _factory = new();
    readonly IWICBitmapDecoder _decoder;

    public GifFramePixels(byte[] fileBytes, IReadOnlyList<CanvasFrame> frames)
    {
        _frames = frames;
        _file = new MemoryStream(fileBytes, writable: false);
        _decoder = _factory.CreateDecoderFromStream(_file, DecodeOptions.CacheOnDemand);
    }

    public byte[] Decode(int index)
    {
        CanvasFrame frame = _frames[index];
        byte[] pixels = new byte[frame.Width * frame.Height * 4];

        using IWICBitmapFrameDecode decoded = _decoder.GetFrame((uint)index);
        using IWICFormatConverter converter = WicDecoder.ToBgra(_factory, decoded);
        converter.CopyPixels((uint)(frame.Width * 4), pixels);
        return pixels;
    }

    public void Dispose()
    {
        _decoder.Dispose();
        _factory.Dispose();
        _file.Dispose();
    }
}
