using Graylight.Domain.Colour;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Colour;

// The expected colours were worked out apart from the code, with plain arithmetic, and agree with what LittleCMS
// makes of the same profiles to within one step.
public sealed class DisplayTransformTests
{
    static readonly double[][] P3 = [[0.5151, 0.2412, -0.0011], [0.2920, 0.6922, 0.0419], [0.1571, 0.0666, 0.7841]];

    static readonly byte[] AdobeRgbMonitor = IccBuilder.Profile(IccBuilder.AdobeRgb, IccBuilder.Gamma(2.2));
    static readonly byte[] P3Monitor = IccBuilder.Profile(P3, IccBuilder.SrgbFormula(), version: 4);

    static double SrgbToLinear(int stored)
    {
        double value = stored / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    // What an sRGB pixel becomes on the monitor: linear light, mixed, clamped to 0..1, and interpolated in the table,
    // whose steps are spaced evenly along the cube root of the light.
    static (int Red, int Green, int Blue) Shown(DisplayTransform transform, int red, int green, int blue)
    {
        double[] linear = [SrgbToLinear(red), SrgbToLinear(green), SrgbToLinear(blue)];
        int[] stored = new int[3];
        for (int channel = 0; channel < 3; channel++)
        {
            double light = transform.Mix[channel * 3] * linear[0] + transform.Mix[channel * 3 + 1] * linear[1]
                         + transform.Mix[channel * 3 + 2] * linear[2];
            double position = Math.Cbrt(Math.Clamp(light, 0, 1)) * (DisplayTransform.Steps - 1);
            int below = Math.Min((int)position, DisplayTransform.Steps - 2);
            double low = transform.Stored[below * 3 + channel], high = transform.Stored[(below + 1) * 3 + channel];
            stored[channel] = (int)Math.Round((low + (high - low) * (position - below)) * 255);
        }
        return (stored[0], stored[1], stored[2]);
    }

    static void AssertShown(byte[] monitor, (int, int, int) srgb, (int Red, int Green, int Blue) expected)
    {
        var (red, green, blue) = Shown(DisplayTransform.From(monitor)!, srgb.Item1, srgb.Item2, srgb.Item3);

        Assert.InRange(red, expected.Red - 1, expected.Red + 1);
        Assert.InRange(green, expected.Green - 1, expected.Green + 1);
        Assert.InRange(blue, expected.Blue - 1, expected.Blue + 1);
    }

    [Fact]
    public void From_MonitorThatIsSrgb_IsNull()
    {
        Assert.Null(DisplayTransform.From(IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbFormula(), version: 4)));
        Assert.Null(DisplayTransform.From(IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbTable(1024))));
    }

    [Fact]
    public void From_BytesThatAreNoProfile_IsNull()
    {
        Assert.Null(DisplayTransform.From([]));
        Assert.Null(DisplayTransform.From(new byte[400]));
    }

    [Fact]
    public void From_ProfileWithoutPrimaries_IsNull() => Assert.Null(DisplayTransform.From(IccBuilder.WithoutTags()));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void From_ProfileWithACurveThatIsNotRead_IsNull(int channel)
    {
        byte[][] curves = [IccBuilder.Gamma(2.2), IccBuilder.Gamma(2.2), IccBuilder.Gamma(2.2)];
        curves[channel] = IccBuilder.Formula(1, 2.2, 1, 0);

        Assert.Null(DisplayTransform.From(IccBuilder.Profile(IccBuilder.AdobeRgb, curves)));
    }

    // sRGB's primaries lie inside Adobe RGB's, so each becomes a mix that is less than full.
    [Theory]
    [InlineData(255, 0, 0, 219, 0, 0)]
    [InlineData(0, 255, 0, 144, 255, 60)]
    [InlineData(0, 0, 255, 0, 2, 250)]
    [InlineData(255, 255, 0, 255, 255, 60)]
    [InlineData(200, 100, 50, 177, 100, 56)]
    [InlineData(20, 200, 120, 114, 199, 124)]
    public void From_AdobeRgbMonitor_ShowsSrgbColoursByALessSaturatedMix(
        int red, int green, int blue, int shownRed, int shownGreen, int shownBlue)
        => AssertShown(AdobeRgbMonitor, (red, green, blue), (shownRed, shownGreen, shownBlue));

    // Grey stays grey but follows the monitor's plain power curve, where sRGB's has a straight part. The darkest
    // values are where a table of the curve would be coarsest.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 6)]
    [InlineData(3, 11)]
    [InlineData(10, 18)]
    [InlineData(128, 127)]
    [InlineData(255, 255)]
    public void From_AdobeRgbMonitor_ShowsGreysByTheMonitorsCurve(int grey, int shown)
        => AssertShown(AdobeRgbMonitor, (grey, grey, grey), (shown, shown, shown));

    [Theory]
    [InlineData(255, 0, 0, 234, 51, 35)]
    [InlineData(0, 255, 0, 117, 251, 76)]
    [InlineData(0, 0, 255, 0, 0, 245)]
    [InlineData(200, 100, 50, 187, 105, 62)]
    [InlineData(3, 3, 3, 3, 3, 3)]
    [InlineData(128, 128, 128, 128, 128, 128)]
    public void From_DisplayP3Monitor_WhoseCurveIsAFormula_ShowsSrgbColoursRight(
        int red, int green, int blue, int shownRed, int shownGreen, int shownBlue)
        => AssertShown(P3Monitor, (red, green, blue), (shownRed, shownGreen, shownBlue));

    [Theory]
    [InlineData(255, 0, 0, 234, 51, 35)]
    [InlineData(200, 100, 50, 187, 105, 62)]
    [InlineData(3, 3, 3, 3, 3, 3)]
    public void From_MonitorWhoseCurveIsATable_ShowsTheSameAsByFormula(
        int red, int green, int blue, int shownRed, int shownGreen, int shownBlue)
        => AssertShown(IccBuilder.Profile(P3, IccBuilder.SrgbTable(1024)), (red, green, blue),
                       (shownRed, shownGreen, shownBlue));

    // sRGB's primaries with a different power for each channel: only the curves differ, each its own way.
    [Theory]
    [InlineData(128, 128, 128, 109, 127, 141)]
    [InlineData(200, 100, 50, 188, 100, 68)]
    [InlineData(10, 10, 10, 10, 18, 27)]
    public void From_MonitorWithACurveForEachChannel_UsesEachForItsOwn(
        int red, int green, int blue, int shownRed, int shownGreen, int shownBlue)
    {
        byte[] monitor = IccBuilder.Profile(
            IccBuilder.Srgb, [IccBuilder.Gamma(1.8), IccBuilder.Gamma(2.2), IccBuilder.Gamma(2.6)]);

        AssertShown(monitor, (red, green, blue), (shownRed, shownGreen, shownBlue));
    }

    [Fact]
    public void From_AnyMonitor_KeepsBlackBlackAndWhiteWhite()
    {
        DisplayTransform transform = DisplayTransform.From(P3Monitor)!;

        Assert.Equal((0, 0, 0), Shown(transform, 0, 0, 0));
        Assert.Equal((255, 255, 255), Shown(transform, 255, 255, 255));
        Assert.Equal(DisplayTransform.Steps * 3, transform.Stored.Length);
        Assert.Equal(9, transform.Mix.Length);
    }
}
