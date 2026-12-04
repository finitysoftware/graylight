namespace Graylight.Infrastructure.Decoding;

// Runs per-row work on a picture, such as colour conversion or rotation, in parallel bands of rows on the thread pool.
static class RowBands
{
    const int Rows = 128;

    // `work` receives a band's first row and its row count.
    public static void Run(int height, Action<int, int> work)
        => Parallel.For(0, (height + Rows - 1) / Rows, band =>
        {
            int firstRow = band * Rows;
            work(firstRow, Math.Min(Rows, height - firstRow));
        });
}
