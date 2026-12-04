namespace Graylight.Domain.Colour;

// Three by three matrices, row by row: what mixes the primaries of one colour space into those of another.
static class ColourMatrix
{
    public static double[][] Columns(double[][] vectors)
        => [[vectors[0][0], vectors[1][0], vectors[2][0]],
            [vectors[0][1], vectors[1][1], vectors[2][1]],
            [vectors[0][2], vectors[1][2], vectors[2][2]]];

    public static double[][] Multiply(double[][] left, double[][] right)
    {
        double[][] product = [new double[3], new double[3], new double[3]];
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
                product[row][column] = left[row][0] * right[0][column] + left[row][1] * right[1][column] + left[row][2] * right[2][column];
        }
        return product;
    }

    public static double[][] Inverse(double[][] m)
    {
        double a = m[0][0], b = m[0][1], c = m[0][2], d = m[1][0], e = m[1][1], f = m[1][2], g = m[2][0], h = m[2][1], i = m[2][2];
        double determinant = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);

        return
        [
            [(e * i - f * h) / determinant, (c * h - b * i) / determinant, (b * f - c * e) / determinant],
            [(f * g - d * i) / determinant, (a * i - c * g) / determinant, (c * d - a * f) / determinant],
            [(d * h - e * g) / determinant, (b * g - a * h) / determinant, (a * e - b * d) / determinant],
        ];
    }
}
