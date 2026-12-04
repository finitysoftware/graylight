using System.Drawing.Imaging;
using System.Drawing;
using System.Runtime.CompilerServices;
using Graylight.Infrastructure.Decoding.Animations;
using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using Vortice.WIC;
using Xunit;
using static Graylight.Infrastructure.UnitTests.Decoding.Animations.AnimationFrames;

namespace Graylight.Infrastructure.UnitTests.Decoding;

// Pictures in another colour space are converted to sRGB on decode. Most tests use a profile with red and green
// swapped, so a converted picture has them swapped back and an unconverted one is plainly wrong.
public sealed class ColourProfileTests : IDisposable
{
    const uint Red = 0xFFFF0000, Green = 0xFF00FF00, Blue = 0xFF0000FF, HalfRed = 0x80FF0000, HalfGreen = 0x8000FF00,
               DarkGrey = 0xFF202020;

    static readonly byte[] Swapped = IccBuilder.Profile(IccBuilder.RedAndGreenSwapped, IccBuilder.Gamma(2.2));

    static readonly byte[] SwappedForWic = IccBuilder.Profile( // A parametric curve the viewer leaves for WIC to convert.
        IccBuilder.RedAndGreenSwapped, IccBuilder.Formula(1, 2.2, 1, 0), version: 4);

    static byte[] ProfileFor(bool wic) => wic ? SwappedForWic : Swapped;

    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    string Write(string name, byte[] bytes) => _images.WriteBytes(name, bytes);

    // Decodes into rows wider than the pixels, as the renderer provides them.
    static uint[] Decode(string path)
    {
        using var target = new PixelDestination(rowPadding: 8);
        ImageDecoder.DecodeToBgraDestination(path, target.Provide, out int width, out int height);
        return Packed(target.Pixels());
    }

    static uint[] Packed(byte[] bgra)
    {
        uint[] pixels = new uint[bgra.Length / 4];
        Buffer.BlockCopy(bgra, 0, pixels, 0, bgra.Length);
        return pixels;
    }

    static void AssertRoughly(uint expected, uint actual, int tolerance)
    {
        for (int shift = 0; shift < 32; shift += 8)
            Assert.InRange((int)(actual >> shift & 255), (int)(expected >> shift & 255) - tolerance, (int)(expected >> shift & 255) + tolerance);
    }

    [Fact]
    public void Decode_PngInAnotherColourSpace_IsConvertedToSrgbAndKeepsItsAlpha()
    {
        string path = Write("swapped.png", ApngBuilder.Still(2, 1, [Red, HalfRed], profile: Swapped));

        Assert.Equal([Green, HalfGreen], Decode(path));
    }

    // WIC converts only colour pixels, so palette indices have to be expanded first.
    [Fact]
    public void Decode_PalettePngInAnotherColourSpace_IsConvertedToSrgb()
    {
        string path = Write("indexed.png", ApngBuilder.Still(2, 1, [0, 1], palette: [Red, Blue], profile: Swapped));

        Assert.Equal([Green, Blue], Decode(path));
    }

    [Fact]
    public void Decode_JpegInAnotherColourSpace_IsConvertedToSrgb()
    {
        byte[] jpeg = File.ReadAllBytes(_images.SaveSolid("red.jpg", 8, 8, Color.Red, ImageFormat.Jpeg));
        string path = Write("swapped.jpg", IccBuilder.InJpeg(jpeg, Swapped));

        uint[] pixels = Decode(path);

        AssertRoughly(Green, pixels[0], 6);
        AssertRoughly(Green, pixels[63], 6);
    }

    // What an editor writes: EXIF says sRGB (1) or uncalibrated (65535), and a profile states the real colour space.
    [Theory]
    [InlineData(1)]
    [InlineData(65535)]
    public void Decode_JpegWithBothAnExifColourSpaceAndAProfile_GoesByTheProfile(ushort exifColourSpace)
    {
        byte[] jpeg = File.ReadAllBytes(JpegWithExifColourSpace(exifColourSpace));
        string path = Write("both.jpg", IccBuilder.InJpeg(jpeg, Swapped));

        AssertRoughly(Green, Decode(path)[0], 6);
    }

    [Fact]
    public void Decode_TiffInAnotherColourSpace_IsConvertedToSrgb()
    {
        string profile = Write("swapped.icc", Swapped);
        string path = _images.PathFor("swapped.tif");
        using (var factory = new IWICImagingFactory())
        using (FileStream stream = File.Create(path))
        using (IWICBitmapEncoder encoder = factory.CreateEncoder(ContainerFormatGuids.Tiff, stream))
        {
            using IWICBitmapFrameEncode frame = encoder.CreateNewFrame(out _);
            frame.Initialize();
            frame.SetSize(2, 1);
            Guid format = Vortice.WIC.PixelFormat.Format24bppBGR;
            frame.SetPixelFormat(ref format);
            using IWICColorContext context = factory.CreateColorContext();
            context.InitializeFromFilename(profile);
            frame.SetColorContexts([context]);
            frame.WritePixels(1, 6, new byte[] { 0, 0, 255, 255, 0, 0 }); // a red and a blue pixel
            frame.Commit();
            encoder.Commit();
        }

        Assert.Equal([Green, Blue], Decode(path));
    }

