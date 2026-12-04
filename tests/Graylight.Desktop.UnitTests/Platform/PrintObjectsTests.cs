using System.Runtime.InteropServices;
using Graylight.Desktop.Platform;
using Graylight.TestSupport;
using Xunit;

namespace Graylight.Desktop.UnitTests.Platform;

// The objects the print window calls are asked what the system asks of any object before it calls it. Their answers
// to the print window's requests are not called here: only the print window on the screen makes them.
public sealed class PrintObjectsTests : IDisposable
{
    static readonly Guid TaskRequested = new("8A8CB877-70C5-54CE-8B42-D790E2914859");
    static readonly Guid SourceRequested = new("6C109FA8-5CB6-4B3A-8663-F39CB02DC9B4");
    static readonly Guid DocumentSource = new("DEDC0C30-F1EB-47DF-AAE6-ED5427511F01");
    static readonly Guid PageSource = new("A96BB1DB-172E-4667-82B5-AD97A252318F");
    static readonly Guid PageCollection = new("0B31CC62-D7EC-4747-9D6E-F2537D870F2B");
    static readonly Guid Unheard = new("0B31CC62-D7EC-4747-9D6E-F2537D870F2C");

    readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    [Fact]
    public void TheHandlers_AnswerEachToItsOwnInterface()
    {
        Assert.Equal(PrintTaskHandler.TaskRequested, As(PrintTaskHandler.TaskRequested, TaskRequested));
        Assert.Equal(PrintTaskHandler.SourceRequested, As(PrintTaskHandler.SourceRequested, SourceRequested));
        Assert.Equal(RuntimeObject.NoInterface, Refusal(PrintTaskHandler.TaskRequested, SourceRequested));
        Assert.Equal(RuntimeObject.NoInterface, Refusal(PrintTaskHandler.SourceRequested, TaskRequested));
    }

    // Each of its three interfaces has methods of its own, so each is a pointer of its own; asked through any of them
    // for IUnknown, the document gives the same pointer: one object.
    [Fact]
    public void TheDocument_AnswersAsItsThreeInterfacesAndIsOneObject()
    {
        IntPtr[] faces = [.. new[] { DocumentSource, PageSource, PageCollection }
                                 .Select(face => As(PrintDocument.Pointer, face))];
        Assert.Equal(3, faces.Distinct().Count());

        foreach (IntPtr face in faces.Append(As(PrintDocument.Pointer, RuntimeObject.Inspectable)))
            Assert.Equal(PrintDocument.Pointer, As(face, RuntimeObject.Unknown));

        Assert.Equal(RuntimeObject.NoInterface, Refusal(PrintDocument.Pointer, Unheard));
    }

    // No window is given, and the print manager refuses that as a system without printing refuses every window.
    [Fact]
    public void PrintSheet_WhenTheSystemRefuses_DoesNothing()
    {
        string path = _images.WriteBytes("a picture.png", [1, 2, 3]);
        var sheet = new PrintSheet(IntPtr.Zero);

        sheet.Show(path);
        sheet.Show(path); // nor is the next press any different
    }

    static IntPtr As(IntPtr pointer, Guid interfaceId)
    {
        using RuntimeObject answer = new RuntimeObject(pointer).As(interfaceId);
        return answer.Pointer;
    }

    static int Refusal(IntPtr pointer, Guid interfaceId)
        => Assert.Throws<COMException>(() => new RuntimeObject(pointer).As(interfaceId)).HResult;
}
