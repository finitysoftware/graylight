using System.Runtime.InteropServices;
using Graylight.Desktop.Platform;
using Graylight.TestSupport;
using Windows.Storage;
using WinRT;
using Xunit;

namespace Graylight.Desktop.UnitTests.Platform;

// The list is called the way the system calls it, through its method tables by place. A data package never checks its
// reference counts or interfaces, so those are tested directly; the item is a real Windows Runtime file.
public sealed unsafe class OneItemListTests : IDisposable
{
    static readonly Guid Iterable = new("BB8B8418-65D1-544B-B083-6D172F568C73");
    static readonly Guid Iterator = new("05B487C2-3830-5D3C-98DA-25FA11542DBD");

    const int GetInterfaces = 3, GetClassName = 4, GetTrustLevel = 5; // Vtable slots: IInspectable, IIterable, IIterator.
    const int First = 6, Current = 6, HasCurrent = 7, MoveNext = 8, GetMany = 9;

    const int OutOfBounds = unchecked((int)0x8000000B);

    readonly TestImages _images = new();
    readonly StorageFile _file; // Held so the projection's references to the file stay put while a test counts.
    readonly IntPtr _item, _asAnyObject; // As IStorageItem and as IInspectable; each holds one reference of the test's.

    public OneItemListTests()
    {
        string path = _images.WriteBytes("a picture.png", [1, 2, 3]);
        _file = StorageFile.GetFileFromPathAsync(path).AsTask().GetAwaiter().GetResult();
        _item = MarshalInterface<IStorageItem>.FromManaged(_file);
        _asAnyObject = MarshalInspectable<StorageFile>.FromManaged(_file);
    }

    public void Dispose()
    {
        Marshal.Release(_item);
        Marshal.Release(_asAnyObject);
        GC.KeepAlive(_file);
        _images.Dispose();
    }

    RuntimeObject List() => OneItemList.Of(new RuntimeObject(_item));

    [Fact]
    public void AList_HandsItsItemOutAsAStorageItem_WhateverItWasGivenItAs()
    {
        Assert.NotEqual(_item, _asAnyObject);
        using RuntimeObject list = OneItemList.Of(new RuntimeObject(_asAnyObject));
        using RuntimeObject iterator = list.Get(First);

        using (RuntimeObject current = iterator.Get(Current)) Assert.Equal(_item, current.Pointer);
        IntPtr[] items = Many(iterator, capacity: 1);
        Assert.Equal([_item], items);
        Marshal.Release(items[0]);
    }

    static void** Methods(RuntimeObject instance) => *(void***)instance.Pointer;

    static bool Flag(RuntimeObject instance, int place)
    {
        byte answer;
        Assert.Equal(0, ((delegate* unmanaged<IntPtr, byte*, int>)Methods(instance)[place])(instance.Pointer, &answer));
        return answer != 0;
    }

    static IntPtr[] Many(RuntimeObject iterator, uint capacity)
    {
        IntPtr* items = stackalloc IntPtr[(int)capacity + 1];
        uint count;
        Assert.Equal(0, ((delegate* unmanaged<IntPtr, uint, IntPtr*, uint*, int>)Methods(iterator)[GetMany])(
            iterator.Pointer, capacity, items, &count));
        return new Span<IntPtr>(items, (int)count).ToArray();
    }

    static int References(IntPtr instance)
    {
        Marshal.AddRef(instance);
        return Marshal.Release(instance);
    }

    [Fact]
    public void AnIterator_StandsOnTheItemAndThenPastIt()
    {
        using RuntimeObject list = List();
        using RuntimeObject iterator = list.Get(First);

        Assert.True(Flag(iterator, HasCurrent));
        using (RuntimeObject current = iterator.Get(Current)) Assert.Equal(_item, current.Pointer);

        Assert.False(Flag(iterator, MoveNext));
        Assert.False(Flag(iterator, HasCurrent));
        IntPtr iteratorPointer = iterator.Pointer;
        var refused = Assert.Throws<COMException>(() => new RuntimeObject(iteratorPointer).Get(Current));
        Assert.Equal(OutOfBounds, refused.HResult);
    }

