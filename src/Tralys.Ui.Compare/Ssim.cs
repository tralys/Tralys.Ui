namespace Tralys.Ui.Compare;

/// <summary>Uniform-window structural similarity over a lightness plane.</summary>
internal static class Ssim
{
    public const int Window = 8;

    const double C1 = 0.01 * 0.01;
    const double C2 = 0.03 * 0.03;

    public static float[] Lightness(byte[] rgb, int count)
    {
        var plane = new float[count];
        for (var i = 0; i < count; i++)
            plane[i] = OkLab.At(rgb, i).L;
        return plane;
    }

    /// <summary>The similarity of one window, its corner at (x, y) in planes <paramref name="width"/> wide.</summary>
    public static double At(
        float[] a,
        float[] b,
        int width,
        int x,
        int y,
        int windowWidth,
        int windowHeight
    )
    {
        double sumA = 0,
            sumB = 0,
            sumAa = 0,
            sumBb = 0,
            sumAb = 0;
        for (var row = 0; row < windowHeight; row++)
        {
            var at = (y + row) * width + x;
            for (var column = 0; column < windowWidth; column++, at++)
            {
                double va = a[at],
                    vb = b[at];
                sumA += va;
                sumB += vb;
                sumAa += va * va;
                sumBb += vb * vb;
                sumAb += va * vb;
            }
        }

        var count = (double)(windowWidth * windowHeight);
        var (meanA, meanB) = (sumA / count, sumB / count);
        var varianceA = sumAa / count - meanA * meanA;
        var varianceB = sumBb / count - meanB * meanB;
        var covariance = sumAb / count - meanA * meanB;
        return (2 * meanA * meanB + C1)
            * (2 * covariance + C2)
            / ((meanA * meanA + meanB * meanB + C1) * (varianceA + varianceB + C2));
    }

    /// <summary>The mean similarity over a rectangle of two planes, stepping a window half its width at a time. A
    /// rectangle smaller than a window is one window.</summary>
    public static double Mean(float[] a, float[] b, int width, int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0)
            return 1;

        var (windowWidth, windowHeight) = (Math.Min(Window, w), Math.Min(Window, h));
        var stepX = Math.Max(1, windowWidth / 2);
        var stepY = Math.Max(1, windowHeight / 2);
        double sum = 0;
        var windows = 0;
        for (var top = y; ; top += stepY)
        {
            var row = Math.Min(top, y + h - windowHeight);
            for (var left = x; ; left += stepX)
            {
                var column = Math.Min(left, x + w - windowWidth);
                sum += At(a, b, width, column, row, windowWidth, windowHeight);
                windows++;
                if (column == x + w - windowWidth)
                    break;
            }
            if (row == y + h - windowHeight)
                break;
        }

        return sum / windows;
    }

    /// <summary>The closest <paramref name="plane"/> comes to itself moved one pixel, over a rectangle: how much a
    /// one-pixel shift of this content would cost, for a difference to be held against. A pixel a shift would read
    /// from or into <paramref name="masked"/> stays put, as masked pixels do in the planes it is held against.</summary>
    public static double OnePixelShift(
        float[] plane,
        bool[]? masked,
        int width,
        int height,
        int x,
        int y,
        int w,
        int h
    )
    {
        var best = double.MinValue;
        ReadOnlySpan<(int X, int Y)> shifts = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        foreach (var (dx, dy) in shifts)
        {
            var left = Math.Max(x, Math.Max(0, -dx));
            var top = Math.Max(y, Math.Max(0, -dy));
            var right = Math.Min(x + w, Math.Min(width, width - dx));
            var bottom = Math.Min(y + h, Math.Min(height, height - dy));
            if (right <= left || bottom <= top)
                continue;

            var (shiftedWidth, shiftedHeight) = (right - left, bottom - top);
            var moved = new float[shiftedWidth * shiftedHeight];
            var same = new float[moved.Length];
            for (var row = 0; row < shiftedHeight; row++)
            {
                for (var column = 0; column < shiftedWidth; column++)
                {
                    var at = (top + row) * width + left + column;
                    var from = at + dy * width + dx;
                    same[row * shiftedWidth + column] = plane[at];
                    moved[row * shiftedWidth + column] =
                        masked is not null && (masked[at] || masked[from])
                            ? plane[at]
                            : plane[from];
                }
            }
            best = Math.Max(
                best,
                Mean(same, moved, shiftedWidth, 0, 0, shiftedWidth, shiftedHeight)
            );
        }

        return best == double.MinValue ? 1 : best;
    }
}
