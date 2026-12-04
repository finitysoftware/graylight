using Graylight.Infrastructure.Decoding;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Decoding;

public sealed class DecodedPixelsTests
{
    // The size comes from the file. A byte count that wrapped round would give the decoder less memory than it writes.
    [Fact]
    public void Provide_SizeWhoseBytesDoNotFitAnInt_Throws()
        => Assert.Throws<OverflowException>(() => new DecodedPixels().Provide(33_000, 33_000));
}
