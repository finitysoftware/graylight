using Vortice.DXGI;

namespace Graylight.Desktop.Platform;

// The print window's preview, which the document draws its one page into: an IPrintPreviewDxgiPackageTarget, called
// by hand. Disposing releases it.
readonly unsafe struct PreviewTarget(RuntimeObject target) : IDisposable
{
    static readonly Guid Dxgi = new("1A6DD0AD-1E2A-4E99-A5BA-91F17818290E"); // The target's type and its interface.

    const int GetPackageTarget = 4; // Vtable slots in IPrintDocumentPackageTarget, this line and the next.
    const int SetJobPageCount = 3, DrawPage = 4, InvalidatePreview = 5;

    const int FinalPageCount = 0;
    const uint OnlyPage = 1;
    const float Dpi = 96f; // The preview is drawn in device-independent pixels, one to a bitmap pixel.

    // The preview among the targets the print window's document package offers.
    public static PreviewTarget Of(IntPtr documentTarget)
    {
        var package = new RuntimeObject(documentTarget);
        Guid dxgi = Dxgi;
        IntPtr preview;
        RuntimeObject.Check(((delegate* unmanaged<IntPtr, Guid*, Guid*, IntPtr*, int>)package.Method(GetPackageTarget))(
            documentTarget, &dxgi, &dxgi, &preview));
        return new PreviewTarget(new RuntimeObject(preview));
    }

    // There is one page, final, and what the preview showed before is stale.
    public void ShowOnePage()
    {
        RuntimeObject.Check(((delegate* unmanaged<IntPtr, int, uint, int>)target.Method(SetJobPageCount))(
            target.Pointer, FinalPageCount, OnlyPage));
        RuntimeObject.Check(((delegate* unmanaged<IntPtr, int>)target.Method(InvalidatePreview))(target.Pointer));
    }

    public void Draw(IDXGISurface page)
        => RuntimeObject.Check(((delegate* unmanaged<IntPtr, uint, IntPtr, float, float, int>)target.Method(DrawPage))(
            target.Pointer, OnlyPage, page.NativePointer, Dpi, Dpi));

    public void Dispose() => target.Dispose();
}
