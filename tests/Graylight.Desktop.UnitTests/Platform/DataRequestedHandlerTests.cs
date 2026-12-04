using System.Runtime.InteropServices;
using Graylight.Desktop.Platform;
using Xunit;

namespace Graylight.Desktop.UnitTests.Platform;

// The handler is asked what the system asks of any object before it calls it. Its answer to a request is not
// called here: only the share window on the screen makes one.
public sealed class DataRequestedHandlerTests
{
    static readonly Guid Handler = new("EC6F9CC8-46D0-5E0E-B4D2-7D7773AE37A0");
    static readonly Guid AnotherHandler = new("EC6F9CC8-46D0-5E0E-B4D2-7D7773AE37A1");

    [Fact]
    public void TheHandler_AnswersToItsOwnInterfaceAndToNoOther()
    {
        var handler = new RuntimeObject(DataRequestedHandler.Pointer);

        foreach (Guid known in new[] { Handler, RuntimeObject.Unknown, RuntimeObject.Agile })
            Assert.Equal(DataRequestedHandler.Pointer, handler.As(known).Pointer);

        foreach (Guid unknown in new[] { AnotherHandler, RuntimeObject.Inspectable })
            Assert.Equal(RuntimeObject.NoInterface, Assert.Throws<COMException>(() => handler.As(unknown)).HResult);
    }

    // It lives as long as the program, whoever lets go of it.
    [Fact]
    public void TheHandler_CountsNoReferences()
    {
        Assert.Equal(1, Marshal.AddRef(DataRequestedHandler.Pointer));
        Assert.Equal(1, Marshal.Release(DataRequestedHandler.Pointer));
        Assert.Equal(1, Marshal.Release(DataRequestedHandler.Pointer));
    }
}
