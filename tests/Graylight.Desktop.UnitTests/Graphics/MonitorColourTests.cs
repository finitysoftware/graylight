using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using Graylight.Desktop.Graphics;
using Graylight.Domain.Colour;
using Graylight.TestSupport;
using Vortice.Direct3D12;
using Xunit;

namespace Graylight.Desktop.UnitTests.Graphics;

// On a monitor that is not sRGB every colour drawn is changed to the values that monitor needs to show it. The
// expected values were worked out apart from the code and agree with LittleCMS to within one step.
[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class MonitorColourTests(GpuFixture gpu) : IDisposable
{
    static readonly double[][] P3 = [[0.5151, 0.2412, -0.0011], [0.2920, 0.6922, 0.0419], [0.1571, 0.0666, 0.7841]];

    static readonly byte[] AdobeRgbMonitor = IccBuilder.Profile(IccBuilder.AdobeRgb, IccBuilder.Gamma(2.2));
    static readonly byte[] P3Monitor = IccBuilder.Profile(P3, IccBuilder.SrgbFormula(), version: 4);

    GraphicsDevice Graphics => gpu.Graphics;

    public void Dispose()
    {
        Graphics.ClearTransparent = false;
        Graphics.ShowOnMonitor(null);
    }

    void ShowOn(byte[] monitorProfile)
        => Graphics.ShowOnMonitor(Graphics.PrepareMonitor(DisplayTransform.From(monitorProfile)));

    Color Solid(int red, int green, int blue, float opacity = 1f)
    {
        RenderedFrame frame = gpu.Capture(() =>
        {
            ViewConstants quad = ViewConstants.PixelRect(0, 0, GpuFixture.Width, GpuFixture.Height,
                                                         GpuFixture.Width, GpuFixture.Height);
            quad.Opacity = opacity;
            Graphics.DrawSolid(quad, new Vector4(red / 255f, green / 255f, blue / 255f, 1f));
        });
        return frame.At(GpuFixture.Width / 2, GpuFixture.Height / 2);
    }

    // A texture of one colour, uploaded in the same frame that draws it in the top left corner.
    Color Textured(int red, int green, int blue, int size = 4, bool mipmapped = false, int drawnSize = 64)
    {
        int slot = Graphics.Srv.Allocate();
        ID3D12Resource? texture = null;
        try
        {
            RenderedFrame frame = gpu.Capture(() =>
            {
                var staging = new StagingTexture(Graphics, size, size, mipmapped);
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                        Marshal.WriteInt32(staging.Mapped + y * (int)staging.RowPitch + x * 4,
                                           unchecked((int)(0xFF000000 | (uint)red << 16 | (uint)green << 8 | (uint)blue)));
                }
                texture = staging.Upload(slot);
                Graphics.DrawQuad(slot, ViewConstants.PixelRect(0, 0, drawnSize, drawnSize,
                                                                GpuFixture.Width, GpuFixture.Height));
            });
            return frame.At(drawnSize / 2, drawnSize / 2);
        }
        finally
        {
            Graphics.DeferRelease(texture, slot);
        }
    }

    static void AssertColour(Color actual, int red, int green, int blue, int tolerance = 1)
        => Assert.True(Math.Abs(actual.R - red) <= tolerance && Math.Abs(actual.G - green) <= tolerance
                       && Math.Abs(actual.B - blue) <= tolerance && actual.A == 255,
                       $"expected ({red}, {green}, {blue}), got {actual}");

    [Theory]
    [InlineData(255, 0, 0, 219, 0, 0)]
    [InlineData(0, 255, 0, 144, 255, 60)]
    [InlineData(0, 0, 255, 0, 2, 250)]
    [InlineData(200, 100, 50, 177, 100, 56)]
    [InlineData(128, 128, 128, 127, 127, 127)]
    [InlineData(3, 3, 3, 11, 11, 11)]
    [InlineData(1, 0, 0, 6, 0, 0)]
    [InlineData(0, 0, 0, 0, 0, 0)]
    [InlineData(255, 255, 255, 255, 255, 255)]
    public void Draw_OnAnAdobeRgbMonitor_ChangesASolidColourToWhatThatMonitorNeeds(
        int red, int green, int blue, int shownRed, int shownGreen, int shownBlue)
    {
        ShowOn(AdobeRgbMonitor);

        AssertColour(Solid(red, green, blue), shownRed, shownGreen, shownBlue);
    }

    [Theory]
    [InlineData(255, 0, 0, 234, 51, 35)]
    [InlineData(0, 255, 0, 117, 251, 76)]
    [InlineData(20, 200, 120, 93, 197, 127)]
    [InlineData(3, 3, 3, 3, 3, 3)]
    [InlineData(1, 1, 1, 1, 1, 1)]
    public void Draw_OnADisplayP3Monitor_ChangesAPicturesPixelsToWhatThatMonitorNeeds(
        int red, int green, int blue, int shownRed, int shownGreen, int shownBlue)
    {
        ShowOn(P3Monitor);

        AssertColour(Textured(red, green, blue), shownRed, shownGreen, shownBlue);
    }

    // sRGB's primaries with a different power for each channel: each value follows its own channel's curve.
    [Fact]
    public void Draw_OnAMonitorWithACurveForEachChannel_UsesEachForItsOwn()
    {
        ShowOn(IccBuilder.Profile(IccBuilder.Srgb, [IccBuilder.Gamma(1.8), IccBuilder.Gamma(2.2), IccBuilder.Gamma(2.6)]));

        AssertColour(Solid(128, 128, 128), 109, 127, 141);
        AssertColour(Textured(200, 100, 50), 188, 100, 68);
    }

    // sRGB's primaries with a straight-line curve, steepest along the cube root of the light: these greys come out
    // two steps too dark unless the curve is read between its two nearest points.
    [Theory]
    [InlineData(198, 144)]
    [InlineData(216, 175)]
    [InlineData(226, 194)]
    [InlineData(239, 220)]
    public void Draw_OnAMonitorWithAStraightCurve_ReadsTheCurveBetweenItsPoints(int grey, int shown)
    {
        ShowOn(IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.Gamma(1.0)));

        AssertColour(Solid(grey, grey, grey), shown, shown, shown);
    }

    // A monitor whose primaries lie inside sRGB's, each a mix of eight tenths of one and a tenth of each other. It
    // cannot show sRGB's own primaries: what it would need of a channel is more than all of it, or less than none.
    [Theory]
    [InlineData(255, 0, 0, 255, 0, 0)]
    [InlineData(200, 100, 50, 220, 79, 0)]
    [InlineData(20, 200, 120, 0, 219, 110)]
    [InlineData(128, 128, 128, 127, 127, 127)]
    public void Draw_ColourTheMonitorCannotShow_IsCutOffAtWhatItCan(
        int red, int green, int blue, int shownRed, int shownGreen, int shownBlue)
    {
        double[][] narrow = [[0.4016, 0.2558, 0.0922], [0.3660, 0.6018, 0.1505], [0.1966, 0.1424, 0.5824]];
        ShowOn(IccBuilder.Profile(narrow, IccBuilder.Gamma(2.2)));

        AssertColour(Solid(red, green, blue), shownRed, shownGreen, shownBlue);
    }

    // The colour is changed before it is weighed by its coverage: a quarter of the monitor's value for this grey,
    // 44, and not the monitor's value for a quarter of the grey, which would be 18.
    [Fact]
    public void Draw_FadedOnAMonitor_FadesTheChangedColour()
    {
        Graphics.ClearTransparent = true;
        ShowOn(AdobeRgbMonitor);

        Color faded = Solid(40, 40, 40, opacity: 0.25f);

        Assert.InRange(faded.R, 10, 12);
        Assert.InRange(faded.G, 10, 12);
        Assert.InRange(faded.B, 10, 12);
        Assert.InRange(faded.A, 63, 65);
    }

    // Too much of a channel is cut off before the fading, too: half of all the red there is, not half of more.
    [Fact]
    public void Draw_ColourTheMonitorCannotShowFaded_IsCutOffFirst()
    {
        double[][] narrow = [[0.4016, 0.2558, 0.0922], [0.3660, 0.6018, 0.1505], [0.1966, 0.1424, 0.5824]];
        Graphics.ClearTransparent = true;
        ShowOn(IccBuilder.Profile(narrow, IccBuilder.Gamma(2.2)));

        Color faded = Solid(255, 0, 0, opacity: 0.5f);

        Assert.InRange(faded.R, 127, 129);
        Assert.Equal((0, 0), (faded.G, faded.B));
    }

    // Making a texture's smaller copies draws with another pipeline in the middle of the frame.
    [Fact]
    public void Draw_PictureWithSmallerCopiesOnAMonitor_IsChangedLikeAnyOther()
    {
        ShowOn(AdobeRgbMonitor);

        AssertColour(Textured(200, 100, 50, size: 64, mipmapped: true, drawnSize: 16), 177, 100, 56);
    }

    [Fact]
    public void Draw_BackOnAnSrgbMonitor_LeavesEveryValueAsItIs()
    {
        ShowOn(AdobeRgbMonitor);
        Solid(200, 100, 50);
        Graphics.ShowOnMonitor(null);

        AssertColour(Solid(200, 100, 50), 200, 100, 50, tolerance: 0);
        AssertColour(Textured(20, 200, 120), 20, 200, 120, tolerance: 0);
    }

    [Fact]
    public void Draw_OnOneMonitorAfterAnother_UsesTheLatest()
    {
        ShowOn(AdobeRgbMonitor);
        Solid(255, 0, 0);
        ShowOn(P3Monitor);

        AssertColour(Solid(255, 0, 0), 234, 51, 35);
        gpu.AssertDeviceHealthy();
    }
}
