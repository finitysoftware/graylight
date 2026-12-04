using System.Diagnostics;

namespace Graylight.Desktop.Platform;

// A web page, opened in the user's browser through the shell. Starting the browser can take a moment, so it runs on
// the thread pool while the viewer keeps drawing; a failure, as with no browser set, stays in the task and does not
// end the program.
static class WebPage
{
    public static void Open(string address)
        => Task.Run(() => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose());
}
