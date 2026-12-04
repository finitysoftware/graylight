using System.Drawing;
using System.Drawing.Imaging;

namespace Graylight.TestSupport;

// Writes small real image files into a folder of its own and removes the folder afterwards.
public sealed class TestImages : IDisposable
{
    public string Directory { get; } = Path.Combine(
        Path.GetTempPath(), "GraylightTests_" + Guid.NewGuid().ToString("N"));

    public TestImages() => System.IO.Directory.CreateDirectory(Directory);

    public void Dispose()
    {
        try { System.IO.Directory.Delete(Directory, recursive: true); } catch { /* a leftover folder is harmless */ }
    }

    public string PathFor(string fileName) => Path.Combine(Directory, fileName);

    public string Save(string fileName, int width, int height,
                       Func<int, int, Color> pixel, ImageFormat format)
    {
        string path = PathFor(fileName);
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                bitmap.SetPixel(x, y, pixel(x, y));
        bitmap.Save(path, format);
        return path;
    }

    public string SaveSolid(string fileName, int width, int height, Color color, ImageFormat format)
    {
        string path = PathFor(fileName);
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap)) g.Clear(color);
        bitmap.Save(path, format);
        return path;
    }

    public string WriteBytes(string fileName, byte[] bytes)
    {
        string path = PathFor(fileName);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    // Tightly packed BGRA bytes of count identical pixels.
    public static byte[] Bgra(Color color, int count)
    {
        byte[] pixels = new byte[count * 4];
        for (int i = 0; i < count; i++)
        {
            pixels[i * 4] = color.B;
            pixels[i * 4 + 1] = color.G;
            pixels[i * 4 + 2] = color.R;
            pixels[i * 4 + 3] = color.A;
        }
        return pixels;
    }
}
