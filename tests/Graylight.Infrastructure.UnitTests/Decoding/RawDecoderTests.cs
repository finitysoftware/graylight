using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using static Graylight.TestSupport.DngBuilder;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Decoding;

// Runs the bundled LibRaw against the small hand-built DNG files of DngBuilder.
public sealed class RawDecoderTests : IDisposable
{
    const int SensorWidth = 64;
    const int SensorHeight = 48;

    static readonly Color PreviewColor = Color.FromArgb(255, 200, 60, 20);

    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    static byte[] BuildDng(Preview? preview = null, ushort orientation = 1)
        => DngBuilder.Build(SensorWidth, SensorHeight, preview, orientation);

    static JpegPreview SolidJpeg(int width, int height)
        => Jpeg(width, height, (_, _) => PreviewColor);

    // Red on the left half, blue on the right.
    static JpegPreview SplitJpeg()
        => Jpeg(SensorWidth, SensorHeight, (x, _) => x < SensorWidth / 2 ? Color.Red : Color.Blue);

    // Inserts an EXIF APP1 segment that holds nothing but the orientation.
    static JpegPreview WithExifOrientation(JpegPreview preview, ushort orientation)
    {
        byte[] exif =
        [
            (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0,          // TIFF header, IFD0 at 8
            1, 0,                                              // one entry
            0x12, 0x01, 3, 0, 1, 0, 0, 0, (byte)orientation, 0, 0, 0,
            0, 0, 0, 0,                                        // no next IFD
        ];
        int length = exif.Length + 2;
        byte[] data =
        [
            .. preview.Data.AsSpan(0, 2),                      // SOI
            0xFF, 0xE1, (byte)(length >> 8), (byte)length,
            .. exif,
            .. preview.Data.AsSpan(2),
        ];
        return new JpegPreview(preview.Width, preview.Height, data);
    }

    static RgbPreview SolidRgb(int width, int height)
    {
        byte[] data = new byte[width * height * 3];
        for (int i = 0; i < data.Length; i += 3)
        {
            data[i] = PreviewColor.R;
            data[i + 1] = PreviewColor.G;
            data[i + 2] = PreviewColor.B;
        }
        return new RgbPreview(width, height, data);
    }

    string Dng(string name, Preview? preview = null, ushort orientation = 1)
        => _images.WriteBytes(name, BuildDng(preview, orientation));

    // Decodes as the viewer does: into the caller's memory, whose rows are wider than the pixels they hold.
    static byte[] Decode(string path, out int width, out int height)
    {
        using var target = new PixelDestination(rowPadding: 12);
        RawDecoder.DecodeToBgraDestination(path, target.Provide, out width, out height);
        return target.Pixels();
    }

    static (byte B, byte G, byte R, byte A) PixelAt(byte[] bgra, int width, int x, int y)
    {
        int i = (y * width + x) * 4;
        return (bgra[i], bgra[i + 1], bgra[i + 2], bgra[i + 3]);
    }

    static void AssertPreviewColor(byte[] bgra, int width, int x, int y)
    {
        var (b, g, r, a) = PixelAt(bgra, width, x, y);
        Assert.InRange(r, PreviewColor.R - 12, PreviewColor.R + 12);
        Assert.InRange(g, PreviewColor.G - 12, PreviewColor.G + 12);
        Assert.InRange(b, PreviewColor.B - 12, PreviewColor.B + 12);
        Assert.Equal(255, a);
    }

    // The uniformly grey sensor frame develops to a bright, nearly neutral colour, far from the saturated preview.
    static void AssertDemosaiced(byte[] bgra, int width, int x, int y)
    {
        var (b, g, r, a) = PixelAt(bgra, width, x, y);
        Assert.True(g > 150 && b > 150 && r > 150, $"expected a developed pixel, got ({r}, {g}, {b})");
        Assert.Equal(255, a);
    }

    static void AssertRed(byte[] bgra, int width, int x, int y)
    {
        var (b, _, r, _) = PixelAt(bgra, width, x, y);
        Assert.True(r > 200 && b < 60, $"expected red at ({x}, {y}), got r={r} b={b}");
    }

    static void AssertBlue(byte[] bgra, int width, int x, int y)
    {
        var (b, _, r, _) = PixelAt(bgra, width, x, y);
        Assert.True(b > 200 && r < 60, $"expected blue at ({x}, {y}), got r={r} b={b}");
    }

    [Fact]
    public void IsAvailable_WithTheBundledLibRaw_IsTrue() => Assert.True(RawDecoder.IsAvailable);

    [Fact]
    public void Extensions_AreTheCameraFormatsTheViewerOpens()
    {
        Assert.Equal(
            [
                ".nef", ".nrw", ".dng", ".raf",
                ".cr2", ".arw", ".sr2", ".srf", ".pef", ".srw", ".3fr", ".fff", ".iiq", ".mos", ".mef", ".erf",
                ".dcr", ".kdc",
                ".orf", ".ori", ".rw2", ".rwl",
                ".cr3", ".crw", ".mrw",
            ],
            RawDecoder.Extensions);
    }

    // These formats are TIFF like DNG, so the DNG stands in: this proves the extension reaches LibRaw and IFD0's
    // orientation is applied, not a maker's compression. The preview's own EXIF says normal; without it LibRaw adds
    // EXIF with the orientation it worked out, and the picture would come out upright whatever the container said.
    [Theory]
    [InlineData(".cr2")]
    [InlineData(".arw")]
    [InlineData(".sr2")]
    [InlineData(".srf")]
    [InlineData(".pef")]
    [InlineData(".srw")]
    [InlineData(".3fr")]
    [InlineData(".fff")]
    [InlineData(".iiq")]
    [InlineData(".mos")]
    [InlineData(".mef")]
    [InlineData(".erf")]
    [InlineData(".dcr")]
    [InlineData(".kdc")]
    public void ImageDecoder_TiffBasedRawOfAPortraitShot_IsDecodedByLibRawAndTurnedUpright(string extension)
    {
        string path = Dng("portrait" + extension, WithExifOrientation(SplitJpeg(), 1), orientation: 6);
        using var target = new PixelDestination();

        ImageDecoder.DecodeToBgraDestination(path, target.Provide, out int width, out int height);

        Assert.Equal((SensorHeight, SensorWidth), (width, height));
        AssertRed(target.Pixels(), width, width / 2, 8);
        AssertBlue(target.Pixels(), width, width / 2, height - 8);
    }

    // Olympus and Panasonic files are TIFF but for the magic number in bytes 2 and 3, so the patched DNG stands in.
    [Theory]
    [InlineData(".orf", (byte)'R', (byte)'O')]
    [InlineData(".orf", (byte)'R', (byte)'S')]
    [InlineData(".ori", (byte)'R', (byte)'O')] // the original frame an Olympus keeps beside a high-resolution shot
    [InlineData(".rw2", (byte)0x55, (byte)0)]
    [InlineData(".rwl", (byte)0x55, (byte)0)]
    public void ImageDecoder_RawWithItsOwnTiffHeader_IsTurnedUprightAsWell(string extension, byte third, byte fourth)
    {
        byte[] file = BuildDng(WithExifOrientation(SplitJpeg(), 1), orientation: 6);
        file[2] = third;
        file[3] = fourth;
        string path = _images.WriteBytes("portrait" + extension, file);
        using var target = new PixelDestination();

        ImageDecoder.DecodeToBgraDestination(path, target.Provide, out int width, out int height);

        Assert.Equal((SensorHeight, SensorWidth), (width, height));
        AssertRed(target.Pixels(), width, width / 2, 8);
        AssertBlue(target.Pixels(), width, width / 2, height - 8);
    }

    [Theory]
    [InlineData(".nef", true)]
    [InlineData(".NRW", true)]
    [InlineData(".dng", true)]
    [InlineData(".Raf", true)]
    [InlineData(".jpg", false)]
    [InlineData("", false)]
    public void HandlesExtension_AcceptsTheRawExtensionsInAnyCase(string extension, bool expected)
        => Assert.Equal(expected, RawDecoder.HandlesExtension(extension));

    [Fact]
    public void Decode_RawWithoutPreview_IsDemosaiced()
    {
        byte[] pixels = Decode(Dng("plain.dng"), out int width, out int height);

        Assert.Equal(SensorWidth, width);
        Assert.Equal(SensorHeight, height);
        Assert.Equal(width * height * 4, pixels.Length);
        AssertDemosaiced(pixels, width, width / 2, height / 2);
    }

    [Fact]
    public void Decode_RawWithFullSizeJpegPreview_ShowsThePreview()
    {
        string path = Dng("preview.dng", SolidJpeg(SensorWidth, SensorHeight));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal(SensorWidth, width);
        Assert.Equal(SensorHeight, height);
        AssertPreviewColor(pixels, width, width / 2, height / 2);
    }

    [Fact]
    public void Decode_PreviewMuchSmallerThanTheSensor_IsRejectedInFavourOfDemosaic()
    {
        string path = Dng("thumb.dng", SolidJpeg(16, 12));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal(SensorWidth, width);
        Assert.Equal(SensorHeight, height);
        AssertDemosaiced(pixels, width, width / 2, height / 2);
    }

    [Fact]
    public void Decode_PreviewAtHalfTheLinearResolution_IsStillAccepted()
    {
        string path = Dng("half.dng", SolidJpeg(SensorWidth / 2, SensorHeight / 2));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal(SensorWidth / 2, width);
        Assert.Equal(SensorHeight / 2, height);
        AssertPreviewColor(pixels, width, width / 2, height / 2);
    }

    [Fact]
    public void Decode_CorruptEmbeddedJpeg_FallsBackToDemosaic()
    {
        var corrupt = new JpegPreview(SensorWidth, SensorHeight, new byte[600]);

        byte[] pixels = Decode(Dng("corrupt.dng", corrupt),
                                                out int width, out int height);

        Assert.Equal(SensorWidth, width);
        Assert.Equal(SensorHeight, height);
        AssertDemosaiced(pixels, width, width / 2, height / 2);
    }

    [Fact]
    public void Decode_UncompressedRgbPreview_ShowsThePreview()
    {
        string path = Dng("rgb.dng", SolidRgb(SensorWidth, SensorHeight));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal(SensorWidth, width);
        Assert.Equal(SensorHeight, height);
        Assert.Equal(TestImages.Bgra(PreviewColor, width * height), pixels);
    }

    [Fact]
    public void Decode_NotARawFile_Throws()
    {
        string png = _images.SaveSolid("image.png", 8, 8, Color.Gray, ImageFormat.Png);

        Assert.Throws<InvalidOperationException>(() => Decode(png, out _, out _));
        Assert.Throws<InvalidOperationException>(() => RawDecoder.DecodeSquareBgra(png, 8));
    }

    // LibRaw returns three bytes a pixel; widening to four in an array before copying would hold the picture once more
    // than needed. The sensor is dark above and bright below, so a row written from the wrong place shows.
    [Fact]
    public void Decode_OfADemosaicedPicture_GoesStraightIntoTheCallersMemory()
    {
        const int width = 800, height = 600, pitch = width * 4 + 12;
        string path = _images.WriteBytes("large.dng", DngBuilder.Build(
            width, height, sensorRow: y => (byte)(y < height / 2 ? 8 : 230)));
        using (var warmUp = new PixelDestination())
            RawDecoder.DecodeToBgraDestination(path, warmUp.Provide, out _, out _);

        IntPtr memory = Marshal.AllocHGlobal(pitch * height);
        try
        {
            Marshal.Copy(new byte[pitch * height], 0, memory, pitch * height); // zeroed: a row left out shows
            BgraDestinationProvider intoIt = (_, _) => (memory, pitch);

            long before = GC.GetAllocatedBytesForCurrentThread();
            RawDecoder.DecodeToBgraDestination(path, intoIt, out int decodedWidth, out int decodedHeight);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.True(allocated < width * height, $"allocated {allocated} bytes for a picture of {width * height * 4}");
            Assert.Equal((width, height), (decodedWidth, decodedHeight));
            foreach (int row in new[] { 0, height / 2 - 8, height / 2 + 8, height - 1 })
            {
                byte[] pixels = new byte[width * 4];
                Marshal.Copy(memory + row * pitch, pixels, 0, pixels.Length);
                foreach (int x in new[] { 4, width - 5 })
                {
                    var (b, g, r, a) = PixelAt(pixels, width, x, 0);
                    bool bright = g > 150 && b > 150 && r > 150, dark = g < 100 && b < 100 && r < 100;
                    Assert.True(row < height / 2 ? dark : bright, $"row {row}, column {x}: ({r}, {g}, {b})");
                    Assert.Equal(255, a);
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    // LibRaw asks between the stages of its work whether it is to go on.
    [Fact]
    public void Decode_OfAFileNobodyWantsAnyMore_StopsPartWayAndSaysSo()
    {
        string path = Dng("plain.dng");
        using var target = new PixelDestination();
        int asked = 0, destinations = 0;

        Assert.Throws<OperationCanceledException>(() => RawDecoder.DecodeToBgraDestination(
            path,
            (width, height) =>
            {
                destinations++;
                return target.Provide(width, height);
            },
            out _, out _,
            abandoned: () => ++asked >= 2));

        Assert.Equal(2, asked);        // asked once, went on, asked again, stopped
        Assert.Equal(0, destinations); // and never got as far as a picture
    }

    [Fact]
    public void Decode_OfAFileThatIsStillWanted_IsAskedAndGoesOnToTheEnd()
    {
        string path = Dng("plain.dng");
        using var target = new PixelDestination();
        int asked = 0;

        RawDecoder.DecodeToBgraDestination(path, target.Provide, out int width, out int height,
                                           abandoned: () => { asked++; return false; });

        Assert.True(asked > 2, $"asked {asked} times");
        AssertDemosaiced(target.Pixels(), width, width / 2, height / 2);
    }

    // A preview needs no demosaic and is there in milliseconds; there is nothing to give up.
    [Fact]
    public void Decode_OfAFileShownByItsPreview_AsksNobody()
    {
        string path = Dng("preview.dng", SolidJpeg(SensorWidth, SensorHeight));
        using var target = new PixelDestination();
        int asked = 0;

        RawDecoder.DecodeToBgraDestination(path, target.Provide, out int width, out int height,
                                           abandoned: () => { asked++; return true; });

        Assert.Equal(0, asked);
        AssertPreviewColor(target.Pixels(), width, width / 2, height / 2);
    }

    // A file that was given up did not fail: no other decoder is to try it.
    [Fact]
    public void ImageDecoder_CameraFileGivenUp_IsNotHandedToAnotherDecoder()
    {
        string path = Dng("plain.dng");
        using var target = new PixelDestination();

        Assert.Throws<OperationCanceledException>(() => ImageDecoder.DecodeToBgraDestination(
            path, target.Provide, out _, out _, abandoned: () => true));
    }

    [Fact]
    public void Decode_PreviewOfAPortraitShot_IsRotatedUpright()
    {
        string path = Dng("portrait.dng", SplitJpeg(), orientation: 6); // rotate 90° clockwise

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal(SensorHeight, width);
        Assert.Equal(SensorWidth, height);
        AssertRed(pixels, width, width / 2, 8);            // the left half ends up on top
        AssertBlue(pixels, width, width / 2, height - 8);
    }

    // A preview is turned on its way into the caller's memory; turning it first would hold a 24-megapixel picture
    // twice, a hundred megabytes each time.
    [Fact]
    public void Decode_PreviewThatHasToBeTurned_IsHeldOnceAndNotTwice()
    {
        const int width = 800, height = 600;
        string path = _images.WriteBytes("large.dng", DngBuilder.Build(
            width, height, Jpeg(width, height, (x, _) => x < width / 2 ? Color.Red : Color.Blue), orientation: 6));
        using var target = new PixelDestination();
        RawDecoder.DecodeToBgraDestination(path, target.Provide, out _, out _); // the codecs load on first use

        long before = GC.GetAllocatedBytesForCurrentThread();
        RawDecoder.DecodeToBgraDestination(path, target.Provide, out int turnedWidth, out int turnedHeight);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        const long Picture = width * height * 4;
        Assert.InRange(allocated, Picture, Picture * 3 / 2);
        Assert.Equal((height, width), (turnedWidth, turnedHeight));
        AssertRed(target.Pixels(), turnedWidth, turnedWidth / 2, 8);
    }

    [Fact]
    public void Decode_OrientationOnlyInThePreviewsExif_IsStillApplied()
    {
        JpegPreview preview = WithExifOrientation(SplitJpeg(), 6);

        byte[] pixels = Decode(Dng("exif.dng", preview),
                                                out int width, out int height);

        Assert.Equal(SensorHeight, width);
        Assert.Equal(SensorWidth, height);
        AssertRed(pixels, width, width / 2, 8);
        AssertBlue(pixels, width, width / 2, height - 8);
    }

    // Some cameras, Leaf's backs among them, turn the preview upright themselves and still state the orientation of
    // the sensor data. The preview then stands while the sensor data lies, and must not be turned again.
    static JpegPreview UprightPortraitJpeg()
        => Jpeg(SensorHeight, SensorWidth, (_, y) => y < SensorWidth / 2 ? Color.Red : Color.Blue);

    [Fact]
    public void Decode_PreviewAlreadyTurnedUpright_IsNotTurnedAgain()
    {
        string path = Dng("upright.dng", UprightPortraitJpeg(), orientation: 6);

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal((SensorHeight, SensorWidth), (width, height));
        AssertRed(pixels, width, width / 2, 8);
        AssertBlue(pixels, width, width / 2, height - 8);
    }

    [Fact]
    public void DecodeSquareBgra_PreviewAlreadyTurnedUpright_IsNotTurnedAgain()
    {
        string path = Dng("upright.dng", UprightPortraitJpeg(), orientation: 6);

        byte[] square = RawDecoder.DecodeSquareBgra(path, 8);

        AssertRed(square, 8, 4, 1);
        AssertBlue(square, 8, 4, 6);
    }

    [Fact]
    public void Decode_DemosaicOfAPortraitShot_ComesOutUpright()
    {
        Decode(Dng("portrait.dng", orientation: 6), out int width, out int height);

        Assert.Equal(SensorHeight, width);
        Assert.Equal(SensorWidth, height);
    }

    [Fact]
    public void DecodeSquareBgra_RawWithJpegPreview_IsBuiltFromThePreview()
    {
        string path = Dng("preview.dng", SolidJpeg(SensorWidth, SensorHeight));

        byte[] square = RawDecoder.DecodeSquareBgra(path, 8);

        Assert.Equal(8 * 8 * 4, square.Length);
        AssertPreviewColor(square, 8, 4, 4);
    }

    [Fact]
    public void DecodeSquareBgra_PreviewOfAPortraitShot_IsRotatedUpright()
    {
        string path = Dng("portrait.dng", SplitJpeg(), orientation: 6);

        byte[] square = RawDecoder.DecodeSquareBgra(path, 8);

        AssertRed(square, 8, 4, 1);
        AssertBlue(square, 8, 4, 6);
    }

    [Fact]
    public void DecodeSquareBgra_UncompressedRgbPreview_IsBuiltFromThePreview()
    {
        string path = Dng("rgb.dng", SolidRgb(SensorWidth, SensorHeight));

        Assert.Equal(TestImages.Bgra(PreviewColor, 8 * 8), RawDecoder.DecodeSquareBgra(path, 8));
    }

    [Fact]
    public void DecodeSquareBgra_RawWithoutPreview_IsBuiltFromTheDemosaic()
    {
        byte[] square = RawDecoder.DecodeSquareBgra(Dng("plain.dng"), 8);

        Assert.Equal(8 * 8 * 4, square.Length);
        AssertDemosaiced(square, 8, 4, 4);
    }

    [Fact]
    public void ImageDecoder_RoutesRawFilesToLibRaw()
    {
        string path = Dng("preview.dng", SolidJpeg(SensorWidth, SensorHeight));
        using var target = new PixelDestination();

        ImageDecoder.DecodeToBgraDestination(path, target.Provide, out int width, out int height);
        byte[] square = ImageDecoder.DecodeSquareBgra(path, 8);

        Assert.Equal(SensorWidth, width);
        Assert.Equal(SensorHeight, height);
        AssertPreviewColor(target.Pixels(), width, width / 2, height / 2);
        AssertPreviewColor(square, 8, 4, 4);
    }

    [Fact]
    public void ImageDecoder_DecodesRawFilesIntoAPitchedDestination()
    {
        string path = Dng("rgb.dng", SolidRgb(SensorWidth, SensorHeight));
        using var target = new PixelDestination(rowPadding: 32);

        ImageDecoder.DecodeToBgraDestination(path, target.Provide, out int width, out int height);

        Assert.Equal(SensorWidth, width);
        Assert.Equal(SensorHeight, height);
        Assert.Equal(TestImages.Bgra(PreviewColor, SensorWidth * SensorHeight), target.Pixels());
    }
}
