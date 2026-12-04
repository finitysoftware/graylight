using System.Runtime.InteropServices;
using Vortice.Direct2D1;
using Vortice.DXGI;

namespace Graylight.Desktop.Platform;

// What the print window previews and prints: one page with the picture last offered. A hand-written COM object with
// three faces, as Windows.Graphics.Printing.IPrintDocumentSource, IPrintDocumentPageSource and
// IPrintPreviewPageCollection. The print window calls it on threads of its own, so all of its drawing is done under
// one lock, which the viewer's thread never waits on. There is one for the life of the program, and it counts no
// references.
static unsafe class PrintDocument
{
    static readonly Guid DocumentSource = new("DEDC0C30-F1EB-47DF-AAE6-ED5427511F01");
    static readonly Guid PageSource = new("A96BB1DB-172E-4667-82B5-AD97A252318F");
    static readonly Guid PageCollection = new("0B31CC62-D7EC-4747-9D6E-F2537D870F2B");
    static readonly Guid TaskOptions = new("1BDBB474-4ED1-41EB-BE3C-72D18ED67337"); // IPrintTaskOptionsCore.

    const int GetPageDescription = 6; // Vtable slot in IPrintTaskOptionsCore.
    const uint OnlyPage = 1;

    static readonly Lock Drawing = new();
    static readonly void** Faces = NewFaces(); // Each points to its vtable; the first is the object's identity.

    static volatile string _offered = "";
    static Direct2DDevice? _direct2D; // Made on the first print and kept, as the window is.
    static PrintedPicture? _picture;
    static PreviewTarget? _preview;
    static PageDescription _page; // As the print window last paginated.

    public static IntPtr Pointer => (IntPtr)Faces;

    public static string Title => Path.GetFileName(_offered);

    // The picture last drawn is let go of when the print window next asks for one; until then it may still be going
    // to the printer.
    public static void Offer(string path) => _offered = path;

    static void** NewFaces()
    {
        void** source = (void**)NativeMemory.Alloc(6, (nuint)sizeof(void*));
        FillUnknown(source);
        Inspectable.Fill(source);

        void** pageSource = (void**)NativeMemory.Alloc(5, (nuint)sizeof(void*));
        FillUnknown(pageSource);
        pageSource[3] = (delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)&GetPreviewPageCollection;
        pageSource[4] = (delegate* unmanaged<IntPtr, IntPtr, IntPtr, int>)&MakeDocument;

        void** pages = (void**)NativeMemory.Alloc(5, (nuint)sizeof(void*));
        FillUnknown(pages);
        pages[3] = (delegate* unmanaged<IntPtr, uint, IntPtr, int>)&Paginate;
        pages[4] = (delegate* unmanaged<IntPtr, uint, float, float, int>)&MakePage;

        void** faces = (void**)NativeMemory.Alloc(3, (nuint)sizeof(void*));
        faces[0] = source;
        faces[1] = pageSource;
        faces[2] = pages;
        return faces;

        static void FillUnknown(void** methods)
        {
            methods[0] = (delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)&QueryInterface;
            methods[1] = (delegate* unmanaged<IntPtr, uint>)&AddOrRelease;
            methods[2] = (delegate* unmanaged<IntPtr, uint>)&AddOrRelease;
        }
    }

    // Every face answers for all three, so the system may ask any of them for any other.
    [UnmanagedCallersOnly]
    static int QueryInterface(IntPtr face, Guid* interfaceId, IntPtr* result)
    {
        int place = *interfaceId == PageSource ? 1
                  : *interfaceId == PageCollection ? 2
                  : *interfaceId == DocumentSource || *interfaceId == RuntimeObject.Inspectable
                    || *interfaceId == RuntimeObject.Unknown || *interfaceId == RuntimeObject.Agile ? 0
                  : -1;
        *result = place < 0 ? IntPtr.Zero : (IntPtr)(Faces + place);
        return place < 0 ? RuntimeObject.NoInterface : 0;
    }

    [UnmanagedCallersOnly]
    static uint AddOrRelease(IntPtr face) => 1;

    // The page collection is a face of this object; the target the preview is drawn into is kept for it.
    [UnmanagedCallersOnly]
    static int GetPreviewPageCollection(IntPtr face, IntPtr documentTarget, IntPtr* collection)
    {
        int result = Answer(() =>
        {
            _preview?.Dispose();
            _preview = PreviewTarget.Of(documentTarget);
        });
        *collection = result == 0 ? (IntPtr)(Faces + 2) : IntPtr.Zero;
        return result;
    }

    // The settings changed, or the window just opened: there is still one page, at the size the settings now give.
    [UnmanagedCallersOnly]
    static int Paginate(IntPtr face, uint currentPage, IntPtr options)
        => Answer(() =>
        {
            _page = Describe(options);
            _preview!.Value.ShowOnePage();
        });

    // Whichever page is asked for, there is only the one.
    [UnmanagedCallersOnly]
    static int MakePage(IntPtr face, uint page, float width, float height)
        => Answer(() =>
        {
            using ID2D1Bitmap1 bitmap = Picture().Preview(_page, width, height);
            using IDXGISurface surface = bitmap.Surface;
            _preview!.Value.Draw(surface);
        });

    [UnmanagedCallersOnly]
    static int MakeDocument(IntPtr face, IntPtr options, IntPtr documentTarget)
        => Answer(() => Picture().Print(documentTarget, Describe(options)));

    static PrintedPicture Picture()
    {
        string offered = _offered;
        if (_picture?.Path == offered) return _picture;

        _picture?.Dispose();
        return _picture = new PrintedPicture(_direct2D ??= new Direct2DDevice(), offered);
    }

    static PageDescription Describe(IntPtr options)
    {
        using RuntimeObject core = new RuntimeObject(options).As(TaskOptions);
        PageDescription page;
        RuntimeObject.Check(((delegate* unmanaged<IntPtr, uint, PageDescription*, int>)core.Method(GetPageDescription))(
            core.Pointer, OnlyPage, &page));
        return page;
    }

    // Under the lock. No exception may cross into the system's code: its HRESULT is the answer, and the print window
    // says it cannot print.
    static int Answer(Action work)
    {
        try
        {
            lock (Drawing) work();
            return 0;
        }
        catch (Exception e)
        {
            return e.HResult;
        }
    }
}
