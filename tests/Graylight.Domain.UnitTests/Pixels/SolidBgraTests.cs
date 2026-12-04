using Graylight.Domain.Pixels;
using Xunit;

namespace Graylight.Domain.UnitTests.Pixels;

public sealed class SolidBgraTests
{
    // A frame is RGBA, see-through where the window was, with premultiplied colours: over black they stay as they
    // are and only become solid.
    [Fact]
    public void FromFrame_PutsBlueFirstAndMakesEveryPixelSolid()
    {
        byte[] frame = [10, 20, 30, 128, 0, 0, 0, 0, 255, 254, 253, 255];

        Assert.Equal([30, 20, 10, 255, 0, 0, 0, 255, 253, 254, 255, 255], SolidBgra.FromFrame(frame));
    }
}
