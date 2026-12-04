using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Graylight.Domain.Orientation;
using Graylight.Domain.Pixels;
using Graylight.Infrastructure.Decoding.Native;

namespace Graylight.Infrastructure.Decoding;

// Decodes camera RAW files through LibRaw, preferring the embedded preview, which is decoded without touching the
// sensor data; a demosaic runs only when no preview is large enough. Each decode opens its own handle on the
// thread-safe LibRaw build, so concurrent decodes are safe.
static unsafe class RawDecoder
{
    public static IReadOnlyList<string> Extensions { get; } = // LibRaw takes more; each here has orientation covered and was tested.
    [
        ".nef", ".nrw",         // Nikon
        ".dng",                 // Adobe, and every camera that writes it
        ".raf",                 // Fujifilm
        ".cr2",                 // Canon
        ".arw", ".sr2", ".srf", // Sony
        ".pef",                 // Pentax
        ".srw",                 // Samsung
        ".3fr", ".fff",         // Hasselblad
        ".iiq",                 // Phase One
        ".mos",                 // Leaf
        ".mef",                 // Mamiya
        ".erf",                 // Epson
        ".dcr", ".kdc",         // Kodak
        ".orf", ".ori",         // Olympus, OM System; ORI is the single frame kept beside a high-resolution shot
        ".rw2",                 // Panasonic
        ".rwl",                 // Leica, the compacts built on Panasonic's
        ".cr3",                 // Canon since 2018
        ".crw",                 // Canon before 2004
        ".mrw",                 // Minolta
    ];

    public static bool IsAvailable { get; } = Probe(); // False without the LibRaw dll or its VC++ runtime; RAW then goes to WIC.

    static bool Probe()
    {
        try
        {
            _ = LibRawNative.VersionNumber();
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return false;
        }
    }

