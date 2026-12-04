using System.Runtime.InteropServices;

namespace Graylight.Desktop.Platform;

// A hand-written IIterable<IStorageItem> holding one item, and its IIterator<IStorageItem>. Both keep a reference to
// the item for as long as they live.
static unsafe class OneItemList
{
    static readonly Guid Iterable = new("BB8B8418-65D1-544B-B083-6D172F568C73");
    static readonly Guid Iterator = new("05B487C2-3830-5D3C-98DA-25FA11542DBD");
    static readonly Guid StorageItem = new("4207A996-CA2F-42F7-BDE8-8B10457A7F30");

    const int OutOfBounds = unchecked((int)0x8000000B); // E_BOUNDS, for an item the iterator is past.

    // The layout of either object. The system relies only on the vtable pointer coming first.
    struct Instance
    {
        public void** Methods;
        public int References;
        public IntPtr Item;
        public bool Passed; // the iterator has moved past its one item
    }

    static readonly void** ListMethods = NewListMethods();
    static readonly void** IteratorMethods = NewIteratorMethods();

    // The item may be given as any of its interfaces; readers of the list get it as IStorageItem. The caller releases
    // the list.
    public static RuntimeObject Of(RuntimeObject item)
    {
        using RuntimeObject storageItem = item.As(StorageItem);
        return new RuntimeObject((IntPtr)New(ListMethods, storageItem.Pointer));
    }

    static Instance* New(void** methods, IntPtr item)
    {
        var instance = (Instance*)NativeMemory.Alloc((nuint)sizeof(Instance));
        *instance = new Instance { Methods = methods, References = 1, Item = item };
        new RuntimeObject(item).AddReference();
        return instance;
    }

    // The first six slots are IUnknown and IInspectable.
    static void** NewMethods(int count, delegate* unmanaged<Instance*, Guid*, void**, int> queryInterface)
    {
        void** methods = (void**)NativeMemory.Alloc((nuint)count, (nuint)sizeof(void*));
        methods[0] = queryInterface;
        methods[1] = (delegate* unmanaged<Instance*, uint>)&AddReference;
        methods[2] = (delegate* unmanaged<Instance*, uint>)&Release;
        Inspectable.Fill(methods);
        return methods;
    }

    static void** NewListMethods()
    {
        void** methods = NewMethods(7, &QueryList);
        methods[6] = (delegate* unmanaged<Instance*, Instance**, int>)&First;
        return methods;
    }

    static void** NewIteratorMethods()
    {
        void** methods = NewMethods(10, &QueryIterator);
        methods[6] = (delegate* unmanaged<Instance*, IntPtr*, int>)&GetCurrent;
        methods[7] = (delegate* unmanaged<Instance*, byte*, int>)&GetHasCurrent;
        methods[8] = (delegate* unmanaged<Instance*, byte*, int>)&MoveNext;
        methods[9] = (delegate* unmanaged<Instance*, uint, IntPtr*, uint*, int>)&GetMany;
        return methods;
    }

    [UnmanagedCallersOnly]
    static int QueryList(Instance* self, Guid* interfaceId, void** result) => Query(self, interfaceId, result, Iterable);

    [UnmanagedCallersOnly]
    static int QueryIterator(Instance* self, Guid* interfaceId, void** result) => Query(self, interfaceId, result, Iterator);

    static int Query(Instance* self, Guid* interfaceId, void** result, Guid own)
    {
        if (*interfaceId != own && *interfaceId != RuntimeObject.Inspectable && *interfaceId != RuntimeObject.Unknown
            && *interfaceId != RuntimeObject.Agile)
        {
            *result = null;
            return RuntimeObject.NoInterface;
        }

        Interlocked.Increment(ref self->References);
        *result = self;
        return 0;
    }

    [UnmanagedCallersOnly]
    static uint AddReference(Instance* self) => (uint)Interlocked.Increment(ref self->References);

    [UnmanagedCallersOnly]
    static uint Release(Instance* self)
    {
        int left = Interlocked.Decrement(ref self->References);
        if (left == 0)
        {
            new RuntimeObject(self->Item).Dispose();
            NativeMemory.Free(self);
        }
        return (uint)left;
    }

    [UnmanagedCallersOnly]
    static int First(Instance* self, Instance** iterator)
    {
        *iterator = New(IteratorMethods, self->Item);
        return 0;
    }

    [UnmanagedCallersOnly]
    static int GetCurrent(Instance* self, IntPtr* item)
    {
        *item = IntPtr.Zero;
        if (self->Passed) return OutOfBounds;

        *item = Handed(self);
        return 0;
    }

    [UnmanagedCallersOnly]
    static int GetHasCurrent(Instance* self, byte* hasCurrent)
    {
        *hasCurrent = self->Passed ? (byte)0 : (byte)1;
        return 0;
    }

    [UnmanagedCallersOnly]
    static int MoveNext(Instance* self, byte* hasCurrent)
    {
        self->Passed = true;
        *hasCurrent = 0;
        return 0;
    }

    [UnmanagedCallersOnly]
    static int GetMany(Instance* self, uint capacity, IntPtr* items, uint* count)
    {
        *count = 0;
        if (self->Passed || capacity == 0) return 0;

        items[0] = Handed(self);
        *count = 1;
        self->Passed = true;
        return 0;
    }

    // The caller gets a reference of its own.
    static IntPtr Handed(Instance* self)
    {
        new RuntimeObject(self->Item).AddReference();
        return self->Item;
    }
}