    // WIC's own conversion puts a dark, saturated Adobe RGB colour well off (red about 26 where it should be zero).
    [Fact]
    public void Decode_DarkSaturatedColour_ComesOutAsTheArithmeticGivesIt()
    {
        byte[] adobeRgb = IccBuilder.Profile(IccBuilder.AdobeRgb, IccBuilder.Gamma(2.2));
        string path = Write("adobe.png", ApngBuilder.Still(1, 1, [0xFF294926], profile: adobeRgb)); // 41, 73, 38

        AssertRoughly(0xFF00471E, Decode(path)[0], 1); // 0, 71, 30
        AssertRoughly(0xFF00471E, Packed(ImageDecoder.DecodeSquareBgra(path, 1))[0], 1);
    }

    [Fact]
    public void Decode_ProfileTheViewerDoesNotWorkOutItself_IsConvertedByWic()
    {
        string path = Write("forwic.png", ApngBuilder.Still(2, 1, [Red, HalfRed], profile: SwappedForWic));

        Assert.Equal([Green, HalfGreen], Decode(path));
        Assert.Equal([Green], Packed(ImageDecoder.DecodeSquareBgra(path, 1)).Select(pixel => pixel | 0xFF000000).Distinct());
    }

    // Tall enough to be converted in several pieces at once; rows cycle colours, so a misplaced or missing piece
    // shows. A picture decoded from memory is converted in place, so a row converted twice would be wrong again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Decode_TallPictureInAnotherColourSpace_IsConvertedInEveryRow(bool byWic)
    {
        uint[] rowColours = [Red, Blue, Green];
        uint[] picture = Enumerable.Range(0, 3 * 700).Select(i => rowColours[i / 3 % 3]).ToArray();
        string path = Write("tall.png", ApngBuilder.Still(3, 700, picture, profile: ProfileFor(byWic)));

        uint[] convertedRows = [Green, Blue, Red];
        uint[] converted = Enumerable.Range(0, 3 * 700).Select(i => convertedRows[i / 3 % 3]).ToArray();
        Assert.Equal(converted, Decode(path));
        Assert.Equal(converted, Packed(WicDecoder.DecodeToBgra(File.ReadAllBytes(path))));
    }

    [Fact]
    public void DecodeSquareBgra_PictureInAnotherColourSpace_IsConvertedToSrgb()
    {
        uint[] picture = Enumerable.Repeat(Red, 8 * 4).ToArray();
        string path = Write("swapped.png", ApngBuilder.Still(8, 4, picture, profile: Swapped));

        Assert.Equal(Enumerable.Repeat(Green, 3 * 3), Packed(ImageDecoder.DecodeSquareBgra(path, 3)));
    }

    [Fact]
    public void Frames_OfAnAnimatedPngInAnotherColourSpace_AreConvertedToSrgb()
    {
        byte[] file = new ApngBuilder(2, 1, profile: Swapped)
            .Frame(0, 0, 2, 1, [Red, Blue], delay: 5)
            .Frame(1, 0, 1, 1, [Red], delay: 5)
            .Build();
        using Animation animation = ImageDecoder.TryOpenAnimation(Write("swapped.png", file))!;

        Assert.Equal([Green, Blue], NextFrame(animation));
        Assert.Equal([Green, Green], NextFrame(animation));
    }

    // A camera's preview inside a RAW file and the small picture inside a Photoshop file are decoded from memory.
    [Fact]
    public void PictureHeldInMemory_InAnotherColourSpace_IsConvertedToSrgb()
    {
        byte[] file = ApngBuilder.Still(2, 2, [Red, Red, Red, Red], profile: Swapped);

        Assert.Equal(Enumerable.Repeat(Green, 4), Packed(WicDecoder.DecodeToBgra(file)));
        Assert.Equal(Enumerable.Repeat(Green, 4), Packed(WicDecoder.DecodeSquareBgra(file, 2)));
    }

    // A Photoshop file two pixels wide, red and blue; its channels are stored as red, green and blue planes.
    static PsdBuilder RedAndBluePsd() => new(2, 1);

    static readonly byte[][] RedAndBlueChannels = [[255, 0], [0, 0], [0, 255]];

    [Fact]
    public void Decode_PhotoshopFileInAnotherColourSpace_IsConvertedToSrgb()
    {
        string path = Write("swapped.psd", RedAndBluePsd().Resource(1039, Swapped).Build(RedAndBlueChannels));

        Assert.Equal([Green, Blue], Decode(path));
    }