    public static bool HandlesExtension(string extension)
        => Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);

    // Previews are stored as the sensor saw them, so they are turned upright on the way into the caller's memory.
    // Only a demosaic polls `abandoned`; a preview takes milliseconds.
    public static void DecodeToBgraDestination(string path, BgraDestinationProvider getDestination,
                                               out int width, out int height, Func<bool>? abandoned = null)
    {
        IntPtr handle = Open(path);
        try
        {
            if (TryReadThumb(handle, out RawThumb thumb)
                && PreviewLargeEnough(thumb, LibRawNative.GetWidth(handle), LibRawNative.GetHeight(handle))
                && TryDecodePreview(thumb) is { } preview)
            {
                int orientation = ReadOrientation(handle, path, thumb);
                int previewWidth = thumb.Width, previewHeight = thumb.Height;
                (width, height) = PixelOrientation.TurnedSize(previewWidth, previewHeight, orientation);
                var (destination, rowPitch) = getDestination(width, height);

                if (orientation == 1)
                {
                    BgraRows.Copy(preview, width, height, destination, rowPitch);
                }
                else
                {
                    RowBands.Run(height, (firstRow, rows) => PixelOrientation.WriteRows(
                        preview, previewWidth, previewHeight, orientation, firstRow, rows, destination, rowPitch));
                }
                return;
            }

            Demosaic(handle, path, getDestination, out width, out height, abandoned);
        }
        finally
        {
            LibRawNative.Close(handle);
        }
    }

    // A size × size square covering the image's center, from the embedded preview whenever there is one. The square
    // is turned after the centered crop, which gives the same result as turning the whole preview first.
    public static byte[] DecodeSquareBgra(string path, int size)
    {
        IntPtr handle = Open(path);
        try
        {
            if (TryReadThumb(handle, out RawThumb thumb))
            {
                byte[] square = thumb.IsJpeg
                    ? WicDecoder.DecodeSquareBgra(thumb.Data, size)
                    : WicDecoder.SquareFromBgraPixels(
                        RgbToBgra(thumb.Data, thumb.Width, thumb.Height), thumb.Width, thumb.Height, size);
                return PixelOrientation.Apply(square, size, size, ReadOrientation(handle, path, thumb));
            }

            var full = new DecodedPixels();
            Demosaic(handle, path, full.Provide, out int width, out int height);
            return WicDecoder.SquareFromBgraPixels(full.Pixels, width, height, size);
        }
        finally
        {
            LibRawNative.Close(handle);
        }
    }

    static IntPtr Open(string path)
    {
        IntPtr handle = LibRawNative.Init(0);
        if (handle == IntPtr.Zero) throw new InvalidOperationException("libraw_init failed.");

        int result = LibRawNative.OpenFile(handle, path);
        if (result != LibRawNative.Success)
        {
            LibRawNative.Close(handle);
            throw Failure(result, path, "open");
        }
        return handle;
    }

    // RAF has no container orientation, so when the container says "normal" the embedded JPEG's EXIF is asked: the
    // camera's own block or, if it had none, one LibRaw adds. Both describe the sensor data, so the preview's shape
    // decides whether the orientation applies to the preview.
    static int ReadOrientation(IntPtr handle, string path, in RawThumb thumb)
    {
        int orientation = ReadContainerOrientation(path);
        if (thumb.IsJpeg && orientation == 1) orientation = JpegOrientation.Read(thumb.Data);

        return PreviewOrientation.Of(orientation, thumb.Width, thumb.Height,
                                     LibRawNative.GetWidth(handle), LibRawNative.GetHeight(handle));
    }

    // Opened with sharing because LibRaw holds its own handle on the file meanwhile.
    static int ReadContainerOrientation(string path)
    {
        try
        {
            using FileStream stream = ImageFile.Open(path);
            return ContainerOrientation.Read(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 1;
        }
    }

    // The embedded preview: a JPEG, or 8-bit RGB pixels.
    readonly record struct RawThumb(bool IsJpeg, int Width, int Height, byte[] Data);

    // False when there is no preview, or one that is neither a JPEG with a readable header nor 8-bit RGB. LibRaw
    // states no size for a JPEG, so it is read from the JPEG header, which decodes nothing.
    static bool TryReadThumb(IntPtr handle, out RawThumb thumb)
    {
        thumb = default;
        if (LibRawNative.UnpackThumb(handle) != LibRawNative.Success) return false;

        IntPtr image = LibRawNative.MakeMemThumb(handle, out int error);
        if (image == IntPtr.Zero) return false;
        try
        {
            var header = *(LibRawNative.ProcessedImageHeader*)image;
            if (error != LibRawNative.Success || header.DataSize == 0 || header.DataSize > int.MaxValue) return false;

            byte[] data = new byte[header.DataSize];
            Marshal.Copy(image + LibRawNative.ProcessedDataOffset, data, 0, data.Length);

            if (header.Type == LibRawNative.ImageJpeg)
            {
                bool readable = WicDecoder.TryGetImageSize(data, out int width, out int height);
                thumb = new RawThumb(true, width, height, data);
                return readable;
            }

            thumb = new RawThumb(false, header.Width, header.Height, data);
            return header.Type == LibRawNative.ImageBitmap && header.Colors == 3 && header.Bits == 8
                && header.Width > 0 && header.Height > 0
                && (long)header.Width * header.Height * 3 <= data.LongLength;
        }
        finally
        {
            LibRawNative.ClearMem(image);
        }
    }

    // The preview's pixels, not yet turned upright.
    static byte[]? TryDecodePreview(in RawThumb thumb)
    {
        if (!thumb.IsJpeg) return RgbToBgra(thumb.Data, thumb.Width, thumb.Height);

        try
        {
            return WicDecoder.DecodeToBgra(thumb.Data);
        }
        catch
        {
            return null; // a corrupt embedded JPEG: the demosaic still shows the picture
        }
    }

    // At least a quarter of the sensor's pixels (half of each side) cannot be told from a demosaic at fit-to-window
    // sizes. Pixel counts rather than sides are compared, so a preview stored upright counts as one stored sideways.
    static bool PreviewLargeEnough(in RawThumb thumb, int sensorWidth, int sensorHeight)
        => (long)thumb.Width * thumb.Height * 4 >= (long)sensorWidth * sensorHeight;

    // LibRaw calls its progress handler between stages; the handler asks `abandoned` and makes LibRaw stop, which
    // surfaces as an OperationCanceledException.
    static void Demosaic(IntPtr handle, string path, BgraDestinationProvider getDestination,
                         out int width, out int height, Func<bool>? abandoned = null)
    {
        if (abandoned is null)
        {
            Develop(handle, path, getDestination, out width, out height);
            return;
        }

        GCHandle asked = GCHandle.Alloc(abandoned);
        LibRawNative.SetProgressHandler(handle, &StopWhenAbandoned, GCHandle.ToIntPtr(asked));
        try
        {
            Develop(handle, path, getDestination, out width, out height);
        }
        finally
        {
            asked.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static int StopWhenAbandoned(IntPtr asked, int stage, int iteration, int expected)
        => ((Func<bool>)GCHandle.FromIntPtr(asked).Target!)() ? 1 : 0;

    // LibRaw turns the image upright itself here. The C API has no "use camera white balance" switch; copying the
    // camera multipliers into the user ones is its equivalent, without which indoor shots come out visibly warm.
    // The pixels go from LibRaw's memory straight into the caller's, with no intermediate array.
    static void Develop(IntPtr handle, string path, BgraDestinationProvider getDestination,
                        out int width, out int height)
    {
        Check(LibRawNative.Unpack(handle), path, "unpack");

        if (LibRawNative.GetCamMul(handle, 0) > 0.0001f)
        {
            for (int i = 0; i < 4; i++)
                LibRawNative.SetUserMul(handle, i, LibRawNative.GetCamMul(handle, i));
        }

        Check(LibRawNative.DcrawProcess(handle), path, "process");

        IntPtr image = LibRawNative.MakeMemImage(handle, out int error);
        if (image == IntPtr.Zero) throw Failure(error, path, "make_mem_image");
        try
        {
            Check(error, path, "make_mem_image");

            var header = *(LibRawNative.ProcessedImageHeader*)image;
            if (header.Type != LibRawNative.ImageBitmap || header.Colors != 3 || header.Bits != 8
                || (long)header.Width * header.Height * 3 > header.DataSize)
            {
                throw new NotSupportedException(
                    $"Unexpected LibRaw output for '{path}': type={header.Type}, colors={header.Colors}, bits={header.Bits}.");
            }

            int pictureWidth = width = header.Width;
            height = header.Height;
            IntPtr rgb = image + LibRawNative.ProcessedDataOffset;
            var (destination, rowPitch) = getDestination(width, height);
            RowBands.Run(height, (firstRow, rows)
                => WriteBgraRows(rgb, pictureWidth, firstRow, rows, destination, rowPitch));
        }
        finally
        {
            LibRawNative.ClearMem(image);
        }
    }

    static byte[] RgbToBgra(byte[] rgb, int width, int height)
    {
        byte[] bgra = new byte[width * height * 4];
        fixed (byte* source = rgb, target = bgra)
            WriteBgraRows((IntPtr)source, width, 0, height, (IntPtr)target, (uint)(width * 4));
        return bgra;
    }

    static void WriteBgraRows(IntPtr rgb, int width, int firstRow, int rowCount, IntPtr destination, uint rowPitch)
    {
        for (int y = firstRow; y < firstRow + rowCount; y++)
        {
            byte* source = (byte*)rgb + (long)y * width * 3;
            uint* target = (uint*)((byte*)destination + y * (long)rowPitch);
            for (int x = 0; x < width; x++, source += 3)
                target[x] = 0xFF000000u | (uint)(source[0] << 16) | (uint)(source[1] << 8) | source[2];
        }
    }

    static void Check(int result, string path, string stage)
    {
        if (result == LibRawNative.CancelledByCallback) throw new OperationCanceledException();
        if (result != LibRawNative.Success) throw Failure(result, path, stage);
    }

    static InvalidOperationException Failure(int result, string path, string stage)
        => new($"LibRaw {stage} failed for '{path}': {LibRawNative.StrError(result)} ({result})");
}
