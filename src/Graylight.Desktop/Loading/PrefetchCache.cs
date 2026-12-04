namespace Graylight.Desktop.Loading;

// Bounded by count and texture memory; the least recently added image is evicted to `release`. Render thread
// only.
sealed class PrefetchCache(Action<GpuImage> release)
{
    const int MaxEntries = 4;
    const long MaxBytes = 256L * 1024 * 1024; // Video memory is scarce; this still holds two 24-megapixel photographs.

    readonly List<GpuImage> _newestFirst = [];

    public bool Contains(string path) => IndexOf(path) >= 0;

    public static bool CanHold(int width, int height) => GpuImage.BytesFor(width, height) <= MaxBytes;

    // Hands ownership of the image to the caller; null when it is not here.
    public GpuImage? Take(string path)
    {
        int index = IndexOf(path);
        if (index < 0) return null;

        GpuImage image = _newestFirst[index];
        _newestFirst.RemoveAt(index);
        return image;
    }

    // False when the image is too large or already here; the caller then still owns it.
    public bool TryAdd(GpuImage image)
    {
        if (!CanHold(image.Width, image.Height) || Contains(image.Path)) return false;

        _newestFirst.Insert(0, image);
        while (_newestFirst.Count > MaxEntries || _newestFirst.Sum(cached => cached.Bytes) > MaxBytes)
        {
            GpuImage oldest = _newestFirst[^1];
            _newestFirst.RemoveAt(_newestFirst.Count - 1);
            release(oldest);
        }
        return true;
    }

    public void Clear()
    {
        _newestFirst.ForEach(release);
        _newestFirst.Clear();
    }

    int IndexOf(string path)
        => _newestFirst.FindIndex(image => string.Equals(image.Path, path, StringComparison.OrdinalIgnoreCase));
}
