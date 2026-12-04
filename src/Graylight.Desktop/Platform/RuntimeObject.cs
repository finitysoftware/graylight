using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// A Windows Runtime object reference used as from C: methods are called by vtable slot, with slots and interface IDs
// taken from the Windows SDK headers. Disposing releases the reference.
readonly unsafe partial struct RuntimeObject(IntPtr pointer) : IDisposable
{
    public static readonly Guid Unknown = new("00000000-0000-0000-C000-000000000046");
    public static readonly Guid Inspectable = new("AF86E2E0-B12D-4C6A-9C5A-D7AA65101E90");
    public static readonly Guid Agile = new("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"); // Callable from any thread.

    public const int NoInterface = unchecked((int)0x80004002); // E_NOINTERFACE.

    public IntPtr Pointer => pointer;

    // For a call none of the methods below makes, cast to its signature and checked with Check.
    public void* Method(int place) => (*(void***)pointer)[place];

    // The activation factory, on which the class's static methods are called.
    public static RuntimeObject Factory(string className, Guid interfaceId)
    {
        using var name = new Text(className);
        IntPtr factory;
        Check(RoGetActivationFactory(name.Handle, &interfaceId, &factory));
        return new RuntimeObject(factory);
    }

    public RuntimeObject As(Guid interfaceId)
    {
        IntPtr result;
        Check(((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)Method(0))(pointer, &interfaceId, &result));
        return new RuntimeObject(result);
    }

    public void AddReference() => ((delegate* unmanaged<IntPtr, uint>)Method(1))(pointer);

    public void Dispose() => ((delegate* unmanaged<IntPtr, uint>)Method(2))(pointer);

    public RuntimeObject Get(int place)
    {
        IntPtr result;
        Check(((delegate* unmanaged<IntPtr, IntPtr*, int>)Method(place))(pointer, &result));
        return new RuntimeObject(result);
    }

    public RuntimeObject Get(int place, string text)
    {
        using var argument = new Text(text);
        IntPtr result;
        Check(((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)Method(place))(pointer, argument.Handle, &result));
        return new RuntimeObject(result);
    }

    public RuntimeObject Get(int place, string text, IntPtr value)
    {
        using var argument = new Text(text);
        IntPtr result;
        Check(((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr*, int>)Method(place))(
            pointer, argument.Handle, value, &result));
        return new RuntimeObject(result);
    }

    public RuntimeObject Get(int place, IntPtr window, Guid interfaceId)
    {
        IntPtr result;
        Check(((delegate* unmanaged<IntPtr, IntPtr, Guid*, IntPtr*, int>)Method(place))(
            pointer, window, &interfaceId, &result));
        return new RuntimeObject(result);
    }

    public int GetNumber(int place)
    {
        int result;
        Check(((delegate* unmanaged<IntPtr, int*, int>)Method(place))(pointer, &result));
        return result;
    }

    // The value is an object or a window handle.
    public void Put(int place, IntPtr value)
        => Check(((delegate* unmanaged<IntPtr, IntPtr, int>)Method(place))(pointer, value));

    public void Put(int place, string text)
    {
        using var argument = new Text(text);
        Put(place, argument.Handle);
    }

    // The token that would remove the handler again is not kept.
    public void Subscribe(int place, IntPtr handler)
    {
        long token;
        Check(((delegate* unmanaged<IntPtr, IntPtr, long*, int>)Method(place))(pointer, handler, &token));
    }

    public static void Check(int result)
    {
        if (result < 0) throw new COMException(null, result);
    }

    // An HSTRING, deleted on Dispose.
    readonly struct Text : IDisposable
    {
        public readonly IntPtr Handle;

        public Text(string text)
        {
            IntPtr handle;
            fixed (char* characters = text) Check(WindowsCreateString(characters, (uint)text.Length, &handle));
            Handle = handle;
        }

        public void Dispose() => WindowsDeleteString(Handle);
    }

    [LibraryImport("combase")]
    private static partial int RoGetActivationFactory(IntPtr className, Guid* interfaceId, IntPtr* factory);

    [LibraryImport("combase")]
    private static partial int WindowsCreateString(char* characters, uint length, IntPtr* text);

    [LibraryImport("combase")]
    private static partial int WindowsDeleteString(IntPtr text);
}
