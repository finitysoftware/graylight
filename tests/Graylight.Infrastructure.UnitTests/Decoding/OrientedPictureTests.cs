using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using Graylight.Infrastructure.Decoding;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Decoding;

// A camera stores a picture as its sensor lies and notes how it was held in the EXIF orientation, 1 to 8.
public sealed class OrientedPictureTests : IDisposable
{
    static readonly Color A = Color.Red, B = Color.Lime, C = Color.Blue, D = Color.White;

    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    // What a picture of four blocks,  A B / C D,  shows in its four corners once turned.
    static Color[] Turned(int orientation) => orientation switch
    {
        2 => [B, A, D, C], // mirrored left to right
        3 => [D, C, B, A], // half a turn
        4 => [C, D, A, B], // mirrored top to bottom
        5 => [A, C, B, D], // mirrored along the diagonal
        6 => [C, A, D, B], // a quarter turn clockwise
        7 => [D, B, C, A], // mirrored along the other diagonal
        8 => [B, D, A, C], // a quarter turn counter-clockwise
        _ => [A, B, C, D],
    };

    // Saves solid blocks, given row by row, with the EXIF orientation tag (0x0112).
    string Save(string name, int blockSize, Color[][] blocks, int orientation)
    {
        string path = _images.PathFor(name);
        using var bitmap = new Bitmap(blocks[0].Length * blockSize, blocks.Length * blockSize, PixelFormat.Format32bppArgb);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            for (int row = 0; row < blocks.Length; row++)
            {
                for (int column = 0; column < blocks[row].Length; column++)
                {
                    using var brush = new SolidBrush(blocks[row][column]);
                    graphics.FillRectangle(brush, column * blockSize, row * blockSize, blockSize, blockSize);
                }
            }
        }

