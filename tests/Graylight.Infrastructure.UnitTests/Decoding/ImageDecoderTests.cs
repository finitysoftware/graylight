using System.Drawing;
using System.Drawing.Imaging;
using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using Vortice.WIC;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Decoding;

public sealed class ImageDecoderTests : IDisposable
{
    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    static readonly Color Teal = Color.FromArgb(255, 51, 102, 153);

    const string TealGif = "R0lGODdhCAAEAIEAADNmmQAAAAAAAAAAACwAAAAACAAEAAAIDAABCBxIsKDBgwQDAgA7"; // GDI+ would dither it.

    static ImageFormat FormatOf(string extension) => extension switch
    {
        ".png" => ImageFormat.Png,
        ".bmp" => ImageFormat.Bmp,
        ".tif" => ImageFormat.Tiff,
        _ => ImageFormat.Jpeg,
    };

    // An ICO file holding the given square PNG images, in that order.
    static byte[] Icon(params (int Size, byte[] Png)[] images)
    {
        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write((ushort)0);
        writer.Write((ushort)1); // an icon, not a cursor
        writer.Write((ushort)images.Length);

        int offset = 6 + 16 * images.Length;
        foreach (var (size, png) in images)
        {
            writer.Write((byte)size);
            writer.Write((byte)size);
            writer.Write((ushort)0);  // no palette; reserved
            writer.Write((ushort)1);  // colour planes
            writer.Write((ushort)32); // bits per pixel
            writer.Write(png.Length);
            writer.Write(offset);
            offset += png.Length;
        }
        foreach (var (_, png) in images) writer.Write(png);
        return file.ToArray();
    }

    // An icon with a small red picture ahead of a larger teal one.
    string IconWithTwoSizes()
    {
        byte[] small = File.ReadAllBytes(_images.SaveSolid("small.png", 16, 16, Color.Red, ImageFormat.Png));
        byte[] large = File.ReadAllBytes(_images.SaveSolid("large.png", 48, 48, Teal, ImageFormat.Png));
        return _images.WriteBytes("two.ico", Icon((16, small), (48, large)));
    }

    // A metafile is a valid picture that WIC has no codec for, so no decoder in the chain reads it.
    string SaveMetafile(string fileName, int width, int height, Color color)
    {
        string path = _images.PathFor(fileName);
        using var screen = Graphics.FromHwnd(IntPtr.Zero);
        IntPtr hdc = screen.GetHdc();
        try
        {
            using var metafile = new Metafile(path, hdc,
                new Rectangle(0, 0, width, height), MetafileFrameUnit.Pixel);
            using var g = Graphics.FromImage(metafile);
            using var brush = new SolidBrush(color);
            g.FillRectangle(brush, 0, 0, width, height);
        }
        finally
        {
            screen.ReleaseHdc(hdc);
        }
        return path;
    }

    static void AssertRoughly(Color expected, byte[] bgra, int pixelIndex, int tolerance)
    {
        Assert.InRange(bgra[pixelIndex * 4], expected.B - tolerance, expected.B + tolerance);
        Assert.InRange(bgra[pixelIndex * 4 + 1], expected.G - tolerance, expected.G + tolerance);
        Assert.InRange(bgra[pixelIndex * 4 + 2], expected.R - tolerance, expected.R + tolerance);
        Assert.Equal(255, bgra[pixelIndex * 4 + 3]);
    }

    // Decodes into rows wider than the pixels, as the renderer provides them.
    static byte[] Decode(string path, out int width, out int height)
    {
        using var target = new PixelDestination(rowPadding: 8);
        ImageDecoder.DecodeToBgraDestination(path, target.Provide, out width, out height);
        return target.Pixels();
    }

    [Fact]
    public void SupportedExtensions_HoldTheBaseFormatsAndThoseOfTheBundledDecoders()
    {
        string[] expected =
        [
            ".png", ".apng", ".jpg", ".jpeg", ".jpe", ".jfif", ".mpo", ".bmp", ".dib", ".gif", ".tif", ".tiff", ".ico",
            ".jxr", ".wdp", ".dds", ".tga", ".webp", ".nef", ".nrw", ".dng", ".raf",
        ];

        Assert.All(expected, extension => Assert.Contains(extension, ImageDecoder.SupportedExtensions));
        Assert.Contains(".JPG", ImageDecoder.SupportedExtensions);
        Assert.DoesNotContain(".txt", ImageDecoder.SupportedExtensions);
    }

