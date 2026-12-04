namespace Graylight.Desktop.Platform;

// A file for the share window, under its name and as the StorageFile itself, so the receiver gets the original.
sealed class SharedFile : IDisposable
{
    static readonly Guid StorageFileStatics = new("5984C710-DAF2-43C8-8BB4-A4D3EACFD03F");
    static readonly Guid AsyncInfo = new("00000036-0000-0000-C000-000000000046");

    const int GetFileFromPathAsync = 6, GetStatus = 7, GetResults = 8; // Vtable slots, this line and the next.
    const int GetProperties = 7, SetStorageItemsReadOnly = 22, PutTitle = 7;

    const int Started = 0, Completed = 1;

    readonly RuntimeObject _file; // A Windows.Storage.StorageFile.
    readonly string _name;

    SharedFile(RuntimeObject file, string name)
    {
        _file = file;
        _name = name;
    }

    // Null when Windows does not find the file or may not open it. The lookup completes on another thread; polling
    // for it here saves another hand-written completion handler.
    public static SharedFile? Open(string path)
    {
        using RuntimeObject files = RuntimeObject.Factory("Windows.Storage.StorageFile", StorageFileStatics);
        using RuntimeObject finding = files.Get(GetFileFromPathAsync, path);
        using RuntimeObject progress = finding.As(AsyncInfo);

        int status;
        while ((status = progress.GetNumber(GetStatus)) == Started) Thread.Sleep(1);
        if (status != Completed) return null;

        return new SharedFile(finding.Get(GetResults), Path.GetFileName(path));
    }

    // The package is given as its IDataPackage interface.
    public void PutInto(RuntimeObject dataPackage)
    {
        using (RuntimeObject properties = dataPackage.Get(GetProperties)) properties.Put(PutTitle, _name);
        using RuntimeObject items = OneItemList.Of(_file);
        dataPackage.Put(SetStorageItemsReadOnly, items.Pointer);
    }

    public void Dispose() => _file.Dispose();
}