        var note = (PropertyItem)RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
        note.Id = 0x0112;
        note.Type = 3; // a 16-bit number
        note.Len = 2;
        note.Value = BitConverter.GetBytes((ushort)orientation);
        bitmap.SetPropertyItem(note);
        bitmap.Save(path, name.EndsWith(".jpg") ? ImageFormat.Jpeg : ImageFormat.Tiff);
        return path;
    }

    // Sixteen-pixel blocks survive JPEG's lossy coding as solid colours; a TIFF keeps every pixel, so one is enough.
    static int BlockSize(string extension) => extension == ".jpg" ? 16 : 1;

    static int Tolerance(string extension) => extension == ".jpg" ? 6 : 0;

    static byte[] Decode(string path, out int width, out int height)
    {
        using var target = new PixelDestination(rowPadding: 8);
        ImageDecoder.DecodeToBgraDestination(path, target.Provide, out width, out height);
        return target.Pixels();
    }

    // Checks the pixel in the middle of a block.
    static void AssertBlock(Color expected, byte[] bgra, int width, int blockSize, int column, int row, int tolerance)
    {
        int pixel = (row * blockSize + blockSize / 2) * width + column * blockSize + blockSize / 2;
        Assert.InRange(bgra[pixel * 4], expected.B - tolerance, expected.B + tolerance);
        Assert.InRange(bgra[pixel * 4 + 1], expected.G - tolerance, expected.G + tolerance);
        Assert.InRange(bgra[pixel * 4 + 2], expected.R - tolerance, expected.R + tolerance);
        Assert.Equal(255, bgra[pixel * 4 + 3]);
    }

    public static TheoryData<string, int> EveryOrientation()
    {
        var cases = new TheoryData<string, int>();
        foreach (string extension in new[] { ".jpg", ".tif" })
        {
            for (int orientation = 1; orientation <= 8; orientation++) cases.Add(extension, orientation);
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(EveryOrientation))]
    public void Decode_PictureWithAnOrientation_ComesOutUpright(string extension, int orientation)
    {
        int block = BlockSize(extension);
        string path = Save("four" + extension, block, [[A, B], [C, D]], orientation);

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal((2 * block, 2 * block), (width, height));
        Color[] expected = Turned(orientation);
        AssertBlock(expected[0], pixels, width, block, 0, 0, Tolerance(extension));
        AssertBlock(expected[1], pixels, width, block, 1, 0, Tolerance(extension));
        AssertBlock(expected[2], pixels, width, block, 0, 1, Tolerance(extension));
        AssertBlock(expected[3], pixels, width, block, 1, 1, Tolerance(extension));
    }

    // A picture three blocks wide and one high, as a phone held upright stores it, lying on its side.
    [Theory]
    [InlineData(".jpg", 6, 0)] // a quarter turn clockwise: the left end comes to the top
    [InlineData(".tif", 6, 0)]
    [InlineData(".jpg", 8, 2)] // counter-clockwise: the right end does
    [InlineData(".tif", 8, 2)]
    public void Decode_PictureLyingOnItsSide_IsStoodUpAndHasItsWidthAndHeightSwapped(string extension, int orientation, int top)
    {
        int block = BlockSize(extension);
        Color[] row = [A, B, C];
        string path = Save("lying" + extension, block, [row], orientation);

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal((block, 3 * block), (width, height));
        AssertBlock(row[top], pixels, width, block, 0, 0, Tolerance(extension));
        AssertBlock(B, pixels, width, block, 0, 1, Tolerance(extension));
        AssertBlock(row[2 - top], pixels, width, block, 0, 2, Tolerance(extension));
    }

    // The orientation is looked for at the start of a JPEG and may lie behind other segments, here 60,000 bytes.
    [Fact]
    public void Decode_JpegWhoseOrientationLiesBehindALongSegment_IsStillStoodUp()
    {
        byte[] jpeg = File.ReadAllBytes(Save("plain.jpg", 16, [[A, B, C]], orientation: 6));
        string path = _images.WriteBytes("padded.jpg", IccBuilder.InJpeg(jpeg, new byte[60_000]));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal((16, 48), (width, height));
        AssertBlock(A, pixels, width, 16, 0, 0, 6);
        AssertBlock(C, pixels, width, 16, 0, 2, 6);
    }

    // Tall enough once turned to be written in several pieces at once; rows cycle colours, so a misplaced or missing
    // piece shows.
    [Fact]
    public void Decode_PictureThatIsTallOnceTurned_IsUprightInEveryRow()
    {
        Color[] colours = [A, B, C];
        Color[] row = Enumerable.Range(0, 700).Select(x => colours[x % 3]).ToArray();
        string path = Save("long.tif", 1, [row, row, row], orientation: 6);

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal((3, 700), (width, height));
        for (int y = 0; y < 700; y++)
        {
            AssertBlock(colours[y % 3], pixels, width, 1, 0, y, 0);
            AssertBlock(colours[y % 3], pixels, width, 1, 2, y, 0);
        }
    }

    [Theory]
    [InlineData(".jpg", 6)]
    [InlineData(".tif", 6)]
    [InlineData(".jpg", 3)]
    [InlineData(".tif", 8)]
    public void DecodeSquareBgra_PictureWithAnOrientation_IsUprightToo(string extension, int orientation)
    {
        string path = Save("four" + extension, 16, [[A, B], [C, D]], orientation);

        byte[] square = ImageDecoder.DecodeSquareBgra(path, 8);

        Color[] expected = Turned(orientation);
        AssertBlock(expected[0], square, 8, 4, 0, 0, 6);
        AssertBlock(expected[1], square, 8, 4, 1, 0, 6);
        AssertBlock(expected[2], square, 8, 4, 0, 1, 6);
        AssertBlock(expected[3], square, 8, 4, 1, 1, 6);
    }

    // The profile swaps red and green, so the converted red block comes out green.
    [Fact]
    public void Decode_PictureWithAnOrientationAndAnotherColourSpace_IsConvertedAndUpright()
    {
        byte[] swapped = IccBuilder.Profile(IccBuilder.RedAndGreenSwapped, IccBuilder.Gamma(2.2));
        byte[] jpeg = File.ReadAllBytes(Save("plain.jpg", 16, [[A, C]], orientation: 6));
        string path = _images.WriteBytes("both.jpg", IccBuilder.InJpeg(jpeg, swapped));

        byte[] pixels = Decode(path, out int width, out int height);

        Assert.Equal((16, 32), (width, height));
        AssertBlock(Color.Lime, pixels, width, 16, 0, 0, 6); // the red block, converted, on top
        AssertBlock(Color.Blue, pixels, width, 16, 0, 1, 6);
    }
}
