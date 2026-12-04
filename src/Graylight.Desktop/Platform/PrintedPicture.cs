using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Graylight.Infrastructure.Decoding;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Mathematics;
using Vortice.WIC;
using D2DPixelFormat = Vortice.DCommon.PixelFormat;
using Format = Vortice.DXGI.Format;
using WicPixelFormat = Vortice.WIC.PixelFormat;

namespace Graylight.Desktop.Platform;

// A picture on its page: drawn into a bitmap for the print window's preview, and into the document that goes to the
// printer. It is decoded on first use, once, and lies on a white page as large as the printable part allows.
sealed class PrintedPicture(Direct2DDevice direct2D, string path) : IDisposable
{
    static readonly Color4 White = new(1f, 1f, 1f, 1f);

    ID2D1Bitmap1? _picture;

    public string Path => path;

    // The page at the size the preview asks for, in pixels of 96 to the inch. The caller releases the bitmap.
    public ID2D1Bitmap1 Preview(PageDescription page, float width, float height)
    {
        var target = new BitmapProperties1(new D2DPixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied), 96, 96,
                                           BitmapOptions.Target);
        ID2D1Bitmap1 preview = direct2D.Context.CreateBitmap(
            new SizeI((int)MathF.Ceiling(width), (int)MathF.Ceiling(height)), IntPtr.Zero, 0, target);
        Draw(preview, page, Matrix3x2.CreateScale(width / page.PageWidth));
        return preview;
    }

    // Direct2D writes the page into the print window's document package, as XPS.
    public void Print(IntPtr documentTarget, PageDescription page)
    {
        using ID2D1CommandList commands = direct2D.Context.CreateCommandList();
        Draw(commands, page, Matrix3x2.Identity);
        commands.Close();

        Marshal.AddRef(documentTarget); // The wrapper releases what it is given; the target is the caller's.
        using var target = new ComObject(documentTarget);
        using ID2D1PrintControl printer = direct2D.Device.CreatePrintControl(direct2D.Imaging, target, null);
        printer.AddPage(commands, new Vortice.Mathematics.Size(page.PageWidth, page.PageHeight), null, out _, out _);
        printer.Close();
    }

    void Draw(ID2D1Image target, PageDescription page, Matrix3x2 scale)
    {
        ID2D1Bitmap1 picture = _picture ??= Decode();
        RectangleF area = page.PictureArea(picture.PixelSize.Width, picture.PixelSize.Height);

        ID2D1DeviceContext context = direct2D.Context;
        context.Target = target;
        context.Transform = scale;
        context.BeginDraw();
        context.Clear(White);
        context.DrawBitmap(picture, new RawRectF(area.Left, area.Top, area.Right, area.Bottom), 1f,
                           InterpolationMode.HighQualityCubic, null, null);
        context.EndDraw();
        context.Target = null;
    }

    // The decoders give straight alpha, which Direct2D does not draw; WIC premultiplies it on the way in.
    ID2D1Bitmap1 Decode()
    {
        IntPtr pixels = IntPtr.Zero;
        uint pitch = 0;
        try
        {
            ImageDecoder.DecodeToBgraDestination(path, (width, height) =>
            {
                Marshal.FreeHGlobal(pixels); // asked again when one decoder fails and the next retries
                pitch = (uint)width * 4;
                pixels = Marshal.AllocHGlobal((nint)pitch * height);
                return (pixels, pitch);
            }, out int width, out int height);

            using IWICBitmap straight = direct2D.Imaging.CreateBitmapFromMemory(
                (uint)width, (uint)height, WicPixelFormat.Format32bppBGRA, pitch, pitch * (uint)height, pixels);
            using IWICFormatConverter premultiplied = direct2D.Imaging.CreateFormatConverter();
            premultiplied.Initialize(straight, WicPixelFormat.Format32bppPBGRA);
            return direct2D.Context.CreateBitmapFromWicBitmap(premultiplied, null);
        }
        finally
        {
            Marshal.FreeHGlobal(pixels);
        }
    }

    public void Dispose() => _picture?.Dispose();
}
