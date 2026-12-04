using Graylight.Desktop.Loading;
using Xunit;

namespace Graylight.Desktop.UnitTests.Loading;

[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class ImageLoaderTests(GpuFixture gpu)
{
    // LibRaw may ask again after it was told to stop, from another of its threads, when the first answer has already
    // ended the flight. An exception there would escape through native code and end the process.
    [Fact]
    public void GiveUp_AskedAboutAFlightThatHasAlreadyEnded_SaysYes()
    {
        using var loader = new ImageLoader(gpu.Graphics);

        Assert.True(loader.GiveUp(@"C:\Pictures\given-up.dng"));
    }
}
