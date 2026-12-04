using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using Graylight.Domain.Formats;
using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Decoding;

// Photoshop files built by hand and read through the shared decoder entry point.
public sealed class PsdDecoderTests : IDisposable
{
    const int Width = 5, Height = 3;

    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    // A channel whose samples are told apart by position: the value at (x, y) is `start` + y · 10 + x.
    static byte[] Channel(int start)
        => Enumerable.Range(0, Width * Height).Select(i => (byte)(start + i / Width * 10 + i % Width)).ToArray();

    static readonly byte[][] RgbChannels = [Channel(100), Channel(150), Channel(200)];

    static byte[] ExpectedBgra()
        => Enumerable.Range(0, Width * Height)
            .SelectMany(i => new[] { RgbChannels[2][i], RgbChannels[1][i], RgbChannels[0][i], (byte)255 }).ToArray();

    string Psd(string name, byte[] file) => _images.WriteBytes(name, file);

    static byte[] Decode(string path, out int width, out int height, int rowPadding = 0)
    {
        using var target = new PixelDestination(rowPadding);
        ImageDecoder.DecodeToBgraDestination(path, target.Provide, out width, out height);
        return target.Pixels();
    }

    [Fact]
    public void SupportedExtensions_HoldBothPhotoshopFormats()
    {
        Assert.Contains(".psd", ImageDecoder.SupportedExtensions);
        Assert.Contains(".PSB", ImageDecoder.SupportedExtensions);
    }

