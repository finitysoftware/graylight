using Graylight.Infrastructure.Decoding;
using Graylight.Infrastructure.Shell;
using Xunit;

namespace Graylight.Infrastructure.UnitTests.Shell;

public sealed class FileAssociationsTests
{
    // HEIC, HEIF, AVIF and JPEG XL are registered even where their Windows extension is missing, so installing it later
    // needs no new registration.
    [Fact]
    public void Extensions_HoldEveryFormatGraylightOpens()
    {
        Assert.Superset(
            new HashSet<string>([".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".ico", ".webp", ".psd", ".psb",
                                 ".jxr", ".wdp", ".dds", ".jpe", ".jfif", ".mpo", ".dib", ".apng", ".tga",
                                 ".heic", ".heif", ".hif", ".avif", ".jxl",
                                 .. RawDecoder.Extensions]),
            new HashSet<string>(FileAssociations.Extensions));
    }

    // The installer writes the same registrations from its own copy of the list; this holds the two together.
    [Fact]
    public void Installer_RegistersEveryExtensionTheApplicationDoes()
    {
        string script = File.ReadAllText(InstallerScript());

        foreach (string extension in FileAssociations.Extensions)
        {
            Assert.Contains($"SupportedTypes\"; ValueType: string; ValueName: \"{extension}\";", script);
            Assert.Contains($"Capabilities\\FileAssociations\"; ValueType: string; ValueName: \"{extension}\";", script);
            Assert.Contains($"CleanExplorerCacheForExt('{extension}');", script);
        }
    }

    static string InstallerScript()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string script = Path.Combine(folder.FullName, "installer", "Graylight.iss");
            if (File.Exists(script)) return script;
        }
        throw new FileNotFoundException("installer/Graylight.iss was not found above the test's folder.");
    }
}
