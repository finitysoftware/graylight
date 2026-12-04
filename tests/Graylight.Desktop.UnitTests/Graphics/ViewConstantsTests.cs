using System.Numerics;
using Graylight.Desktop.Graphics;
using Xunit;

namespace Graylight.Desktop.UnitTests.Graphics;

// Where a quad's corners end up is worked out here as the vertex shader works it out, and compared without any
// tolerance: a turned picture has to land on the same pixels as an upright one.
public sealed class ViewConstantsTests
{
    // Wide and flat: an error in a turn shows most where one side is much the longer.
    static ViewConstants Placed() => ViewConstants.PixelRect(20, 238, 600, 4, 640, 480);

    // Where a corner of the unit quad is drawn; the matrix is stored transposed, for the shader.
    static Vector4 Drawn(ViewConstants quad, float x, float y)
        => Vector4.Transform(new Vector4(x, y, 0f, 1f), Matrix4x4.Transpose(quad.Transform));

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(8)]
    public void TurnedByNoneOrByWholeTurns_TheQuadIsExactlyAsItWas(int quarterTurns)
    {
        Assert.Equal(Placed().Transform, Placed().TurnedRight(quarterTurns).Transform);
    }

    // A quarter to the right: what was the quad's top left is drawn at the rectangle's top right, and so on round.
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void TurnedByAQuarter_EveryCornerIsDrawnExactlyWhereTheNextOneWas(int quarterTurns)
    {
        ViewConstants upright = Placed(), turned = upright.TurnedRight(quarterTurns);

        Assert.Equal(Drawn(upright, 1, 1), Drawn(turned, -1, 1));
        Assert.Equal(Drawn(upright, 1, -1), Drawn(turned, 1, 1));
        Assert.Equal(Drawn(upright, -1, -1), Drawn(turned, 1, -1));
        Assert.Equal(Drawn(upright, -1, 1), Drawn(turned, -1, -1));
    }

    [Fact]
    public void TurnedByTwoQuarters_EveryCornerIsDrawnExactlyWhereTheOppositeOneWas()
    {
        ViewConstants upright = Placed(), turned = upright.TurnedRight(2);

        Assert.Equal(Drawn(upright, 1, -1), Drawn(turned, -1, 1));
        Assert.Equal(Drawn(upright, -1, 1), Drawn(turned, 1, -1));
    }

    [Fact]
    public void TurnedByThreeQuarters_IsAQuarterToTheLeft()
    {
        ViewConstants upright = Placed(), turned = upright.TurnedRight(3);

        Assert.Equal(Drawn(upright, -1, -1), Drawn(turned, -1, 1));
        Assert.Equal(Drawn(upright, 1, 1), Drawn(turned, 1, -1));
    }

    [Fact]
    public void Turning_LeavesTheRestOfTheQuadAsItWas()
    {
        ViewConstants placed = ViewConstants.PixelRect(20, 238, 600, 4, 640, 480, opacity: 0.25f);

        Assert.Equal(0.25f, placed.TurnedRight(1).Opacity);
    }
}
