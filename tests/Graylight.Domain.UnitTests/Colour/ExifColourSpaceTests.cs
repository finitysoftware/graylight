using System.Buffers.Binary;
using Graylight.Domain.Colour;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Colour;

// A camera set to Adobe RGB embeds no profile in its JPEGs. It writes uncalibrated (65535) as the colour space and
// the mark "R03" in the interoperability directory.
public sealed class ExifColourSpaceTests
{
    static readonly byte[] EmptyJpeg = [0xFF, 0xD8, 0xFF, 0xD9]; // The shortest JPEG: SOI and EOI.

    static byte[] Jpeg(byte[] exif) => ExifBuilder.InJpeg(EmptyJpeg, exif);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NamesAdobeRgb_JpegWithTheAdobeRgbMark_IsTrue(bool littleEndian)
    {
        byte[] jpeg = Jpeg(ExifBuilder.Segment(colourSpace: 65535, mark: "R03", littleEndian));

        Assert.True(ExifColourSpace.NamesAdobeRgb(jpeg));
    }

    [Fact]
    public void NamesAdobeRgb_JpegWithAnotherMarkOrNone_IsFalse()
    {
        Assert.False(ExifColourSpace.NamesAdobeRgb(Jpeg(ExifBuilder.Segment(colourSpace: 1, mark: "R98"))));
        Assert.False(ExifColourSpace.NamesAdobeRgb(Jpeg(ExifBuilder.Segment(colourSpace: 65535))));
        Assert.False(ExifColourSpace.NamesAdobeRgb(Jpeg(ExifBuilder.Segment())));
        Assert.False(ExifColourSpace.NamesAdobeRgb(EmptyJpeg));
    }

    [Fact]
    public void NamesAdobeRgb_BytesThatAreNoJpegOrAreCutOff_IsFalseWithoutThrowing()
    {
        byte[] whole = Jpeg(ExifBuilder.Segment(colourSpace: 65535, mark: "R03"));

        Assert.False(ExifColourSpace.NamesAdobeRgb([]));
        Assert.False(ExifColourSpace.NamesAdobeRgb([1, 2, 3, 4, 5, 6, 7, 8]));
        for (int length = 2; length < whole.Length - EmptyJpeg.Length + 2; length++)
            Assert.False(ExifColourSpace.NamesAdobeRgb(whole[..length]));
    }

    // A pointer that leads out of the data must not be followed.
    [Fact]
    public void NamesAdobeRgb_MarkDirectoryThatPointsNowhereUseful_IsFalse()
    {
        byte[] jpeg = Jpeg(ExifBuilder.Segment(colourSpace: 65535, mark: "R03"));
        int pointer = jpeg.AsSpan().IndexOf(new byte[] { 0x05, 0xA0, 0x04, 0x00 }) + 8; // the value of the entry
        jpeg.AsSpan(pointer, 4).Fill(0xFF);

        Assert.False(ExifColourSpace.NamesAdobeRgb(jpeg));
    }

    // The EXIF data starts some way into the JPEG, so a place just short of the largest one is past it already.
    [Fact]
    public void NamesAdobeRgb_MarkDirectoryJustShortOfTheLargestPlace_IsFalse()
    {
        byte[] jpeg = Jpeg(ExifBuilder.Segment(colourSpace: 65535, mark: "R03"));
        int pointer = jpeg.AsSpan().IndexOf(new byte[] { 0x05, 0xA0, 0x04, 0x00 }) + 8;
        BinaryPrimitives.WriteUInt32LittleEndian(jpeg.AsSpan(pointer), int.MaxValue);

        Assert.False(ExifColourSpace.NamesAdobeRgb(jpeg));
    }
}
