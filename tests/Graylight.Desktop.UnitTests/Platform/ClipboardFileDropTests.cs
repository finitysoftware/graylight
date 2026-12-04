using System.Text;
using Graylight.Desktop.Platform;
using Xunit;

namespace Graylight.Desktop.UnitTests.Platform;

// What Explorer reads from a copied file: a DROPFILES header, then the path in UTF-16 and the two terminators that end
// the list.
public sealed class ClipboardFileDropTests
{
    [Fact]
    public void For_HoldsOnlyThePath_InTheLayoutExplorerReads()
    {
        const string path = @"C:\Slike\a picture č.png";

        byte[] drop = GlobalMemoryReader.ReadAndFree(ClipboardFileDrop.For(path));

        Assert.Equal(20, BitConverter.ToInt32(drop, 0));  // where the list begins
        Assert.Equal(1, BitConverter.ToInt32(drop, 16));  // the list is UTF-16
        Assert.Equal(path + "\0\0", Encoding.Unicode.GetString(drop, 20, (path.Length + 2) * 2));
    }
}
