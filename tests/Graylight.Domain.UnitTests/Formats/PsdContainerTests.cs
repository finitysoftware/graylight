using Graylight.Domain.Formats;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Formats;

public sealed class PsdContainerTests
{
    static readonly byte[][] Channels = [[11, 12], [21, 22], [31, 32]]; // 2 × 1; first sample 11 shows where pixels start.

    static PsdLayout? Read(byte[] file) => PsdContainer.Read(new MemoryStream(file));

    // A damaged resource length, believed, asks for that much memory and loses the picture behind it. A resource is
    // "8BIM", its number, an empty name padded to two bytes, and its length in four.
    [Fact]
    public void Read_ResourceThatClaimsMoreThanTheFileHolds_IsLeftOutAndThePictureStillFound()
    {
        byte[] file = new PsdBuilder(2, 1).Resource(1039, [1, 2, 3, 4, 5, 6, 7, 8]).Build(Channels);
        int resource = file.AsSpan().IndexOf("8BIM"u8);
        file[resource + 8] = 0x04; // 64 MB where there are eight bytes

        PsdLayout? psd = Read(file);

        Assert.NotNull(psd);
        Assert.Null(psd.Profile);
        Assert.Equal(11, file[psd.DataOffset]);
    }

    // The section length is the file's word too; believed, it lets through a resource length the file cannot hold.
    [Fact]
    public void Read_ResourcesThatClaimMoreThanTheFileHolds_ReturnsNull()
    {
        byte[] file = new PsdBuilder(2, 1).Resource(1039, [1, 2, 3, 4, 5, 6, 7, 8]).Build(Channels);
        int resource = file.AsSpan().IndexOf("8BIM"u8);
        file.AsSpan(resource - 4, 4).Fill(0xFF); // the length of the resources, just ahead of the first one: 4 GB
        file[resource + 8] = 0xFF; // and as much for the resource, where there are eight bytes

        Assert.Null(Read(file));
    }

    [Fact]
    public void Read_ColourModeDataThatClaimsMoreThanTheFileHolds_ReturnsNull()
    {
        byte[] file = new PsdBuilder(2, 1).Build(Channels);
        file.AsSpan(26, 4).Fill(0xFF); // the length of the colour mode data, right behind the header: 4 GB

        Assert.Null(Read(file));
    }

    // In the large format the length of the layers is 64 bits; one with the top bit set is no position at all.
    [Fact]
    public void Read_LayersThatClaimMoreThanAnyFileHolds_ReturnsNull()
    {
        byte[] file = new PsdBuilder(2, 1).Large().Build(Channels);
        file[34] = 0x80; // the layers' length: after the header and the two empty sections ahead of it

        Assert.Null(Read(file));
    }

    // The last resource ends where the resources do, which is as far as a length may reach.
    [Fact]
    public void Read_ResourceThatEndsExactlyWhereTheResourcesDo_IsRead()
    {
        byte[] profile = [9, 8, 7, 6];

        PsdLayout psd = Read(new PsdBuilder(2, 1).Resource(1039, profile).Build(Channels))!;

        Assert.Equal(profile, psd.Profile);
    }

    [Fact]
    public void Read_RgbFile_ReportsItsSizeItsChannelsAndWhereThePixelsStart()
    {
        byte[] file = new PsdBuilder(2, 1).Build(Channels);

        PsdLayout? psd = Read(file);

        Assert.NotNull(psd);
        Assert.Equal((2, 1, 3, 1), (psd.Width, psd.Height, psd.Channels, psd.BytesPerSample));
        Assert.Equal(PsdColour.Rgb, psd.Colour);
        Assert.Equal(3, psd.ColourChannels);
        Assert.False(psd.IsLarge);
        Assert.False(psd.IsPacked);
        Assert.Equal(11, file[psd.DataOffset]);
        Assert.Null(psd.Thumbnail);
    }

    [Fact]
    public void Read_SectionsAheadOfThePixels_AreSteppedOver()
    {
        byte[] file = new PsdBuilder(2, 1)
            .Sections(colourModeBytes: 37, layerBytes: 1000)
            .Resource(1005, new byte[16])
            .Build(Channels);

        Assert.Equal(11, file[Read(file)!.DataOffset]);
    }

    [Fact]
    public void Read_LargeDocument_HasA64BitLayerSection()
    {
        byte[] file = new PsdBuilder(2, 1).Large().Sections(0, layerBytes: 500).Build(Channels);

        PsdLayout psd = Read(file)!;

        Assert.True(psd.IsLarge);
        Assert.Equal(11, file[psd.DataOffset]);
    }

