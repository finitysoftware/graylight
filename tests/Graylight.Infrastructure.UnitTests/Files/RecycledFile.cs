using System.Security.Principal;

namespace Graylight.Infrastructure.UnitTests.Files;

// Looks into the Recycle Bin as it lies on disk: every drive keeps a folder per user, in which a deleted file's
// content lies under a name that starts with $R, and where it came from under the same name with $I.
static class RecycledFile
{
    // True when a file with this content lies in the bin of the drive the path is on. It is taken out of the bin
    // for good, so a test leaves the bin as it found it.
    public static bool TakeOut(string deletedPath, byte[] content)
    {
        string bin = Path.Combine(Path.GetPathRoot(deletedPath)!, "$Recycle.Bin", WindowsIdentity.GetCurrent().User!.Value);

        foreach (string file in Directory.EnumerateFiles(bin, "$R*" + Path.GetExtension(deletedPath)))
        {
            if (!File.ReadAllBytes(file).AsSpan().SequenceEqual(content)) continue;

            File.Delete(file);
            File.Delete(Path.Combine(bin, "$I" + Path.GetFileName(file)[2..]));
            return true;
        }
        return false;
    }
}
