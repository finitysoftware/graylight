using Graylight.Desktop.Loading;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Loading;

[Collection(GpuCollection.Name)]
[Trait("Category", "Gpu")]
public sealed class StagedDecoderTests(GpuFixture gpu) : IDisposable
{
    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    // A camera file without a preview, which has to be demosaiced.
    string Raw() => _images.WriteBytes("raw.dng", DngBuilder.Build(64, 48));

    // Given up is not the same as failed: a file that failed is shown with a notice saying so.
    [Fact]
    public void Decode_OfAFileGivenUpPartWay_SaysSoInsteadOfComingBackWithoutPixels()
    {
        var decoder = new StagedDecoder(gpu.Graphics);

        Assert.Throws<OperationCanceledException>(() => decoder.Decode(Raw(), abandoned: () => true));
    }

    [Fact]
    public void Decode_OfAFileThatIsStillWanted_ComesBackWithItsPixels()
    {
        var decoder = new StagedDecoder(gpu.Graphics);

        LoadedImage decoded = decoder.Decode(Raw(), abandoned: () => false);

        Assert.Equal((64, 48), (decoded.Width, decoded.Height));
        decoded.Staging!.Abandon();
    }
}