    [Fact]
    public void SupportedExtensions_OfferHeicOnlyWhenItsCodecIsInstalled()
    {
        Assert.Equal(WicCodecs.HasHeif, ImageDecoder.SupportedExtensions.Contains(".heic"));
        Assert.Equal(WicCodecs.HasHeif, ImageDecoder.SupportedExtensions.Contains(".heif"));
        Assert.Equal(WicCodecs.HasHeif, ImageDecoder.SupportedExtensions.Contains(".hif")); // what cameras call it
    }

    [Fact]
    public void SupportedExtensions_OfferAvifAndJpegXlOnlyWhenTheirCodecsAreInstalled()
    {
        Assert.Equal(WicCodecs.HasAvif, ImageDecoder.SupportedExtensions.Contains(".avif"));
        Assert.Equal(WicCodecs.HasJpegXl, ImageDecoder.SupportedExtensions.Contains(".jxl"));
    }

    // The HEIF container alone does not say whether an AVIF opens: its pictures need the separate AV1 codec.
    [Fact]
    public void HasAvif_IsWhetherAnAvifActuallyDecodes()
    {
        string path = _images.WriteBytes("sample.avif", Convert.FromBase64String(FormatSamples.Avif));
        bool decodes;
        try
        {
            byte[] pixels = Decode(path, out int width, out int height);
            Assert.Equal((16, 16), (width, height));
            AssertRoughly(Color.FromArgb(255, 40, 80, 120), pixels, 0, 10);
            decodes = true;
        }
        catch (SharpGen.Runtime.SharpGenException)
        {
            decodes = false;
        }

        Assert.Equal(decodes, WicCodecs.HasAvif);
    }

    // JPEG XR and DDS are WIC's own codecs; these tests show what listing them rests on.
    [Theory]
    [InlineData(".jxr")]
    [InlineData(".wdp")]
    public void Decode_JpegXr_ReturnsItsPixels(string extension)
    {
        string path = _images.PathFor("image" + extension);
        using (var factory = new IWICImagingFactory())
        using (FileStream stream = File.Create(path))
        using (IWICBitmapEncoder encoder = factory.CreateEncoder(ContainerFormatGuids.Wmp, stream))
        {
            using IWICBitmapFrameEncode frame = encoder.CreateNewFrame(out _);
            frame.Initialize();
            frame.SetSize(8, 4);
            Guid format = Vortice.WIC.PixelFormat.Format24bppBGR;
            frame.SetPixelFormat(ref format);
            frame.WritePixels(4, 24, Enumerable.Repeat(new[] { Teal.B, Teal.G, Teal.R }, 32).SelectMany(p => p).ToArray());
            frame.Commit();
            encoder.Commit();
        }

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal((8, 4), (width, height));
        AssertRoughly(Teal, pixels, 0, 2);
        AssertRoughly(Teal, pixels, 8 * 4 - 1, 2);
    }

    [Fact]
    public void Decode_DdsWithBlockCompression_ReturnsItsPixels()
    {
        string path = _images.WriteBytes("texture.dds", Convert.FromBase64String(FormatSamples.DdsDxt1));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal((4, 4), (width, height));
        AssertRoughly(Color.FromArgb(255, 255, 0, 0), pixels, 0, 0);
        AssertRoughly(Color.FromArgb(255, 255, 0, 0), pixels, 15, 0);
    }

    // An MPO (a 3D pair, say) is a JPEG that names its other pictures in an APP2 "MPF" segment and has them appended
    // whole. The segment goes behind the first one, which starts at byte 2 and states its length at 4.
    [Fact]
    public void Decode_MpoWithSeveralPictures_ShowsTheFirst()
    {
        byte[] first = File.ReadAllBytes(_images.SaveSolid("first.jpg", 8, 4, Teal, ImageFormat.Jpeg));
        byte[] second = File.ReadAllBytes(_images.SaveSolid("second.jpg", 16, 16, Color.Red, ImageFormat.Jpeg));

        int behindFirstSegment = 4 + (first[4] << 8 | first[5]);
        byte[] index = [0xFF, 0xE2, 0, 10, (byte)'M', (byte)'P', (byte)'F', 0, (byte)'I', (byte)'I', 42, 0];
        byte[] file = [.. first[..behindFirstSegment], .. index, .. first[behindFirstSegment..], .. second];
        string path = _images.WriteBytes("pair.mpo", file);

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal((8, 4), (width, height));
        AssertRoughly(Teal, pixels, 0, 6);
        AssertRoughly(Teal, pixels, 8 * 4 - 1, 6);
    }

