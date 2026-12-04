using Graylight.Domain.Colour;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Domain.UnitTests.Colour;

public sealed class IccCurveTests
{
    static double At(byte[] curve, double input) => IccCurve.Evaluate(curve, input);

    [Fact]
    public void Evaluate_CurveWithNoEntries_IsAStraightLine()
    {
        Assert.Equal(0.3, At(IccBuilder.Straight(), 0.3), 6);
    }

    [Fact]
    public void Evaluate_CurveWithOneEntry_IsAPowerWithThatExponent()
    {
        Assert.Equal(0.25, At(IccBuilder.Gamma(2.0), 0.5), 6);
        Assert.Equal(0.125, At(IccBuilder.Gamma(3.0), 0.5), 6);
    }

    [Fact]
    public void Evaluate_Table_IsReadBetweenItsEntries()
    {
        byte[] table = IccBuilder.Table(0, 0.2, 1);

        Assert.Equal(0, At(table, 0), 4);
        Assert.Equal(0.1, At(table, 0.25), 4);
        Assert.Equal(0.2, At(table, 0.5), 4);
        Assert.Equal(0.6, At(table, 0.75), 4);
        Assert.Equal(1, At(table, 1), 4);
    }

    [Fact]
    public void Evaluate_FormulaThatIsAPower_RaisesToIt()
    {
        Assert.Equal(0.25, At(IccBuilder.Formula(0, 2.0), 0.5), 4);
    }

    // (a·x + b)^g from the threshold d up, c·x below it: the kind sRGB is defined by.
    [Fact]
    public void Evaluate_FormulaWithAStraightStart_SwitchesAtItsThreshold()
    {
        byte[] formula = IccBuilder.Formula(3, 2.0, 0.5, 0.5, 0.25, 0.25);

        Assert.Equal(0.5625, At(formula, 0.5), 4);    // (0.5 · 0.5 + 0.5)²
        Assert.Equal(0.390625, At(formula, 0.25), 4); // the threshold itself belongs to the power
        Assert.Equal(0.025, At(formula, 0.1), 4);     // 0.25 · 0.1
    }

    // The same with an offset added to each of the two parts.
    [Fact]
    public void Evaluate_FormulaWithOffsets_AddsThem()
    {
        byte[] formula = IccBuilder.Formula(4, 2.0, 0.5, 0.5, 0.25, 0.2, 0.1, 0.01);

        Assert.Equal(0.6625, At(formula, 0.5), 4);
        Assert.Equal(0.035, At(formula, 0.1), 4);
    }

    [Fact]
    public void Evaluate_CurveOfAKindThatIsNotRead_IsNoNumber()
    {
        byte[] cutOff = IccBuilder.Table(0, 0.5, 1)[..14];

        Assert.True(double.IsNaN(At([], 0.5)));
        Assert.True(double.IsNaN(At([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16], 0.5)));
        Assert.True(double.IsNaN(At(IccBuilder.Formula(1, 2.0, 1, 0), 0.5)));
        Assert.True(double.IsNaN(At(IccBuilder.Formula(2, 2.0, 1, 0, 0), 0.5)));
        Assert.True(double.IsNaN(At(IccBuilder.Formula(3, 2.0, 1, 0), 0.5))); // too few parameters for its kind
        Assert.True(double.IsNaN(At(IccBuilder.Formula(4, 2.0, 1, 0, 0.5, 0.2), 0.5)));
        Assert.True(double.IsNaN(At(cutOff, 0.5)));
    }
}
