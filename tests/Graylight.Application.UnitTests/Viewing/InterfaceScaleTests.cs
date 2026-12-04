using Graylight.Application.Viewing;
using Xunit;

namespace Graylight.Application.UnitTests.Viewing;

public sealed class InterfaceScaleTests
{
    // Windows states the scale of a monitor in dots per inch: 96 at 100 %, 120 at 125 %, 144 at 150 %.
    [Theory]
    [InlineData(96, 1f)]
    [InlineData(120, 1.25f)]
    [InlineData(144, 1.5f)]
    [InlineData(192, 2f)]
    public void FromDpi_IsTheFactorWindowsMeansByIt(int dpi, float factor)
    {
        Assert.Equal(new InterfaceScale(factor), InterfaceScale.FromDpi(dpi));
    }

    [Fact]
    public void One_LeavesEveryLengthAsItWasDesigned()
    {
        Assert.Equal(InterfaceScale.FromDpi(96), InterfaceScale.One);
        Assert.Equal(34, InterfaceScale.One.Pixels(34));
        Assert.Equal(55, InterfaceScale.One.Pixels(55));
    }

    [Fact]
    public void Pixels_AreTheDesignedLengthTimesTheFactor()
    {
        Assert.Equal(51, InterfaceScale.FromDpi(144).Pixels(34));
        Assert.Equal(110, InterfaceScale.FromDpi(192).Pixels(55));
    }

    // A length never ends between two pixels, and a half goes up: 55 at 125 % is 68.75, 10 is 12.5, 2 is 2.5.
    [Fact]
    public void Pixels_AreWhole_AndAHalfIsRoundedUp()
    {
        var scale = InterfaceScale.FromDpi(120);

        Assert.Equal(69, scale.Pixels(55));
        Assert.Equal(13, scale.Pixels(10));
        Assert.Equal(3, scale.Pixels(2));
    }
}
