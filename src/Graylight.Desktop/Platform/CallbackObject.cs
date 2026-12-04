using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// A hand-written COM object with one method of its own, the shape of a Windows Runtime event handler or delegate. It
// answers to its interface, to IUnknown and as agile, and lives as long as the program, so it counts no references.
static unsafe class CallbackObject
{
    struct Instance
    {
        public void** Methods; // The system relies only on these coming first.
        public Guid Interface;
    }

    public static IntPtr New(Guid interfaceId, void* method)
    {
        void** methods = (void**)NativeMemory.Alloc(4, (nuint)sizeof(void*));
        methods[0] = (delegate* unmanaged<Instance*, Guid*, IntPtr*, int>)&QueryInterface;
        methods[1] = (delegate* unmanaged<Instance*, uint>)&AddOrRelease;
        methods[2] = (delegate* unmanaged<Instance*, uint>)&AddOrRelease;
        methods[3] = method;

        var instance = (Instance*)NativeMemory.Alloc((nuint)sizeof(Instance));
        *instance = new Instance { Methods = methods, Interface = interfaceId };
        return (IntPtr)instance;
    }

    [UnmanagedCallersOnly]
    static int QueryInterface(Instance* self, Guid* interfaceId, IntPtr* result)
    {
        bool known = *interfaceId == self->Interface || *interfaceId == RuntimeObject.Unknown
                  || *interfaceId == RuntimeObject.Agile;
        *result = known ? (IntPtr)self : IntPtr.Zero;
        return known ? 0 : RuntimeObject.NoInterface;
    }

    [UnmanagedCallersOnly]
    static uint AddOrRelease(Instance* self) => 1;
}
