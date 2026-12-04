namespace Graylight.Desktop.Thumbnails;

// A decoded thumbnail waiting to be uploaded; without pixels when the file did not decode.
sealed record DecodedThumbnail(string Path, byte[]? Pixels);
