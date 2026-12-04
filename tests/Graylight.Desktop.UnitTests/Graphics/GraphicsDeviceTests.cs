using System.Drawing;
using System.Numerics;
using Graylight.Desktop.Graphics;
using Xunit;

namespace Graylight.Desktop.UnitTests.Graphics;

[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class GraphicsDeviceTests(GpuFixture gpu)
{
    GraphicsDevice Graphics => gpu.Graphics;

    [Fact]
    public void FrameOpacity_FadesEverythingDrawn()
    {
        ViewConstants white = ViewConstants.PixelRect(0, 0, GpuFixture.Width, GpuFixture.Height,
                                                      GpuFixture.Width, GpuFixture.Height);

        RenderedFrame solid, faded;
        Graphics.ClearTransparent = true;
        try
        {
            solid = gpu.Capture(() => Graphics.DrawSolid(white, Vector4.One));
            Graphics.FrameOpacity = 0.5f;
            faded = gpu.Capture(() => Graphics.DrawSolid(white, Vector4.One));
        }
        finally
        {
            Graphics.FrameOpacity = 1f;
            Graphics.ClearTransparent = false;
        }

        solid.AssertPixel(Color.FromArgb(255, 255, 255, 255), 10, 10);
        faded.AssertPixel(Color.FromArgb(128, 128, 128, 128), 10, 10);
    }

    // A rectangle from (100, 100) to (299, 199) with corners of radius 20: just inside a corner lies outside the arc,
    // a little further in lies inside it, and the edges between the corners are filled to the last pixel.
    [Fact]
    public void DrawSolid_WithACornerRadius_LeavesTheCornersOpenAndFillsTheRest()
    {
        ViewConstants rounded = ViewConstants.PixelRect(100, 100, 200, 100, GpuFixture.Width, GpuFixture.Height)
            with { CornerRadius = 20 };

        RenderedFrame frame = gpu.Capture(() => Graphics.DrawSolid(rounded, Vector4.One));

        Color white = Color.FromArgb(255, 255, 255, 255);
        frame.AssertPixel(RenderedFrame.Backdrop, 102, 102);
        frame.AssertPixel(RenderedFrame.Backdrop, 297, 197);
        frame.AssertPixel(white, 110, 110);
        frame.AssertPixel(white, 289, 189);
        frame.AssertPixel(white, 200, 100);
        frame.AssertPixel(white, 299, 150);
    }

    [Fact]
    public void Init_CreatesADeviceAndBuffersOfAtLeastTheRequestedSize()
    {
        Assert.NotNull(Graphics.Device);
        Assert.True(Graphics.BufferWidth >= GpuFixture.Width);
        Assert.True(Graphics.BufferHeight >= GpuFixture.Height);
    }

    [Fact]
    public void Resize_ToASmallerSize_KeepsTheBuffers()
    {
        int width = Graphics.BufferWidth, height = Graphics.BufferHeight;

        Graphics.Resize(width / 2, height / 2);
        Graphics.Resize(0, -5); // degenerate sizes are ignored

        Assert.Equal(width, Graphics.BufferWidth);
        Assert.Equal(height, Graphics.BufferHeight);
    }

    [Fact]
    public void Resize_ToALargerSize_GrowsTheBuffersInSteps()
    {
        int width = Graphics.BufferWidth, height = Graphics.BufferHeight;

        Graphics.Resize(width + 1, height);

        int nextMultipleOf256 = (width + 1 + 255) & ~255;
        Assert.Equal(nextMultipleOf256, Graphics.BufferWidth);
        Assert.Equal(height, Graphics.BufferHeight);
        gpu.Frame(() => { });
        gpu.AssertDeviceHealthy();
    }

    [Fact]
    public void SrvSlots_AreDistinctAndAFreedOneIsHandedOutAgain()
    {
        int first = Graphics.Srv.Allocate();
        int second = Graphics.Srv.Allocate();
        Assert.NotEqual(first, second);

        Graphics.Srv.Free(first);
        Assert.Equal(first, Graphics.Srv.Allocate());

        Graphics.Srv.Free(first);
        Graphics.Srv.Free(second);
    }

    [Fact]
    public void SrvSlots_WhenEveryOneIsTaken_AllocatingThrows()
    {
        var taken = new List<int>();
        try
        {
            Assert.Throws<InvalidOperationException>(() =>
            {
                for (int i = 0; i <= SrvHeap.Capacity; i++)
                    taken.Add(Graphics.Srv.Allocate());
            });
        }
        finally
        {
            foreach (int slot in taken) Graphics.Srv.Free(slot);
        }
    }

    // The first wait lets a release left over from an earlier test land, so it cannot free a lower slot mid-test.
    [Fact]
    public void DeferRelease_FreesTheSlotOnlyAfterTheGpuHasCaughtUp()
    {
        Graphics.WaitForGpu();
        int slot = Graphics.Srv.Allocate();

        Graphics.DeferRelease(null, slot);
        int other = Graphics.Srv.Allocate();
        Assert.NotEqual(slot, other); // still reserved for in-flight work

        Graphics.WaitForGpu();
        Assert.Equal(slot, Graphics.Srv.Allocate());

        Graphics.Srv.Free(slot);
        Graphics.Srv.Free(other);
    }
}
