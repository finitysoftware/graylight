using Xunit;

namespace Graylight.Desktop.UnitTests;

[CollectionDefinition(Name)]
public sealed class GpuCollection : ICollectionFixture<GpuFixture>
{
    public const string Name = "Gpu";
}