    // Without the small JPEG Photoshop usually adds, the thumbnail is cut from the picture itself.
    [Fact]
    public void DecodeSquareBgra_PhotoshopFileInAnotherColourSpace_IsConvertedToSrgb()
    {
        byte[] full = [255, 255, 255, 255], none = [0, 0, 0, 0];
        string path = Write("red.psd", new PsdBuilder(2, 2).Resource(1039, Swapped).Build(full, none, none));

        Assert.Equal(Enumerable.Repeat(Green, 4), Packed(ImageDecoder.DecodeSquareBgra(path, 2)));
    }

    // Photoshop's thumbnail JPEG is in the document's colour space with no profile of its own, so the document's
    // profile applies to it.
    [Fact]
    public void DecodeSquareBgra_PhotoshopFileWithAThumbnailInAnotherColourSpace_IsConvertedToSrgb()
    {
        byte[] jpeg = File.ReadAllBytes(_images.SaveSolid("thumb.jpg", 16, 16, Color.Red, ImageFormat.Jpeg));
        string path = Write("thumb.psd", RedAndBluePsd().Resource(1039, Swapped).Thumbnail(jpeg).Build(RedAndBlueChannels));

        AssertRoughly(Green, Packed(ImageDecoder.DecodeSquareBgra(path, 4))[0], 6);
    }

    [Fact]
    public void Decode_PhotoshopFileWhoseProfileIsSrgbOrUnusable_KeepsItsPixels()
    {
        byte[] srgb = IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbTable(1024));

