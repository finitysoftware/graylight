using System.Runtime.InteropServices;
using Microsoft.Win32;
using Graylight.Infrastructure.Decoding;

namespace Graylight.Infrastructure.Shell;

// Registers Graylight under HKCU, which needs no administrator rights, as an application that opens images. Windows
// does not let an application make itself the default, so the user picks it once under Settings → Default apps.
// The registration stores the executable's path and must be repeated when the application moves.
public static partial class FileAssociations
{
    const string ProgId = "Graylight.Image";
    const string AppName = "Graylight";
    const string CapabilitiesKeyPath = @"Software\Graylight\Capabilities";

    internal static IReadOnlyList<string> Extensions { get; } = // The installer keeps a copy of this list.
    [
        .. ImageDecoder.BuiltInExtensions, .. WebpDecoder.Extensions, .. RawDecoder.Extensions,
        .. ImageDecoder.HeifExtensions, ImageDecoder.AvifExtension, ImageDecoder.JpegXlExtension,
    ];

    // The ProgId says how Graylight opens a file; listing it under an extension's OpenWithProgids puts Graylight in
    // that "Open with" menu; the Capabilities key, listed under RegisteredApplications, puts it in Default apps.
    public static void Register()
    {
        string exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine the executable path.");

        using (var progIdKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId))
        {
            progIdKey.SetValue(null, "Graylight Image");
            using (var iconKey = progIdKey.CreateSubKey("DefaultIcon"))
                iconKey.SetValue(null, $"\"{exePath}\",0");
            using (var cmdKey = progIdKey.CreateSubKey(@"shell\open\command"))
                cmdKey.SetValue(null, $"\"{exePath}\" \"%1\"");
        }

        foreach (string ext in Extensions)
        {
            using var extKey = Registry.CurrentUser.CreateSubKey(
                $@"Software\Classes\{ext}\OpenWithProgids");
            extKey.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
        }

        using (var capKey = Registry.CurrentUser.CreateSubKey(CapabilitiesKeyPath))
        {
            capKey.SetValue("ApplicationName", AppName);
            capKey.SetValue("ApplicationDescription", "Fast GPU-accelerated image viewer");
            using var assocKey = capKey.CreateSubKey("FileAssociations");
            foreach (string ext in Extensions)
                assocKey.SetValue(ext, ProgId);
        }

        using (var regApps = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
            regApps.SetValue(AppName, CapabilitiesKeyPath);

        NotifyShell();
    }

    public static void Unregister()
    {
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + ProgId, throwOnMissingSubKey: false);

        foreach (string ext in Extensions)
        {
            using var extKey = Registry.CurrentUser.OpenSubKey(
                $@"Software\Classes\{ext}\OpenWithProgids", writable: true);
            extKey?.DeleteValue(ProgId, throwOnMissingValue: false);
        }

        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Graylight", throwOnMissingSubKey: false);

        using (var regApps = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", writable: true))
            regApps?.DeleteValue(AppName, throwOnMissingValue: false);

        NotifyShell();
    }

    // Without it Explorer keeps showing its old menus for a while.
    static void NotifyShell()
        => SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);

    const int SHCNE_ASSOCCHANGED = 0x08000000;
    const int SHCNF_IDLIST = 0x0000;

    [LibraryImport("shell32")]
    private static partial void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);
}
