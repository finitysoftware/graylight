using Graylight.Application.Navigation;
using Graylight.Infrastructure.Files;
using Graylight.Infrastructure.Shell;
using static Graylight.Desktop.Platform.NativeMethods;

namespace Graylight.Desktop;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (HasFlag(args, "--register"))
            {
                FileAssociations.Register();
                MessageBox(IntPtr.Zero,
                    "Graylight is now registered for image files.\n\n" +
                    "To make it the default viewer: right-click an image → " +
                    "Open with → Choose another app → Graylight → \"Always\".",
                    "Graylight", MB_OK | MB_ICONINFORMATION);
                return 0;
            }

            if (HasFlag(args, "--unregister"))
            {
                FileAssociations.Unregister();
                MessageBox(IntPtr.Zero,
                    "Graylight file associations removed.",
                    "Graylight", MB_OK | MB_ICONINFORMATION);
                return 0;
            }

            using var viewer = new Viewer(args.FirstOrDefault(File.Exists), new ImageNavigator(new ImageFolder()));
            viewer.Run();
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox(IntPtr.Zero, ex.ToString(),
                "Graylight — Fatal Error", MB_OK | MB_ICONERROR);
            return 1;
        }
    }

    static bool HasFlag(string[] args, string flag)
        => args.Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));
}