    [Theory]
    [InlineData(0)] // stored as they are
    [InlineData(1)] // PackBits
    public void Decode_RgbFile_ShowsItsMergedPicture(int compression)
    {
        string path = Psd("picture.psd", new PsdBuilder(Width, Height).Compression(compression).Build(RgbChannels));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal((Width, Height), (width, height));
        Assert.Equal(ExpectedBgra(), pixels);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)] // the lengths of its packed rows are four bytes each, not two
    public void Decode_LargeDocument_IsReadTheSameWay(int compression)
    {
        string path = Psd("picture.psb",
            new PsdBuilder(Width, Height).Large().Compression(compression).Sections(10, 300).Build(RgbChannels));

        Assert.Equal(ExpectedBgra(), Decode(path, out _, out _));
    }

    // An alpha channel behind the three colours is in the file, and in the table of packed row lengths.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Decode_ChannelsBeyondTheColour_AreLeftOut(int compression)
    {
        string path = Psd("alpha.psd",
            new PsdBuilder(Width, Height).Compression(compression).Build([.. RgbChannels, Channel(0)]));

        Assert.Equal(ExpectedBgra(), Decode(path, out _, out _));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Decode_SixteenBitFile_ShowsTheHighByteOfEachSample(int compression)
    {
        byte[][] wide = RgbChannels.Select(channel => channel.SelectMany(value => new byte[] { value, 0x55 }).ToArray()).ToArray();
        string path = Psd("deep.psd", new PsdBuilder(Width, Height).Depth(16).Compression(compression).Build(wide));

        Assert.Equal(ExpectedBgra(), Decode(path, out _, out _));
    }

    [Fact]
    public void Decode_GrayscaleAndCmykFiles_AreConvertedToColour()
    {
        string gray = Psd("gray.psd", new PsdBuilder(Width, Height).Mode(PsdBuilder.Grayscale).Build(Channel(100)));
        byte[] noInk = Enumerable.Repeat((byte)255, Width * Height).ToArray();
        string cmyk = Psd("cmyk.psd",
            new PsdBuilder(Width, Height).Mode(PsdBuilder.Cmyk).Build(new byte[Width * Height], noInk, noInk, noInk));

        byte[] grayPixels = Decode(gray, out _, out _);
        byte[] cmykPixels = Decode(cmyk, out _, out _);

        Assert.Equal([100, 100, 100, 255], grayPixels[..4]);
        Assert.Equal([255, 255, 0, 255], cmykPixels[..4]); // all the cyan there is, and nothing else
    }

    [Fact]
    public void Decode_WiderRowPitch_WritesRowsAtThatPitch()
    {
        string path = Psd("picture.psd", new PsdBuilder(Width, Height).Compression(1).Build(RgbChannels));

        Assert.Equal(ExpectedBgra(), Decode(path, out _, out _, rowPadding: 40));
    }

    [Fact]
    public void Decode_FileCutOffInsideThePicture_Throws()
    {
        byte[] file = new PsdBuilder(Width, Height).Build(RgbChannels);
        string path = Psd("cut.psd", file[..^7]);

        Assert.ThrowsAny<Exception>(() => Decode(path, out _, out _));
    }

    // Packed row lengths and the row count come from the file; believed, they ask for gigabytes before the read finds
    // the file too short.
    [Fact]
    public void Decode_PackedRowLongerThanTheFile_AsksForNoMemoryForIt()
    {
        byte[] file = new PsdBuilder(Width, Height).Large().Compression(1).Build(RgbChannels);
        int table = (int)PsdContainer.Read(new MemoryStream(file))!.DataOffset;
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(table), 0x7FFF_FFC0); // the first row's length

        AssertDecodeFailsWithoutMemory(Psd("long-row.psb", file));
    }

    [Fact]
    public void Decode_MoreRowsThanTheFileHasLengthsFor_AsksForNoMemoryForThem()
    {
        byte[] file = new PsdBuilder(Width, Height).Compression(1).Build(RgbChannels);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(14), 0x0AAA_AAAA); // the height: a table of lengths 1 GB long

        AssertDecodeFailsWithoutMemory(Psd("tall.psd", file));
    }

    // An unpacked picture takes one byte a sample; a file cut off, or stating the wrong size, has fewer.
    [Fact]
    public void Decode_UnpackedPictureLargerThanTheFile_AsksForNoMemoryForIt()
    {
        byte[] file = new PsdBuilder(Width, Height).Build(RgbChannels);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(18), 0x000F_FFFF); // the width: 12 MB of picture

        AssertDecodeFailsWithoutMemory(Psd("wide.psd", file));
    }

    void AssertDecodeFailsWithoutMemory(string path)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.ThrowsAny<Exception>(() => Decode(path, out _, out _));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1 << 20);
    }

    [Fact]
    public void Decode_FileOfAKindTheViewerDoesNotDecode_Throws()
    {
        string path = Psd("lab.psd", new PsdBuilder(Width, Height).Mode(PsdBuilder.Lab).Build(RgbChannels));

        Assert.ThrowsAny<Exception>(() => Decode(path, out _, out _));
    }

    // The thumbnail is teal; the picture's samples are cut off, so a full decode would fail.
    [Fact]
    public void DecodeSquareBgra_FileWithAThumbnail_IsBuiltFromItWithoutReadingThePicture()
    {
        byte[] jpeg = File.ReadAllBytes(_images.SaveSolid("thumb.jpg", 16, 16, Color.Teal, ImageFormat.Jpeg));
        byte[] file = new PsdBuilder(Width, Height).Thumbnail(jpeg).Build(RgbChannels);
        string path = Psd("thumbnail.psd", file[..^7]);

        byte[] square = ImageDecoder.DecodeSquareBgra(path, 8);

        Assert.Equal(8 * 8 * 4, square.Length);
        Assert.InRange(square[0], 118, 138);  // blue of teal
        Assert.InRange(square[1], 118, 138);
        Assert.InRange(square[2], 0, 10);
    }

    [Fact]
    public void DecodeSquareBgra_FileWithoutAThumbnail_IsBuiltFromThePicture()
    {
        byte[] solid = Enumerable.Repeat((byte)200, Width * Height).ToArray();
        string path = Psd("plain.psd", new PsdBuilder(Width, Height).Build(solid, new byte[Width * Height], solid));

        byte[] square = ImageDecoder.DecodeSquareBgra(path, 2);

        Assert.Equal([200, 0, 200, 255], square[..4]);
    }
}