    [Fact]
    public void Read_PackedFile_SaysSoAndPointsAtTheRowLengths()
    {
        byte[] file = new PsdBuilder(2, 1).Compression(1).Build(Channels);

        PsdLayout psd = Read(file)!;

        Assert.True(psd.IsPacked);
        Assert.Equal([0, 3], file[(int)psd.DataOffset..((int)psd.DataOffset + 2)]); // the first row packs to 3 bytes
    }

    [Theory]
    [InlineData(PsdBuilder.Grayscale, 1, PsdColour.Grayscale)]
    [InlineData(PsdBuilder.Duotone, 1, PsdColour.Grayscale)] // shown by its one plate
    [InlineData(PsdBuilder.Cmyk, 4, PsdColour.Cmyk)]
    public void Read_ColourMode_DecidesHowManyChannelsMakeThePicture(int mode, int colourChannels, PsdColour expected)
    {
        byte[][] channels = Enumerable.Repeat(new byte[] { 1, 2 }, 5).ToArray();

        PsdLayout psd = Read(new PsdBuilder(2, 1).Mode(mode).Build(channels))!;

        Assert.Equal(expected, psd.Colour);
        Assert.Equal(colourChannels, psd.ColourChannels);
        Assert.Equal(5, psd.Channels); // the rest are alpha and spot channels, which are in the file all the same
    }

    [Fact]
    public void Read_SixteenBitFile_HasTwoBytesPerSample()
    {
        byte[][] channels = Enumerable.Repeat(new byte[] { 1, 2, 3, 4 }, 3).ToArray();

        Assert.Equal(2, Read(new PsdBuilder(2, 1).Depth(16).Build(channels))!.BytesPerSample);
    }

    [Fact]
    public void Read_Thumbnail_IsFoundAmongTheOtherResources()
    {
        byte[] jpeg = [0xFF, 0xD8, 1, 2, 3, 0xFF, 0xD9];
        byte[] file = new PsdBuilder(2, 1)
            .Resource(1005, new byte[7], name: "odd")   // an odd length of data and an even one of name
            .Resource(1060, new byte[40], name: "even") // larger than a thumbnail's own header, and not one
            .Thumbnail(jpeg)
            .Resource(1005, new byte[3])
            .Build(Channels);

        PsdLayout psd = Read(file)!;

        Assert.Equal(jpeg, psd.Thumbnail);
        Assert.Equal(11, file[psd.DataOffset]);
    }

    // Photoshop keeps the document's colour profile among the resources, whole, under the number 1039.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Read_ColourProfile_IsFoundAmongTheOtherResourcesInWhateverOrder(bool profileFirst)
    {
        byte[] jpeg = [0xFF, 0xD8, 1, 2, 3, 0xFF, 0xD9];
        byte[] profile = [9, 8, 7, 6, 5];
        var builder = new PsdBuilder(2, 1).Resource(1005, new byte[7]);
        builder = profileFirst ? builder.Resource(1039, profile).Thumbnail(jpeg) : builder.Thumbnail(jpeg).Resource(1039, profile);
        byte[] file = builder.Resource(1005, new byte[3]).Build(Channels);

        PsdLayout psd = Read(file)!;

        Assert.Equal(profile, psd.Profile);
        Assert.Equal(jpeg, psd.Thumbnail);
        Assert.Equal(11, file[psd.DataOffset]);
    }

    [Fact]
    public void Read_FileWithoutAColourProfile_HasNone()
    {
        Assert.Null(Read(new PsdBuilder(2, 1).Thumbnail([0xFF, 0xD8, 0xFF, 0xD9]).Build(Channels))!.Profile);
    }

    [Theory]
    [InlineData(PsdBuilder.Rgb, 32, 0)]   // floating point samples
    [InlineData(PsdBuilder.Lab, 8, 0)]
    [InlineData(PsdBuilder.Rgb, 8, 2)]    // zip, which Photoshop does not write for the merged picture
    public void Read_FileOfAKindTheViewerDoesNotDecode_ReturnsNull(int mode, int depth, int compression)
    {
        byte[][] channels = Enumerable.Repeat(new byte[8], 3).ToArray();

        Assert.Null(Read(new PsdBuilder(2, 1).Mode(mode).Depth(depth).Compression(compression).Build(channels)));
    }

    [Fact]
    public void Read_FewerChannelsThanTheColourModeNeeds_ReturnsNull()
        => Assert.Null(Read(new PsdBuilder(2, 1).Build([1, 2], [3, 4])));

    [Fact]
    public void Read_NotAPhotoshopFile_ReturnsNull()
    {
        byte[] file = new PsdBuilder(2, 1).Build(Channels);

        Assert.Null(Read([0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46]));
        Assert.Null(Read([]));
        Assert.Null(Read(file[..20]));               // cut inside the header
        Assert.Null(Read(file[..(file.Length - 8)])); // cut before the pixels start
    }
}
