using System.Drawing;
using System.Runtime.InteropServices;
using Graylight.Desktop.Graphics;
using Vortice.Direct3D12;
using Xunit;

namespace Graylight.Desktop.UnitTests.Graphics;

// Drawn much smaller, a texture without smaller copies of itself (mipmaps) shows whichever texels each pixel hits,
// so fine detail flickers; with them, each pixel shows the average of the texels it covers.
[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class MipmapTests(GpuFixture gpu)
{
    const uint White = 0xFFFFFFFF, Black = 0xFF000000, Nothing = 0, Teal = 0xFF008080;

    GraphicsDevice Graphics => gpu.Graphics;

    // Draws the texture at a quarter size, top left, on a frame cleared to nothing: every pixel covers one whole
    // repeat of four columns, and its centre lies between the second and the third.
    RenderedFrame DrawAtAQuarter(uint[] columns, int width, int height, bool mipmapped)
        => Draw(columns, width, height, mipmapped, Math.Max(1, width / 4), Math.Max(1, height / 4));

    RenderedFrame Draw(uint[] columns, int width, int height, bool mipmapped, int drawnWidth, int drawnHeight)
    {
        int slot = Graphics.Srv.Allocate();
        ID3D12Resource? texture = null;
        Graphics.ClearTransparent = true;
        try
        {
            return gpu.Capture(() =>
            {
                var staging = new StagingTexture(Graphics, width, height, mipmapped);
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                        Marshal.WriteInt32(staging.Mapped + y * (int)staging.RowPitch + x * 4, (int)columns[x % columns.Length]);
                }
                texture = staging.Upload(slot);

                Graphics.DrawQuad(slot, ViewConstants.PixelRect(0, 0, drawnWidth, drawnHeight,
                                                           GpuFixture.Width, GpuFixture.Height));
            });
        }
        finally
        {
            Graphics.ClearTransparent = false;
            Graphics.DeferRelease(texture, slot);
        }
    }

    [Fact]
    public void Draw_TextureWithoutSmallerCopies_ShowsOnlyTheTexelsEachPixelHits()
    {
        RenderedFrame frame = DrawAtAQuarter([White, Black, Black, White], 64, 64, mipmapped: false);

        frame.AssertPixel(Color.FromArgb(255, 0, 0, 0), 0, 0);
        frame.AssertPixel(Color.FromArgb(255, 0, 0, 0), 9, 13);
    }

    // Beyond the quad the frame stays as cleared: making the copies does not disturb the frame being recorded.
    [Fact]
    public void Draw_TextureWithSmallerCopies_ShowsTheAverageOfWhatEachPixelCovers()
    {
        RenderedFrame frame = DrawAtAQuarter([White, Black, Black, White], 64, 64, mipmapped: true);

        frame.AssertPixel(Color.FromArgb(255, 128, 128, 128), 0, 0, tolerance: 2);
        frame.AssertPixel(Color.FromArgb(255, 128, 128, 128), 9, 13, tolerance: 2);
        frame.AssertPixel(Color.FromArgb(255, 128, 128, 128), 15, 15, tolerance: 2);

        frame.AssertPixel(Color.FromArgb(0, 0, 0, 0), 16, 16);
        frame.AssertPixel(Color.FromArgb(0, 0, 0, 0), GpuFixture.Width - 1, GpuFixture.Height - 1);
        gpu.AssertDeviceHealthy();
    }

    // Eight columns to a repeat, two of them white, drawn at an eighth: three copies down, where a texel stands for
    // one whole repeat. That copy is only right if each one on the way was made from the one above it.
    [Fact]
    public void Draw_TextureDrawnMuchSmaller_ShowsTheAverageOfEverythingEachPixelCovers()
    {
        uint[] columns = [White, Black, Black, Black, Black, Black, Black, White];

        RenderedFrame frame = Draw(columns, 64, 64, mipmapped: true, drawnWidth: 8, drawnHeight: 8);

        frame.AssertPixel(Color.FromArgb(255, 64, 64, 64), 0, 0, tolerance: 2);
        frame.AssertPixel(Color.FromArgb(255, 64, 64, 64), 5, 3, tolerance: 2);
    }

    // A transparent texel has no colour to give: half white, half nothing averages to white at half coverage, not
    // grey, which the premultiplied frame holds as half of each channel.
    [Fact]
    public void Draw_TextureWithSmallerCopies_LeavesTheColourOfTransparentTexelsOutOfTheAverage()
    {
        RenderedFrame frame = DrawAtAQuarter([Nothing, White, White, Nothing], 64, 64, mipmapped: true);

        frame.AssertPixel(Color.FromArgb(128, 128, 128, 128), 5, 5, tolerance: 2);
    }

    // Where nothing has any colour to give, the average is nothing, whatever colour the transparent texels carry.
    [Fact]
    public void Draw_TextureWithSmallerCopies_KeepsWhatIsWhollyTransparentTransparent()
    {
        RenderedFrame frame = DrawAtAQuarter([0x00FFFFFF, Nothing, 0x00FF0000, Nothing], 64, 64, mipmapped: true);

        frame.AssertPixel(Color.FromArgb(0, 0, 0, 0), 5, 5);
        frame.AssertPixel(Color.FromArgb(0, 0, 0, 0), 15, 15);
    }

    // A wide, flat picture is a single row of texels a few copies down, and the copies below that are made from a
    // row that has no second row to average with. Drawn at an eighth of its width, it is one of those that shows.
    [Fact]
    public void Draw_TextureThatIsASingleRowFurtherDown_KeepsItsColourAndItsCoverage()
    {
        RenderedFrame frame = Draw([Teal, Teal, Teal, Teal], 256, 2, mipmapped: true, drawnWidth: 32, drawnHeight: 1);

        frame.AssertPixel(Color.FromArgb(255, 0, 128, 128), 0, 0, tolerance: 1);
        frame.AssertPixel(Color.FromArgb(255, 0, 128, 128), 31, 0, tolerance: 1);
    }

    // Halving a size that is odd, or one that is already a single texel, must still give copies down to the last.
    [Theory]
    [InlineData(37, 21)]
    [InlineData(640, 4)]
    [InlineData(4, 640)]
    [InlineData(5, 4)]
    [InlineData(4, 4)]
    public void Draw_TextureOfAnySize_KeepsASolidColourAtEverySize(int width, int height)
    {
        RenderedFrame frame = DrawAtAQuarter([Teal, Teal, Teal, Teal], width, height, mipmapped: true);

        frame.AssertPixel(Color.FromArgb(255, 0, 128, 128), 0, 0, tolerance: 1);
        gpu.AssertDeviceHealthy();
    }
}
