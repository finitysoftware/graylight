using Graylight.Desktop.Platform;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Platform;

// The share window is the system's and comes up on the screen, so no test opens it. What a test can show is what
// happens when the system refuses.
public sealed class ShareSheetTests : IDisposable
{
    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    // No window is given, and the share manager refuses that as a system without sharing refuses every window.
    [Fact]
    public void Show_WhenTheSystemRefuses_DoesNothing()
    {
        string path = _images.WriteBytes("a picture.png", [1, 2, 3]);
        var sheet = new ShareSheet(IntPtr.Zero);

        sheet.Show(path);
        sheet.Show(path); // nor is the next press any different
    }
}
