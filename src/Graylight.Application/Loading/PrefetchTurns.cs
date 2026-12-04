namespace Graylight.Application.Loading;

// Only a few files are prefetched at once: parallel decodes slow one another, and while a key is held most are of
// files the view has already passed. The rest wait here for a turn. Not safe for use from several threads at once.
public sealed class PrefetchTurns(int atOnce)
{
    readonly List<string> _waiting = [];
    int _taken;

    public bool AnyTaken => _taken > 0; // A decode that was given a turn is still running, or about to.

    public void Add(string file) => _waiting.Add(file);

    // `first`, the file a load waits for, goes first if it is waiting; otherwise the longest-waiting file. Null when no
    // place is free or nobody waits.
    public string? Take(string? first)
    {
        if (_taken == atOnce || _waiting.Count == 0) return null;

        string file = first is not null && _waiting.Contains(first) ? first : _waiting[0];
        _waiting.Remove(file);
        _taken++;
        return file;
    }

    // Gives a place back once its decode has ended.
    public void Return() => _taken--;
}
