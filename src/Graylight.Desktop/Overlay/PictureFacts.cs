using System.Globalization;
using Graylight.Infrastructure.Decoding;

namespace Graylight.Desktop.Overlay;

// The info panel's rows: the details in plain words, each with its label. A row the file gives nothing for, or only
// a blank, is left out. Numbers and dates are written the same on every machine, as the rest of the viewer's English
// is.
static class PictureFacts
{
    static readonly string[] SizeUnits = ["bytes", "KB", "MB", "GB"];

    public static (string Label, string Value)[] About(string path, PictureDetails details)
    {
        List<(string, string)> rows = [];
        if (details.Size is { } size)
        {
            double megapixels = (double)size.Width * size.Height / 1_000_000;
            rows.Add(("Dimensions", $"{size.Width} × {size.Height} · {OnePlace(megapixels)} MP"));
        }

        string format = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        rows.Add(("Format", details.BitsPerChannel is { } bits ? $"{format} · {bits} bits per channel" : format));
        if (details.ColourProfile is { Length: > 0 } profile) rows.Add(("Colour profile", profile));
        rows.Add(("File size", FileSize(details.FileSize)));
        rows.Add(("Modified", Time(details.Modified)));
        return [.. rows];
    }

    public static (string Label, string Value)[] Camera(PictureDetails details)
    {
        List<(string, string)> rows = [];
        if (details.Camera is { Length: > 0 } camera) rows.Add(("Camera", camera));

        List<string> exposure = [];
        if (details.ExposureSeconds is { } seconds) exposure.Add(ExposureTime(seconds));
        if (details.FNumber is { } fNumber) exposure.Add($"f/{OnePlace(fNumber)}");
        if (details.Iso is { } iso) exposure.Add($"ISO {iso}");
        if (exposure.Count > 0) rows.Add(("Exposure", string.Join(" · ", exposure)));

        if (details.Taken is { } taken) rows.Add(("Taken", Time(taken)));
        return [.. rows];
    }

    // Up to half a second as the fraction a camera's dial shows.
    static string ExposureTime(double seconds)
        => seconds <= 0.5 ? $"1/{Math.Round(1 / seconds)} s" : $"{OnePlace(seconds)} s";

    // In 1024s, as Explorer counts.
    static string FileSize(long bytes)
    {
        double size = bytes;
        int unit = 0;
        while (size >= 1024)
        {
            size /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes} bytes" : $"{OnePlace(size)} {SizeUnits[unit]}";
    }

    static string OnePlace(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    static string Time(DateTime time) => time.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
}