    [Theory]
    [InlineData(".png", 0)]
    [InlineData(".bmp", 0)]
    [InlineData(".gif", 0)]
    [InlineData(".tif", 0)]
    [InlineData(".jpg", 6)] // lossy
    public void Decode_EveryBaseFormat_ReturnsItsPixels(string extension, int tolerance)
    {
        string path = extension == ".gif"
            ? _images.WriteBytes("image.gif", Convert.FromBase64String(TealGif))
            : _images.SaveSolid("image" + extension, 8, 4, Teal, FormatOf(extension));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal(8, width);
        Assert.Equal(4, height);
        Assert.Equal(8 * 4 * 4, pixels.Length);
        AssertRoughly(Teal, pixels, 0, tolerance);
        AssertRoughly(Teal, pixels, 8 * 4 - 1, tolerance);
    }

    [Fact]
    public void Decode_IconWithSeveralSizes_ShowsTheLargest()
    {
        byte[] pixels = Decode(IconWithTwoSizes(), out int width, out int height);

        Assert.Equal((48, 48), (width, height));
        AssertRoughly(Teal, pixels, 0, 0);
        AssertRoughly(Teal, pixels, 48 * 48 - 1, 0);
    }

    [Fact]
    public void DecodeSquareBgra_IconWithSeveralSizes_IsCutFromTheLargest()
    {
        byte[] square = ImageDecoder.DecodeSquareBgra(IconWithTwoSizes(), 8);

        AssertRoughly(Teal, square, 0, 1);
        AssertRoughly(Teal, square, 8 * 8 - 1, 1);
    }

    // As the viewer's own icon is read from its resources.
    [Fact]
    public void DecodeSquareBgra_IconHeldInMemory_IsCutFromTheLargest()
    {
        byte[] square = ImageDecoder.DecodeSquareBgra(File.ReadAllBytes(IconWithTwoSizes()), 8);

        AssertRoughly(Teal, square, 0, 1);
        AssertRoughly(Teal, square, 8 * 8 - 1, 1);
    }

    [Fact]
    public void Decode_NotAnImage_Throws()
    {
        string path = _images.WriteBytes("broken.png", [1, 2, 3, 4, 5, 6, 7, 8]);

        Assert.ThrowsAny<Exception>(() => Decode(path, out _, out _));
    }

    [Fact]
    public void DecodeSquareBgra_ReturnsSquareOfRequestedSize()
    {
        string path = _images.SaveSolid("wide.png", 8, 4, Teal, ImageFormat.Png);

        Assert.Equal(TestImages.Bgra(Teal, 3 * 3), ImageDecoder.DecodeSquareBgra(path, 3));
    }

    [Fact]
    public void Decode_NonRawFileWithRawExtension_FallsBackToWic()
    {
        string png = _images.SaveSolid("source.png", 8, 4, Teal, ImageFormat.Png);
        string path = _images.WriteBytes("mislabelled.nef", File.ReadAllBytes(png));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal(8, width);
        Assert.Equal(4, height);
        Assert.Equal(TestImages.Bgra(Teal, 8 * 4), pixels);
    }

    [Fact]
    public void DecodeSquareBgra_NonRawFileWithRawExtension_FallsBackToWic()
    {
        string png = _images.SaveSolid("source.png", 8, 4, Teal, ImageFormat.Png);
        string path = _images.WriteBytes("mislabelled.raf", File.ReadAllBytes(png));

        Assert.Equal(TestImages.Bgra(Teal, 3 * 3), ImageDecoder.DecodeSquareBgra(path, 3));
    }

    [Fact]
    public void Decode_NonWebpFileWithWebpExtension_FallsBackToWic()
    {
        string png = _images.SaveSolid("source.png", 8, 4, Teal, ImageFormat.Png);
        string path = _images.WriteBytes("mislabelled.webp", File.ReadAllBytes(png));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal(8, width);
        Assert.Equal(4, height);
        Assert.Equal(TestImages.Bgra(Teal, 8 * 4), pixels);
    }

    [Fact]
    public void DecodeSquareBgra_NonWebpFileWithWebpExtension_FallsBackToWic()
    {
        string png = _images.SaveSolid("source.png", 8, 4, Teal, ImageFormat.Png);
        string path = _images.WriteBytes("mislabelled.webp", File.ReadAllBytes(png));

        Assert.Equal(TestImages.Bgra(Teal, 3 * 3), ImageDecoder.DecodeSquareBgra(path, 3));
    }

    [Fact]
    public void Decode_FormatWicCannotRead_Throws()
    {
        string path = SaveMetafile("drawing.emf", 8, 4, Teal);

        Assert.ThrowsAny<Exception>(() => Decode(path, out _, out _));
    }

    [Fact]
    public void DecodeSquareBgra_FormatWicCannotRead_Throws()
    {
        string path = SaveMetafile("drawing.emf", 64, 32, Teal);

        Assert.ThrowsAny<Exception>(() => ImageDecoder.DecodeSquareBgra(path, 5));
    }
}
