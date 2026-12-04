using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Text;
using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Decoding;

public sealed class PictureDetailsTests : IDisposable
{
    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    // GDI+ writes each EXIF tag it is given where the standard puts it. A PropertyItem has no public constructor.
    string JpegWithCameraNotes()
    {
        string path = _images.PathFor("camera.jpg");
        using var bitmap = new Bitmap(60, 40, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        bitmap.SetPropertyItem(Note(0x0110, 2, Encoding.ASCII.GetBytes("Nikon Z6 II\0")));
        bitmap.SetPropertyItem(Note(0x829A, 5, [1, 0, 0, 0, 250, 0, 0, 0]));          // 1/250 s
        bitmap.SetPropertyItem(Note(0x829D, 5, [56, 0, 0, 0, 10, 0, 0, 0]));          // f/5.6
        bitmap.SetPropertyItem(Note(0x8827, 3, [100, 0]));                            // ISO 100
        bitmap.SetPropertyItem(Note(0x9003, 2, Encoding.ASCII.GetBytes("2026:08:14 18:40:05\0")));
        bitmap.Save(path, ImageFormat.Jpeg);
        return path;
    }

    static PropertyItem Note(int tag, short type, byte[] value)
    {
        var note = (PropertyItem)RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
        (note.Id, note.Type, note.Value, note.Len) = (tag, type, value, value.Length);
        return note;
    }

    [Fact]
    public void Read_JpegWithCameraNotes_GivesTheCameraAndTheExposure()
    {
        PictureDetails details = PictureDetails.Read(JpegWithCameraNotes())!;

        Assert.Equal("Nikon Z6 II", details.Camera);
        Assert.Equal(0.004, details.ExposureSeconds);
        Assert.Equal(5.6, details.FNumber);
        Assert.Equal(100, details.Iso);
        Assert.Equal(new DateTime(2026, 8, 14, 18, 40, 5), details.Taken);
    }

    [Fact]
    public void Read_GivesTheFilesSizeAndWhenItWasChanged()
    {
        string path = _images.SaveSolid("plain.png", 60, 40, Color.Teal, ImageFormat.Png);

        PictureDetails details = PictureDetails.Read(path)!;

        Assert.Equal(new FileInfo(path).Length, details.FileSize);
        Assert.Equal(File.GetLastWriteTime(path), details.Modified);
    }

    [Fact]
    public void Read_GivesThePicturesSizeAndBitsPerChannel()
    {
        PictureDetails details = PictureDetails.Read(_images.SaveSolid("plain.png", 60, 40, Color.Teal, ImageFormat.Png))!;

        Assert.Equal((60, 40), details.Size);
        Assert.Equal(8, details.BitsPerChannel);
    }

    // EXIF orientation 6: the camera was held upright, so the picture is shown turned a quarter.
    [Fact]
    public void Read_PictureOnItsSide_GivesItsSizeAsShown()
    {
        byte[] jpeg = File.ReadAllBytes(_images.SaveSolid("side.jpg", 60, 40, Color.Teal, ImageFormat.Jpeg));
        string path = _images.WriteBytes("turned.jpg", ExifBuilder.InJpeg(jpeg, ExifBuilder.Segment(orientation: 6)));

        Assert.Equal((40, 60), PictureDetails.Read(path)!.Size);
    }

    [Fact]
    public void Read_PictureWithAProfile_NamesIt()
    {
        byte[] jpeg = File.ReadAllBytes(_images.SaveSolid("plain.jpg", 8, 8, Color.Teal, ImageFormat.Jpeg));
        byte[] profile = IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbFormula(), version: 4,
                                            description: IccBuilder.MultiLanguage("Display P3"));
        string path = _images.WriteBytes("profiled.jpg", IccBuilder.InJpeg(jpeg, profile));

        Assert.Equal("Display P3", PictureDetails.Read(path)!.ColourProfile);
    }

    // A BMP holds no metadata at all; WIC will not even hand out a reader for it.
    [Fact]
    public void Read_PictureWithoutNotes_StatesNothingAboutACameraOrAProfile()
    {
        PictureDetails details = PictureDetails.Read(_images.SaveSolid("plain.bmp", 60, 40, Color.Teal, ImageFormat.Bmp))!;

        Assert.Equal((60, 40), details.Size);
        Assert.Null(details.ColourProfile);
        Assert.Null(details.Camera);
        Assert.Null(details.ExposureSeconds);
        Assert.Null(details.FNumber);
        Assert.Null(details.Iso);
        Assert.Null(details.Taken);
    }

    [Fact]
    public void Read_FileWicCannotOpen_GivesOnlyWhatTheFileSystemKnows()
    {
        string path = _images.WriteBytes("broken.png", [1, 2, 3, 4]);

        PictureDetails details = PictureDetails.Read(path)!;

        Assert.Equal(4, details.FileSize);
        Assert.Null(details.Size);
        Assert.Null(details.BitsPerChannel);
    }

    // As when it was deleted after its folder was read.
    [Fact]
    public void Read_FileThatIsGone_IsNull()
    {
        Assert.Null(PictureDetails.Read(_images.PathFor("gone.png")));
    }
}
