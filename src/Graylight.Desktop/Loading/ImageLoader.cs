using System.Collections.Concurrent;
using Graylight.Application.Loading;
using Graylight.Desktop.Graphics;
using Graylight.Infrastructure.Decoding;

namespace Graylight.Desktop.Loading;

// Files decode on the thread pool straight into mapped upload memory, so the render thread only records a
// copy. This class decides what is decoded when and whose answer it is; StagedDecoder does the decoding.
sealed class ImageLoader(GraphicsDevice graphics) : IDisposable
{
    const int UploadBacklog = 3; // Each holds a full image in upload memory; extras are dropped, decoded again if wanted.
    const int PrefetchesAtOnce = 2; // One per neighbour. Measured: never slower than no limit, faster than three or four.

    readonly StagedDecoder _decoder = new(graphics);
    readonly PrefetchCache _cache = new(image => graphics.DeferRelease(image.Texture, image.SrvSlot)); // A frame may still draw it.
    readonly ConcurrentQueue<LoadedImage> _loaded = new(); // Finished loads; the generation tells stale results apart.
    int _generation;
    int _decodesInFlight;

    readonly ConcurrentQueue<(string Path, StagingTexture Staging)> _uploads = new();

    readonly object _lock = new(); // Guards prefetch state. A load of a file in flight is promoted, not decoded twice.
    readonly Dictionary<string, int> _inFlight = new(StringComparer.OrdinalIgnoreCase);
    readonly PrefetchTurns _turns = new(PrefetchesAtOnce);
    string? _promotedPath;
    int _promotedGeneration;
    bool _closing;

    public bool IsBusy => Volatile.Read(ref _decodesInFlight) > 0 || !_loaded.IsEmpty || !_uploads.IsEmpty; // A promoted load counts once it arrives.

