using System.Reflection;
using Graylight.Application.Navigation;
using Graylight.Domain.Orientation;
using Graylight.Infrastructure.Decoding;
using Xunit;

namespace Graylight.ArchitectureTests;

// The direction of the dependencies between the layers: Domain depends on nothing, Application only on Domain,
// Infrastructure on Application and Domain. Desktop may reference everything and is the only assembly that touches
// Direct3D.
public sealed class AssemblyReferenceTests
{
    static readonly Assembly Domain = typeof(PixelOrientation).Assembly;
    static readonly Assembly Application = typeof(ImageNavigator).Assembly;
    static readonly Assembly Infrastructure = typeof(ImageDecoder).Assembly;

    static readonly Assembly Desktop = Assembly.Load("Graylight"); // Graylight.exe, whose types are internal.

    static string[] References(Assembly assembly)
        => assembly.GetReferencedAssemblies().Select(name => name.Name!).Order().ToArray();

    static string[] OurAssemblies(Assembly assembly)
        => References(assembly)
            .Where(name => name == "Graylight" || name.StartsWith("Graylight.", StringComparison.Ordinal))
            .ToArray();

    // The framework itself, less System.Drawing, which belongs to Windows.
    static bool IsTheFramework(string name)
        => name.StartsWith("System.", StringComparison.Ordinal) && !name.StartsWith("System.Drawing", StringComparison.Ordinal);

    [Fact]
    public void DomainReferencesNoOtherAssembly()
        => Assert.All(References(Domain), name => Assert.True(IsTheFramework(name), name));

    [Fact]
    public void ApplicationReferencesNoLayerButDomain()
        => Assert.All(References(Application),
                      name => Assert.True(name == "Graylight.Domain" || IsTheFramework(name), name));

    [Fact]
    public void InfrastructureReferencesOnlyApplicationAndDomain()
    {
        Assert.Equal(["Graylight.Application", "Graylight.Domain"], OurAssemblies(Infrastructure));
        Assert.DoesNotContain("Vortice.Direct3D12", References(Infrastructure));
    }

    // Direct3D is left out of the other layers by the tests above; this one proves they read real references.
    [Fact]
    public void DesktopReferencesDirect3DAndTheLayersBelow()
    {
        Assert.Contains("Vortice.Direct3D12", References(Desktop));
        Assert.Contains("Graylight.Infrastructure", OurAssemblies(Desktop));
        Assert.Contains("Graylight.Application", OurAssemblies(Desktop));
    }
}
