using Graylight.Desktop.Overlay;
using Graylight.Infrastructure.Decoding;
using Xunit;

namespace Graylight.Desktop.UnitTests.Overlay;

public sealed class PictureFactsTests
{
    static readonly DateTime Modified = new(2026, 8, 14, 18, 42, 30);

    static PictureDetails File(long size) => new() { FileSize = size, Modified = Modified };

    [Fact]
    public void About_APictureWicReads_GivesItsSizeFormatProfileFileSizeAndTime()
    {
        PictureDetails details = File(8_808_038) with
        {
            Size = (6000, 4000), BitsPerChannel = 8, ColourProfile = "Display P3",
        };

        Assert.Equal(
        [
            ("Dimensions", "6000 × 4000 · 24 MP"),
            ("Format", "JPG · 8 bits per channel"),
            ("Colour profile", "Display P3"),
            ("File size", "8.4 MB"),
            ("Modified", "14 Aug 2026, 18:42"),
        ], PictureFacts.About(@"C:\Pictures\DSC_0482.jpg", details));
    }

    [Fact]
    public void About_AFileWicCannotRead_GivesWhatTheFileSystemKnows()
    {
        Assert.Equal(
        [
            ("Format", "TGA"),
            ("File size", "900 bytes"),
            ("Modified", "14 Aug 2026, 18:42"),
        ], PictureFacts.About(@"C:\Pictures\sprite.tga", File(900)));
    }

    // Counted in 1024s, as Explorer does.
    [Theory]
    [InlineData(1023, "1023 bytes")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(3L * 1024 * 1024 * 1024, "3 GB")]
    public void About_FileSize_IsInTheLargestUnitThatKeepsItAboveOne(long bytes, string expected)
    {
        Assert.Contains(("File size", expected), PictureFacts.About(@"C:\a.png", File(bytes)));
    }

    [Fact]
    public void About_MegapixelsThatAreNotWhole_AreGivenToOnePlace()
    {
        Assert.Contains(("Dimensions", "4032 × 3024 · 12.2 MP"),
                        PictureFacts.About(@"C:\a.heic", File(1) with { Size = (4032, 3024) }));
    }

    [Fact]
    public void Camera_FromNotes_GivesTheCameraTheExposureAndWhenTaken()
    {
        PictureDetails details = File(1) with
        {
            Camera = "Nikon Z6 II", ExposureSeconds = 0.004, FNumber = 5.6, Iso = 100,
            Taken = new DateTime(2026, 8, 14, 18, 40, 5),
        };

        Assert.Equal(
        [
            ("Camera", "Nikon Z6 II"),
            ("Exposure", "1/250 s · f/5.6 · ISO 100"),
            ("Taken", "14 Aug 2026, 18:40"),
        ], PictureFacts.Camera(details));
    }

    // Short times as the fraction a camera dial shows, long ones in seconds.
    [Theory]
    [InlineData(0.004, "1/250 s")]
    [InlineData(0.5, "1/2 s")]
    [InlineData(0.6, "0.6 s")]
    [InlineData(2.5, "2.5 s")]
    public void Camera_ExposureTime_IsWrittenAsACameraShowsIt(double seconds, string expected)
    {
        Assert.Equal([("Exposure", expected)], PictureFacts.Camera(File(1) with { ExposureSeconds = seconds }));
    }

    [Fact]
    public void Camera_ExposureWithOnlySomeValues_GivesThoseThatAreStated()
    {
        Assert.Equal([("Exposure", "f/8 · ISO 3200")], PictureFacts.Camera(File(1) with { FNumber = 8, Iso = 3200 }));
    }

    // Some cameras and profile makers fill the field with nothing; a row would show a label beside a blank.
    [Fact]
    public void BlankCameraOrProfile_IsLeftOut()
    {
        PictureDetails details = File(1) with { Camera = "", ColourProfile = "" };

        Assert.DoesNotContain(PictureFacts.About(@"C:\a.jpg", details), row => row.Label == "Colour profile");
        Assert.Empty(PictureFacts.Camera(details));
    }

    [Fact]
    public void Camera_WithoutNotes_HasNoRows()
    {
        Assert.Empty(PictureFacts.Camera(File(1)));
    }
}