    // Makes this the one request that counts. Returns at once.
    public void Load(string path)
    {
        int generation = Interlocked.Increment(ref _generation);

        if (_cache.Take(path) is { } cached)
        {
            lock (_lock) _promotedPath = null;
            _loaded.Enqueue(new LoadedImage(path, null, cached, generation));
            return;
        }

        lock (_lock)
        {
            if (_inFlight.ContainsKey(path))
            {
                _promotedPath = path;
                _promotedGeneration = generation;
                return;
            }
            _promotedPath = null;
        }

        Interlocked.Increment(ref _decodesInFlight);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                LoadedImage decoded = _decoder.Decode(path);

                if (Volatile.Read(ref _generation) == generation)
                    _loaded.Enqueue(decoded with { Generation = generation });
                else
                    Discard(decoded);
            }
            finally
            {
                Interlocked.Decrement(ref _decodesInFlight);
            }
        });
    }

    // No load counts any more: one still decoding is let go of when it finishes.
    public void Forget() => Interlocked.Increment(ref _generation);

    // Decodes a neighbour of the picture last asked for in the background, so a later Load finds a finished texture.
    // It decodes only if still a neighbour when a thread is free; asked again while in flight, it is re-tagged.
    public void Prefetch(string path)
    {
        if (_cache.Contains(path)) return;
        lock (_lock)
        {
            bool onItsWay = _inFlight.ContainsKey(path);
            _inFlight[path] = Volatile.Read(ref _generation);
            if (onItsWay) return;

            _turns.Add(path);
        }
        StartPrefetches();
    }

    // The file a load has been promoted onto goes first.
    void StartPrefetches()
    {
        while (true)
        {
            string? path;
            lock (_lock) path = _closing ? null : _turns.Take(_promotedPath);
            if (path is null) return;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    RunPrefetch(path);
                }
                finally
                {
                    lock (_lock) _turns.Return();
                    StartPrefetches();
                }
            });
        }
    }

    // With a key held the view passes files faster than they decode, so a prefetch nobody wants is given up before
    // its decode begins, and a long decode asks again as it goes. An animation is never cached, a cached texture being
    // one frozen frame; it is decoded only for a load promoted onto it. Each outcome ends the flight in the same lock
    // as its decision: a load promoted onto a result just dropped would wait forever. A still is queued for upload
    // unless a load was promoted onto it, it failed, the backlog is full, or it became an animation since the check.
    void RunPrefetch(string path)
    {
        if (GiveUp(path)) return;

        if (ImageDecoder.IsAnimation(path))
        {
            if (EndFlight(path) is { } generation)
                _loaded.Enqueue(_decoder.Decode(path) with { Generation = generation });
            return;
        }

        LoadedImage decoded;
        try
        {
            decoded = _decoder.Decode(path, abandoned: () => GiveUp(path));
        }
        catch (OperationCanceledException)
        {
            return; // GiveUp already ended the flight
        }

        lock (_lock)
        {
            if (_promotedPath != path && decoded.Staging is { } staging && decoded.Animation is null
                && _uploads.Count < UploadBacklog)
            {
                _uploads.Enqueue((path, staging)); // the flight ends at the upload
                return;
            }

            if (EndFlight(path) is { } generation) _loaded.Enqueue(decoded with { Generation = generation });
            else Discard(decoded);
        }
    }

    // True when nobody wants the prefetch any more: no load was promoted onto it and the picture it neighbours is no
    // longer current. The flight ends in the same lock, so the file can be asked for afresh from then on. Asked again
    // once the flight has ended, it says yes again.
    internal bool GiveUp(string path)
    {
        lock (_lock)
        {
            if (_promotedPath == path
                || _inFlight.TryGetValue(path, out int wanted) && wanted == Volatile.Read(ref _generation)) return false;

            _inFlight.Remove(path);
            return true;
        }
    }

    // The newest finished load, if it is the one last asked for; a file that did not decode finishes too, without
    // pixels. Older results go back into the cache or are released.
    public LoadedImage? Poll()
    {
        LoadedImage? latest = null;
        int generation = Volatile.Read(ref _generation);

        while (_loaded.TryDequeue(out LoadedImage? image))
        {
            if (image.Generation == generation) latest = image;
            else Discard(image);
        }
        return latest;
    }

    // Gives up a load that will not be shown. A finished texture is worth keeping; staged pixels never reached the
    // GPU and are freed on the spot.
    public void Discard(LoadedImage? image)
    {
        if (image is null) return;

        image.Animation?.Dispose();
        image.Staging?.Abandon();
        if (image.Ready is { } ready) Retire(ready);
    }

    public void Retire(GpuImage image)
    {
        if (!_cache.TryAdd(image)) graphics.DeferRelease(image.Texture, image.SrvSlot);
    }

    public void UploadNextPrefetch()
    {
        if (!_uploads.TryDequeue(out var upload)) return;
        var (path, staging) = upload;

        if (EndFlight(path) is { } generation)
        {
            _loaded.Enqueue(new LoadedImage(path, staging, null, generation));
            return;
        }
        if (_cache.Contains(path) || !PrefetchCache.CanHold(staging.Width, staging.Height))
        {
            staging.Abandon();
            return;
        }

        int slot = graphics.Srv.Allocate();
        Retire(new GpuImage(path, staging.Upload(slot), slot, staging.Width, staging.Height));
    }

    // Waits for running decodes first: they write into GPU memory, which has to outlive them.
    public void Dispose()
    {
        lock (_lock) _closing = true;
        SpinWait.SpinUntil(() =>
        {
            lock (_lock) return Volatile.Read(ref _decodesInFlight) == 0 && !_turns.AnyTaken;
        });

        while (_loaded.TryDequeue(out LoadedImage? image)) Discard(image);
        while (_uploads.TryDequeue(out var upload)) upload.Staging.Abandon();
        _cache.Clear();
    }

    // Returns the generation of the load promoted onto the prefetch, if any.
    int? EndFlight(string path)
    {
        lock (_lock)
        {
            _inFlight.Remove(path);
            if (_promotedPath != path) return null;

            _promotedPath = null;
            return _promotedGeneration;
        }
    }
}
