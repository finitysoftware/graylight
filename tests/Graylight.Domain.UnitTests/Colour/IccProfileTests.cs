using Graylight.Domain.Colour;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Colour;

public sealed class IccProfileTests
{
    static bool NeedsConversion(byte[] profile) => IccProfile.NeedsConversionToSrgb(profile);

    [Fact]
    public void Description_OfAVersionTwoProfile_IsItsText()
    {
        Assert.Equal("test", IccProfile.Description(IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbFormula())));
    }

    // Version 4 states it in as many languages as the maker likes; the first is taken.
    [Fact]
    public void Description_OfAVersionFourProfile_IsTheTextInItsFirstLanguage()
    {
        byte[] profile = IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbFormula(), version: 4,
                                            description: IccBuilder.MultiLanguage("Display P3", "Anzeige P3"));

        Assert.Equal("Display P3", IccProfile.Description(profile));
    }

    [Fact]
    public void Description_OfAProfileWithoutOne_IsNull()
    {
        Assert.Null(IccProfile.Description(IccBuilder.WithoutTags()));
    }

    // A tag too short to state a length, or a text that would run past its end, in either version.
    [Theory]
    [InlineData(new byte[] { 0x64, 0x65, 0x73, 0x63, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0x6D, 0x6C, 0x75, 0x63, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 12 })]
    [InlineData(new byte[] { 0x64, 0x65, 0x73, 0x63, 0, 0, 0, 0, 0, 0, 1, 0xF4, 0x74, 0x65, 0x73, 0x74, 0 })]
    [InlineData(new byte[] { 0x6D, 0x6C, 0x75, 0x63, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 12, 0x65, 0x6E, 0x55, 0x53,
                             0, 0, 0, 8, 0, 0, 1, 0xF4 })]
    public void Description_ThatItsTagCannotHold_IsNull(byte[] description)
    {
        Assert.Null(IccProfile.Description(IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbFormula(),
                                                              description: description)));
    }

    [Theory]
    [InlineData(1024)] // what the profile most files carry uses
    [InlineData(256)]
    public void NeedsConversionToSrgb_SrgbWithItsCurveAsATable_IsFalse(int entries)
    {
        Assert.False(NeedsConversion(IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbTable(entries))));
    }

    [Fact]
    public void NeedsConversionToSrgb_SrgbWithItsCurveAsAFormula_IsFalse()
    {
        Assert.False(NeedsConversion(IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbFormula())));
    }

    // The makers of sRGB profiles round the primaries a little differently.
    [Fact]
    public void NeedsConversionToSrgb_SrgbWithPrimariesRoundedAnotherWay_IsFalse()
    {
        double[][] rounded = [[0.43607, 0.22249, 0.01392], [0.38515, 0.71687, 0.09708], [0.14307, 0.06061, 0.71410]];

        Assert.False(NeedsConversion(IccBuilder.Profile(rounded, IccBuilder.SrgbTable(1024))));
    }

    [Fact]
    public void NeedsConversionToSrgb_OtherPrimaries_IsTrue()
    {
        Assert.True(NeedsConversion(IccBuilder.Profile(IccBuilder.AdobeRgb, IccBuilder.Gamma(2.2))));
        Assert.True(NeedsConversion(IccBuilder.Profile(IccBuilder.AdobeRgb, IccBuilder.SrgbTable(1024))));
        Assert.True(NeedsConversion(IccBuilder.Profile(IccBuilder.RedAndGreenSwapped, IccBuilder.SrgbTable(1024))));
    }

    // Each of the nine numbers counts: here only one of them is off.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void NeedsConversionToSrgb_OnePrimaryOffInOneNumber_IsTrue(int primary, int number)
    {
        double[][] primaries = IccBuilder.Srgb.Select(xyz => (double[])xyz.Clone()).ToArray();
        primaries[primary][number] += 0.01;

        Assert.True(NeedsConversion(IccBuilder.Profile(primaries, IccBuilder.SrgbTable(1024))));
    }

    [Theory]
    [InlineData(1.0)]   // linear light
    [InlineData(1.8)]
    [InlineData(2.2)]   // close to the sRGB curve, and not it
    public void NeedsConversionToSrgb_SrgbPrimariesWithAnotherCurve_IsTrue(double gamma)
    {
        Assert.True(NeedsConversion(IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.Gamma(gamma))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void NeedsConversionToSrgb_OnePrimaryWithAnotherCurve_IsTrue(int primary)
    {
        byte[][] curves = [IccBuilder.SrgbTable(1024), IccBuilder.SrgbTable(1024), IccBuilder.SrgbTable(1024)];
        curves[primary] = IccBuilder.Gamma(2.2);

        Assert.True(NeedsConversion(IccBuilder.Profile(IccBuilder.Srgb, curves)));
    }

    // Byte 9 of a para tag is its function type; only the type sRGB uses (3) is looked into.
    [Fact]
    public void NeedsConversionToSrgb_FormulaOfAnotherKind_IsTrue()
    {
        byte[] formula = IccBuilder.SrgbFormula();
        formula[9] = 4;

        Assert.True(NeedsConversion(IccBuilder.Profile(IccBuilder.Srgb, formula)));
    }

    // A curve stored as a table is compared with sRGB's in two places: in the darks, a tenth of the way up, and in
    // the middle. Each of these tables is sRGB except for one entry next to one of the two.
    [Theory]
    [InlineData(25)]
    [InlineData(127)]
    public void NeedsConversionToSrgb_TableThatLeavesTheSrgbCurveInTheDarksOrInTheMiddle_IsTrue(int falseEntry)
    {
        Assert.True(NeedsConversion(IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbTable(256, falseEntry))));
    }

    // A profile can describe its colour space by tables instead of primaries; unable to tell, the viewer converts.
    [Fact]
    public void NeedsConversionToSrgb_RgbProfileWithoutPrimaries_IsTrue()
    {
        Assert.True(NeedsConversion(IccBuilder.WithoutTags()));
    }

    [Theory]
    [InlineData("CMYK")]
    [InlineData("GRAY")]
    public void NeedsConversionToSrgb_ProfileOfAnotherKindOfPixel_IsFalse(string colourSpace)
    {
        Assert.False(NeedsConversion(IccBuilder.Profile(IccBuilder.AdobeRgb, IccBuilder.Gamma(2.2), colourSpace)));
    }

    [Fact]
    public void NeedsConversionToSrgb_BytesThatAreNoProfile_IsFalse()
    {
        byte[] adobe = IccBuilder.Profile(IccBuilder.AdobeRgb, IccBuilder.Gamma(2.2));
        byte[] noSignature = (byte[])adobe.Clone();
        noSignature[36] = 0; // the "acsp" signature

        Assert.False(NeedsConversion([]));
        Assert.False(NeedsConversion([1, 2, 3, 4, 5, 6, 7, 8]));
        Assert.False(NeedsConversion(noSignature));
        Assert.False(NeedsConversion(adobe[..100])); // cut off inside the header
    }

    // The tag table points into the profile and a curve table states its own length; neither is believed beyond the
    // bytes that are there.
    [Fact]
    public void NeedsConversionToSrgb_DamagedProfile_IsTrueWithoutThrowing()
    {
        byte[] profile = IccBuilder.Profile(IccBuilder.Srgb, IccBuilder.SrgbTable(1024));
        byte[] curve = IccBuilder.SrgbTable(256);
        curve[10] = 0x40; // claims 16384 entries and has 256

        Assert.True(NeedsConversion(profile[..400])); // the header and the table of tags are whole, the tags are not
        Assert.True(NeedsConversion(profile[..150])); // cut off inside the table of tags
        Assert.True(NeedsConversion(IccBuilder.Profile(IccBuilder.Srgb, curve)));
    }
}