        Assert.Equal([Red, Blue], Decode(Write("srgb.psd", RedAndBluePsd().Resource(1039, srgb).Build(RedAndBlueChannels))));
        Assert.Equal([Red, Blue], Decode(Write("broken.psd", RedAndBluePsd().Resource(1039, IccBuilder.WithoutTags()).Build(RedAndBlueChannels))));
    }

    // The sample is red, green / blue, and a dark pixel that is half transparent.
    [Fact]
    public void Decode_WebpInAnotherColourSpace_IsConvertedToSrgbAndKeepsItsAlpha()
    {
        byte[] webp = Convert.FromBase64String(WebpSamples.Still);
        string path = Write("swapped.webp", WebpSamples.WithProfile(webp, 2, 2, Swapped));

        uint[] pixels = Decode(path);

        Assert.Equal([Green, Red, Blue], pixels[..3]);
        Assert.Equal(0x80u, pixels[3] >> 24);
        Assert.Equal(Green, Packed(ImageDecoder.DecodeSquareBgra(path, 2))[0]);
    }

    [Fact]
    public void Decode_WebpWhoseProfileIsSrgb_KeepsItsPixels()
    {
        byte[] webp = Convert.FromBase64String(WebpSamples.Still);
        byte[] srgb = IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbTable(1024));

        Assert.Equal(Decode(Write("plain.webp", webp)), Decode(Write("srgb.webp", WebpSamples.WithProfile(webp, 2, 2, srgb))));
    }

    // What a camera set to Adobe RGB writes: no profile, and the interoperability mark "R03" in EXIF. Adobe RGB
    // 200, 50, 50 is 232, 46, 46 in sRGB.
    byte[] CameraJpeg(string mark)
    {
        byte[] jpeg = File.ReadAllBytes(_images.SaveSolid("camera.jpg", 16, 16, Color.FromArgb(200, 50, 50), ImageFormat.Jpeg));
        return ExifBuilder.InJpeg(jpeg, ExifBuilder.Segment(colourSpace: 65535, mark: mark));
    }

    [Fact]
    public void Decode_JpegMarkedAsAdobeRgbWithoutAProfile_IsConvertedToSrgb()
    {
        string path = Write("adobe.jpg", CameraJpeg("R03"));

        AssertRoughly(0xFFE82E2E, Decode(path)[0], 7);
        AssertRoughly(0xFFE82E2E, Packed(ImageDecoder.DecodeSquareBgra(path, 4))[0], 7);
        AssertRoughly(0xFFE82E2E, Packed(WicDecoder.DecodeToBgra(File.ReadAllBytes(path)))[0], 7);
        AssertRoughly(0xFFE82E2E, Packed(WicDecoder.DecodeSquareBgra(File.ReadAllBytes(path), 4))[0], 7);
    }

    [Fact]
    public void Decode_JpegMarkedAsAdobeRgbThatAlsoHasToBeTurned_IsConvertedAndUpright()
    {
        byte[] jpeg = File.ReadAllBytes(_images.SaveSolid("wide.jpg", 32, 16, Color.FromArgb(200, 50, 50), ImageFormat.Jpeg));
        string path = Write("portrait.jpg", ExifBuilder.InJpeg(jpeg, ExifBuilder.Segment(65535, "R03", orientation: 6)));

        using var target = new PixelDestination();
        ImageDecoder.DecodeToBgraDestination(path, target.Provide, out int width, out int height);

        Assert.Equal((16, 32), (width, height));
        AssertRoughly(0xFFE82E2E, Packed(target.Pixels())[0], 7);
    }

    [Fact]
    public void Decode_JpegWithTheSrgbMark_KeepsItsPixels()
    {
        string path = Write("srgb.jpg", CameraJpeg("R98"));

        AssertRoughly(0xFFC83232, Decode(path)[0], 6);
        AssertRoughly(0xFFC83232, Packed(ImageDecoder.DecodeSquareBgra(path, 4))[0], 6);
    }

    // A profile says more than a mark, and an editor that converts a picture does not always remove the mark.
    [Fact]
    public void Decode_JpegWithTheAdobeRgbMarkAndAProfile_GoesByTheProfile()
    {
        byte[] jpeg = File.ReadAllBytes(_images.SaveSolid("red.jpg", 16, 16, Color.Red, ImageFormat.Jpeg));
        byte[] marked = ExifBuilder.InJpeg(jpeg, ExifBuilder.Segment(colourSpace: 65535, mark: "R03"));
        byte[] srgb = IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbTable(1024));

        AssertRoughly(Green, Decode(Write("swapped.jpg", IccBuilder.InJpeg(marked, Swapped)))[0], 6);
        AssertRoughly(Red, Decode(Write("srgb.jpg", IccBuilder.InJpeg(marked, srgb)))[0], 6);
    }

    // A red JPEG whose EXIF ColorSpace tag (0xA001) says 1 for sRGB or 65535 for uncalibrated.
    string JpegWithExifColourSpace(ushort exifColourSpace)
    {
        string path = _images.PathFor($"exif{exifColourSpace}.jpg");
        using var bitmap = new Bitmap(8, 8);
        using (Graphics graphics = Graphics.FromImage(bitmap)) graphics.Clear(Color.Red);
        var colourSpace = (PropertyItem)RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
        colourSpace.Id = 0xA001;
        colourSpace.Type = 3; // a 16-bit number
        colourSpace.Len = 2;
        colourSpace.Value = BitConverter.GetBytes(exifColourSpace);
        bitmap.SetPropertyItem(colourSpace);
        bitmap.Save(path, ImageFormat.Jpeg);
        return path;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(65535)]
    public void Decode_JpegThatNamesNoOtherColourSpaceInItsExif_KeepsItsPixels(ushort exifColourSpace)
    {
        string plain = _images.SaveSolid("plain.jpg", 8, 8, Color.Red, ImageFormat.Jpeg);
        string path = JpegWithExifColourSpace(exifColourSpace);

        Assert.Equal(Decode(plain), Decode(path));
        Assert.Equal(ImageDecoder.DecodeSquareBgra(plain, 4), ImageDecoder.DecodeSquareBgra(path, 4));
    }

    // An sRGB profile must leave pixels exactly as stored. Its curve has one false entry at grey 0x20, so a picture
    // converted after all would show it.
    [Fact]
    public void Decode_PictureWhoseProfileIsSrgb_KeepsItsPixelsExactly()
    {
        byte[] srgb = IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbTable(256, falseEntry: 0x20));
        string path = Write("srgb.png", ApngBuilder.Still(2, 1, [DarkGrey, HalfRed], profile: srgb));

        Assert.Equal([DarkGrey, HalfRed], Decode(path));
    }

    [Fact]
    public void DecodeSquareBgra_PictureWhoseProfileIsSrgb_KeepsItsPixelsExactly()
    {
        byte[] srgb = IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbTable(256, falseEntry: 0x20));
        string path = Write("srgb.png", ApngBuilder.Still(2, 2, [DarkGrey, DarkGrey, DarkGrey, DarkGrey], profile: srgb));

        Assert.Equal(Enumerable.Repeat(DarkGrey, 4), Packed(ImageDecoder.DecodeSquareBgra(path, 2)));
    }

    [Fact]
    public void Decode_PictureWhoseProfileIsUnusable_KeepsItsPixels()
    {
        string path = Write("broken.png", ApngBuilder.Still(2, 1, [Red, HalfRed], profile: IccBuilder.WithoutTags()));

        Assert.Equal([Red, HalfRed], Decode(path));
    }

    [Fact]
    public void DecodeSquareBgra_PictureWhoseProfileIsUnusable_KeepsItsPixels()
    {
        string path = Write("broken.png", ApngBuilder.Still(2, 2, [Red, Red, Red, Red], profile: IccBuilder.WithoutTags()));

        Assert.Equal(Enumerable.Repeat(Red, 4), Packed(ImageDecoder.DecodeSquareBgra(path, 2)));
    }
}
