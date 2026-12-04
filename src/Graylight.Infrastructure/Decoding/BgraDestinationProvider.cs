namespace Graylight.Infrastructure.Decoding;

// Called once the image size is known; returns memory with room for pitch × height bytes. It is called again when a
// decoder fails after asking and the next one in line retries.
public delegate (IntPtr Destination, uint RowPitch) BgraDestinationProvider(int width, int height);

// Decodes at full size straight into the caller's memory, in practice a mapped GPU upload buffer.
delegate void FullDecode(string path, BgraDestinationProvider getDestination, out int width, out int height);

// A decoder polls `abandoned` and, once it returns true, stops with an OperationCanceledException.
delegate void AbandonableDecode(string path, BgraDestinationProvider getDestination, out int width, out int height,
                                Func<bool>? abandoned);