    [Fact]
    public void AnIterator_HandsTheItemOutInOneGoWhereThereIsRoom_AndOnlyOnce()
    {
        using RuntimeObject list = List();
        using RuntimeObject iterator = list.Get(First);

        Assert.Empty(Many(iterator, capacity: 0)); // no room, and the item is still to come

        IntPtr[] items = Many(iterator, capacity: 4);
        Assert.Equal([_item], items);
        Marshal.Release(items[0]);

        Assert.Empty(Many(iterator, capacity: 4));
        Assert.False(Flag(iterator, HasCurrent));
    }

    [Fact]
    public void EveryIteratorOfAList_StartsAtTheItem()
    {
        using RuntimeObject list = List();
        using (RuntimeObject first = list.Get(First)) Flag(first, MoveNext);

        using RuntimeObject second = list.Get(First);

        Assert.True(Flag(second, HasCurrent));
    }

    [Fact]
    public void TheItem_IsHeldByTheListByEveryIteratorAndByWhoeverIsHandedIt_AndLetGoOfAfter()
    {
        int alone = References(_item);

        RuntimeObject list = List();
        Assert.Equal(alone + 1, References(_item));

        RuntimeObject iterator = list.Get(First);
        Assert.Equal(alone + 2, References(_item));

        RuntimeObject current = iterator.Get(Current);
        Assert.Equal(alone + 3, References(_item));

        IntPtr[] many = Many(iterator, capacity: 1);
        Assert.Equal(alone + 4, References(_item));

        current.Dispose();
        Marshal.Release(many[0]);
        list.Dispose(); // the iterator outlives its list
        Assert.Equal(alone + 1, References(_item));

        iterator.Dispose();
        Assert.Equal(alone, References(_item));
    }

    [Fact]
    public void AListAndItsIterator_AnswerToTheirOwnInterfaceAndNotToEachOthers()
    {
        using RuntimeObject list = List();
        using RuntimeObject iterator = list.Get(First);
        IntPtr listPointer = list.Pointer, iteratorPointer = iterator.Pointer;

        foreach (Guid known in new[] { Iterable, RuntimeObject.Inspectable, RuntimeObject.Unknown, RuntimeObject.Agile })
            using (RuntimeObject same = list.As(known)) Assert.Equal(listPointer, same.Pointer);
        foreach (Guid known in new[] { Iterator, RuntimeObject.Inspectable, RuntimeObject.Unknown, RuntimeObject.Agile })
            using (RuntimeObject same = iterator.As(known)) Assert.Equal(iteratorPointer, same.Pointer);

        Assert.Equal(RuntimeObject.NoInterface, Assert.Throws<COMException>(() => new RuntimeObject(listPointer).As(Iterator)).HResult);
        Assert.Equal(RuntimeObject.NoInterface, Assert.Throws<COMException>(() => new RuntimeObject(iteratorPointer).As(Iterable)).HResult);
    }

    [Fact]
    public void AnInterfaceHandedOut_IsOneMoreReference()
    {
        using RuntimeObject list = List();
        Assert.Equal(1, References(list.Pointer));

        RuntimeObject again = list.As(Iterable);
        Assert.Equal(2, References(list.Pointer));

        again.Dispose();
        Assert.Equal(1, References(list.Pointer));
    }

    // Every Windows Runtime object can be asked these three things; the list has nothing to say to them, and says so.
    [Fact]
    public void AList_NamesNoInterfacesNoClassAndNoTrustOfItsOwn()
    {
        using RuntimeObject list = List();

        uint count = 7;
        Guid* interfaces = (Guid*)1;
        Assert.Equal(0, ((delegate* unmanaged<IntPtr, uint*, Guid**, int>)Methods(list)[GetInterfaces])(
            list.Pointer, &count, &interfaces));
        Assert.Equal(0u, count);
        Assert.True(interfaces == null);

        Assert.Equal(IntPtr.Zero, list.Get(GetClassName).Pointer); // the empty string
        Assert.Equal(0, list.GetNumber(GetTrustLevel));
    }
}
