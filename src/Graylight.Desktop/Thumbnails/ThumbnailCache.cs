using System.Collections.Concurrent;
using Graylight.Application.Viewing;
using Graylight.Desktop.Graphics;
using Graylight.Infrastructure.Decoding;
using Vortice.Direct3D12;

namespace Graylight.Desktop.Thumbnails;

// Workers only enqueue results; everything else runs on the render thread.
sealed class ThumbnailCache(GraphicsDevice graphics, InterfaceScale scale) : IDisposable
{
    const int MaxCached = 120;
    const int MaxUploadsPerFrame = 4;

    public int ThumbnailSize { get; } = scale.Pixels(64); // Decoded as squares of exactly this size, so never resampled.

    readonly ConcurrentQueue<DecodedThumbnail> _decoded = new();
    readonly Dictionary<string, CachedThumbnail> _cache = [];
    readonly LinkedList<string> _recentFirst = new();
    readonly HashSet<string> _loading = []; // Requested and not yet picked up by ProcessUploads.

    public bool IsBusy => _loading.Count > 0;

    public void Request(string path)
    {
        if (_cache.ContainsKey(path) || !_loading.Add(path)) return;

        ThreadPool.QueueUserWorkItem(_ =>
        {
            byte[]? pixels = null;
            try { pixels = ImageDecoder.DecodeSquareBgra(path, ThumbnailSize); }
            catch { /* reported as a thumbnail without pixels */ }
            _decoded.Enqueue(new DecodedThumbnail(path, pixels));
        });
    }

    // Call between BeginFrame and the draws.
    public void ProcessUploads()
    {
        for (int uploads = 0; uploads < MaxUploadsPerFrame && _decoded.TryDequeue(out DecodedThumbnail? thumbnail);)
        {
            _loading.Remove(thumbnail.Path);
            if (thumbnail.Pixels is null) continue; // a later request tries the file again

            MakeRoom();

            int slot = graphics.Srv.Allocate();
            ID3D12Resource texture = StagingTexture.UploadPixels(graphics, thumbnail.Pixels, ThumbnailSize,
                                                                 ThumbnailSize, slot);

            _cache[thumbnail.Path] = new CachedThumbnail(texture, slot, thumbnail.Pixels, _recentFirst.AddFirst(thumbnail.Path));
            uploads++;
        }
    }

    // The thumbnail, if it has been uploaded; asking for it counts as using it.
    public CachedThumbnail? Get(string path)
    {
        if (!_cache.TryGetValue(path, out CachedThumbnail? thumbnail)) return null;

        _recentFirst.Remove(thumbnail.RecentNode);
        _recentFirst.AddFirst(thumbnail.RecentNode);
        return thumbnail;
    }

    void MakeRoom()
    {
        while (_cache.Count >= MaxCached)
        {
            string oldest = _recentFirst.Last!.Value;
            _recentFirst.RemoveLast();
            _cache.Remove(oldest, out CachedThumbnail? evicted);
            graphics.DeferRelease(evicted!.Texture, evicted.SrvSlot); // a frame in flight may still draw it
        }
    }

    public void Dispose()
    {
        foreach (CachedThumbnail thumbnail in _cache.Values)
            graphics.DeferRelease(thumbnail.Texture, thumbnail.SrvSlot);
    }
}
