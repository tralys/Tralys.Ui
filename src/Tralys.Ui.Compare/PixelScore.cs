namespace Tralys.Ui.Compare;

/// <summary>A run of pixels that differ past tolerance, in A's pixels.</summary>
internal sealed record PixelCluster(
    Box Bounds,
    int Area,
    double MaxDeltaE,
    double MeanDeltaE,
    double Ssim,
    double OnePixelShiftSsim,
    bool EdgesOnly,
    bool BelowDriverNoise,
    bool FaintOnEdges
)
{
    /// <summary>Whether two rasterisers drawing the same thing would differ like this.</summary>
    public bool AaOnly => EdgesOnly || BelowDriverNoise || FaintOnEdges;
}

internal sealed class PixelResult
{
    public int Width { get; init; }
    public int Height { get; init; }
    public required float[] DeltaE { get; init; }
    public required bool[] Masked { get; init; }
    public double WorstDeltaE { get; init; }
    public double WorstSsim { get; init; } = 1;
    public bool AnyDifference { get; init; }
    public IReadOnlyList<PixelCluster> Clusters { get; init; } = [];

    /// <summary>Per pixel of A, one past the index of the cluster it was flagged in, or 0.</summary>
    public int[]? ClusterOf { get; init; }

    /// <summary>Where both frames have pixels, in A's pixels: nothing outside it was compared.</summary>
    public Box Compared { get; init; }

    /// <summary>B's frame, in A's pixels.</summary>
    public Box FrameB { get; init; }

    /// <summary>Whether a box of A's pixels holds any pixel of a cluster that is more than anti-aliasing, or reaches
    /// pixels only one frame has or holds no pixel both have, where the pixels say nothing either way.</summary>
    public bool ShowsIn(Box box)
    {
        if (ReachesUncompared(box))
            return true;
        if (ClusterOf is not { } of)
            return false;
        var (left, top) = (Math.Max(0, (int)box.X), Math.Max(0, (int)box.Y));
        var right = Math.Min(Width, (int)MathF.Ceiling(box.Right));
        var bottom = Math.Min(Height, (int)MathF.Ceiling(box.Bottom));
        for (var y = top; y < bottom; y++)
        for (var x = left; x < right; x++)
            if (of[y * Width + x] is > 0 and var index && !Clusters[index - 1].AaOnly)
                return true;
        return false;
    }

    /// <summary>Whether a box of A's pixels reaches pixels only one frame has, or holds no pixel both have.</summary>
    public bool ReachesUncompared(Box box) =>
        !box.Intersects(Compared)
        || Beyond(box, new Box(0, 0, Width, Height))
        || Beyond(box, FrameB);

    bool Beyond(Box box, Box frame)
    {
        var (left, top) = (MathF.Max(box.X, frame.X), MathF.Max(box.Y, frame.Y));
        var (right, bottom) = (
            MathF.Min(box.Right, frame.Right),
            MathF.Min(box.Bottom, frame.Bottom)
        );
        return right > left
            && bottom > top
            && !Compared.Contains(new Box(left, top, right - left, bottom - top));
    }
}

/// <summary>Scores everything but text between two frames: text is masked out, and what is left is held to OKLab
/// distance and windowed SSIM.</summary>
internal static class PixelScore
{
    public const int MaskMargin = 2;

    const int CellSize = 4;

    /// <param name="a">The first frame.</param>
    /// <param name="b">The second frame.</param>
    /// <param name="alignX">Added to a pixel of A to find its pixel in B.</param>
    /// <param name="alignY">Added to a pixel of A to find its pixel in B.</param>
    /// <param name="text">Boxes of text in A's pixels, masked with a margin.</param>
    /// <param name="tolerances">What passes.</param>
    public static PixelResult Run(
        Frame a,
        Frame b,
        int alignX,
        int alignY,
        IReadOnlyList<Box> text,
        Tolerances tolerances
    )
    {
        var (left, top) = (Math.Max(0, -alignX), Math.Max(0, -alignY));
        var width = Math.Max(0, Math.Min(a.Width, b.Width - alignX) - left);
        var height = Math.Max(0, Math.Min(a.Height, b.Height - alignY) - top);
        var compared = new Box(left, top, width, height);
        var frameB = new Box(-alignX, -alignY, b.Width, b.Height);

        var delta = new float[a.Width * a.Height];
        var masked = new bool[delta.Length];
        foreach (var box in text)
            Paint(masked, a.Width, a.Height, box);

        var (rgbA, rgbB) = (a.Rgb, b.Rgb);
        var anyUnmasked = false;
        double worst = 0;
        for (var y = top; y < top + height; y++)
        {
            for (var x = left; x < left + width; x++)
            {
                var pa = (y * a.Width + x) * 3;
                var pb = ((y + alignY) * b.Width + x + alignX) * 3;
                if (
                    rgbA[pa] == rgbB[pb]
                    && rgbA[pa + 1] == rgbB[pb + 1]
                    && rgbA[pa + 2] == rgbB[pb + 2]
                )
                    continue;

                var d = OkLab
                    .From(rgbA[pa], rgbA[pa + 1], rgbA[pa + 2])
                    .DeltaE(OkLab.From(rgbB[pb], rgbB[pb + 1], rgbB[pb + 2]));
                delta[y * a.Width + x] = d;
                if (!masked[y * a.Width + x])
                {
                    anyUnmasked = true;
                    worst = Math.Max(worst, d);
                }
            }
        }

        if (!anyUnmasked)
            return new PixelResult
            {
                Width = a.Width,
                Height = a.Height,
                DeltaE = delta,
                Masked = masked,
                AnyDifference = delta.Any(static d => d > 0),
                Compared = compared,
                FrameB = frameB,
            };

        var (planeA, planeB) = Planes(a, b, alignX, alignY, masked);
        var flagged = new bool[delta.Length];
        for (var i = 0; i < delta.Length; i++)
            flagged[i] = !masked[i] && delta[i] > tolerances.DeltaE;

        var worstSsim = FlagLowSsim(
            planeA,
            planeB,
            delta,
            masked,
            flagged,
            a.Width,
            left,
            top,
            width,
            height,
            tolerances
        );

        var clusterOf = new int[delta.Length];
        var clusters = Cluster(
            clusterOf,
            flagged,
            masked,
            delta,
            a,
            b,
            alignX,
            alignY,
            planeA,
            planeB,
            tolerances
        );
        return new PixelResult
        {
            Width = a.Width,
            Height = a.Height,
            DeltaE = delta,
            Masked = masked,
            WorstDeltaE = worst,
            WorstSsim = worstSsim,
            AnyDifference = true,
            Clusters = clusters,
            ClusterOf = clusterOf,
            Compared = compared,
            FrameB = frameB,
        };
    }

    static void Paint(bool[] masked, int width, int height, Box box)
    {
        var left = Math.Max(0, (int)MathF.Floor(box.X) - MaskMargin);
        var top = Math.Max(0, (int)MathF.Floor(box.Y) - MaskMargin);
        var right = Math.Min(width, (int)MathF.Ceiling(box.Right) + MaskMargin);
        var bottom = Math.Min(height, (int)MathF.Ceiling(box.Bottom) + MaskMargin);
        if (right <= left)
            return;

        for (var y = top; y < bottom; y++)
            Array.Fill(masked, true, y * width + left, right - left);
    }

    // Masked pixels read as A's in both, so a window only ever sees non-text pixels differ.
    static (float[] A, float[] B) Planes(Frame a, Frame b, int alignX, int alignY, bool[] masked)
    {
        var planeA = Ssim.Lightness(a.Rgb, a.Width * a.Height);
        var planeB = (float[])planeA.Clone();
        for (var y = 0; y < a.Height; y++)
        {
            var by = y + alignY;
            if (by < 0 || by >= b.Height)
                continue;
            for (var x = 0; x < a.Width; x++)
            {
                var bx = x + alignX;
                if (bx < 0 || bx >= b.Width || masked[y * a.Width + x])
                    continue;
                planeB[y * a.Width + x] = OkLab.At(b.Rgb, by * b.Width + bx).L;
            }
        }
        return (planeA, planeB);
    }

    // Lightness structure can change below the colour tolerance, so a window under the floor flags what differs in it.
    static double FlagLowSsim(
        float[] planeA,
        float[] planeB,
        float[] delta,
        bool[] masked,
        bool[] flagged,
        int stride,
        int left,
        int top,
        int width,
        int height,
        Tolerances tolerances
    )
    {
        double worst = 1;
        var (windowWidth, windowHeight) = (
            Math.Min(Ssim.Window, width),
            Math.Min(Ssim.Window, height)
        );
        var (lastX, lastY) = (left + width - windowWidth, top + height - windowHeight);
        for (var down = top; down < lastY + 2; down += 2)
        {
            var y = Math.Min(down, lastY);
            for (var across = left; across < lastX + 2; across += 2)
            {
                var x = Math.Min(across, lastX);
                var differs = false;
                for (var row = 0; row < windowHeight && !differs; row++)
                {
                    var at = (y + row) * stride + x;
                    for (var column = 0; column < windowWidth && !differs; column++, at++)
                        differs = delta[at] > 0 && !masked[at];
                }
                if (!differs)
                    continue;

                var score = Ssim.At(planeA, planeB, stride, x, y, windowWidth, windowHeight);
                worst = Math.Min(worst, score);
                if (score >= tolerances.Ssim)
                    continue;

                for (var row = 0; row < windowHeight; row++)
                {
                    var at = (y + row) * stride + x;
                    for (var column = 0; column < windowWidth; column++, at++)
                        if (delta[at] > 0 && !masked[at])
                            flagged[at] = true;
                }
            }
        }
        return worst;
    }

    static List<PixelCluster> Cluster(
        int[] clusterOf,
        bool[] flagged,
        bool[] masked,
        float[] delta,
        Frame a,
        Frame b,
        int alignX,
        int alignY,
        float[] planeA,
        float[] planeB,
        Tolerances tolerances
    )
    {
        var (width, height) = (a.Width, a.Height);
        var (columns, rows) = (
            (width + CellSize - 1) / CellSize,
            (height + CellSize - 1) / CellSize
        );
        var cells = new bool[columns * rows];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            if (flagged[y * width + x])
                cells[y / CellSize * columns + x / CellSize] = true;

        var clusters = new List<PixelCluster>();
        var seen = new bool[cells.Length];
        var queue = new Queue<int>();
        var members = new List<int>();
        for (var start = 0; start < cells.Length; start++)
        {
            if (!cells[start] || seen[start])
                continue;

            seen[start] = true;
            queue.Enqueue(start);
            members.Clear();
            while (queue.TryDequeue(out var cell))
            {
                members.Add(cell);
                var (cx, cy) = (cell % columns, cell / columns);
                for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    var (nx, ny) = (cx + dx, cy + dy);
                    if (nx < 0 || ny < 0 || nx >= columns || ny >= rows)
                        continue;
                    var next = ny * columns + nx;
                    if (cells[next] && !seen[next])
                    {
                        seen[next] = true;
                        queue.Enqueue(next);
                    }
                }
            }

            foreach (var cell in members)
            {
                var (cx, cy) = (cell % columns * CellSize, cell / columns * CellSize);
                for (var y = cy; y < Math.Min(cy + CellSize, height); y++)
                for (var x = cx; x < Math.Min(cx + CellSize, width); x++)
                    if (flagged[y * width + x])
                        clusterOf[y * width + x] = clusters.Count + 1;
            }
            clusters.Add(
                Measure(
                    members,
                    columns,
                    flagged,
                    masked,
                    delta,
                    a,
                    b,
                    alignX,
                    alignY,
                    planeA,
                    planeB,
                    tolerances
                )
            );
        }

        return clusters;
    }

    static PixelCluster Measure(
        List<int> cells,
        int columns,
        bool[] flagged,
        bool[] masked,
        float[] delta,
        Frame a,
        Frame b,
        int alignX,
        int alignY,
        float[] planeA,
        float[] planeB,
        Tolerances tolerances
    )
    {
        var (width, height) = (a.Width, a.Height);
        int minX = int.MaxValue,
            minY = int.MaxValue,
            maxX = -1,
            maxY = -1,
            area = 0;
        double sum = 0,
            worst = 0;
        var explained = true;
        var filled = false;
        var onEdges = 0;
        foreach (var cell in cells)
        {
            var (cx, cy) = (cell % columns * CellSize, cell / columns * CellSize);
            for (var y = cy; y < Math.Min(cy + CellSize, height); y++)
            for (var x = cx; x < Math.Min(cx + CellSize, width); x++)
            {
                if (!flagged[y * width + x])
                    continue;
                area++;
                if (OnEdge(a, x, y))
                    onEdges++;
                sum += delta[y * width + x];
                worst = Math.Max(worst, delta[y * width + x]);
                (minX, minY) = (Math.Min(minX, x), Math.Min(minY, y));
                (maxX, maxY) = (Math.Max(maxX, x), Math.Max(maxY, y));
                explained =
                    explained
                    && ExplainedByNeighbours(a, x, y, b, x + alignX, y + alignY, tolerances.DeltaE)
                    && ExplainedByNeighbours(b, x + alignX, y + alignY, a, x, y, tolerances.DeltaE);
                filled = filled || FillsBlock(flagged, width, height, x, y);
            }
        }

        var pad = Ssim.Window / 2;
        var (left, top) = (Math.Max(0, minX - pad), Math.Max(0, minY - pad));
        var right = Math.Min(width, maxX + pad + 1);
        var bottom = Math.Min(height, maxY + pad + 1);
        var ssim = Ssim.Mean(planeA, planeB, width, left, top, right - left, bottom - top);
        var shift = Ssim.OnePixelShift(
            planeA,
            masked,
            width,
            height,
            left,
            top,
            right - left,
            bottom - top
        );
        var mean = area == 0 ? 0 : sum / area;
        return new PixelCluster(
            new Box(minX, minY, maxX - minX + 1, maxY - minY + 1),
            area,
            worst,
            mean,
            ssim,
            shift,
            explained && !filled && ssim > shift,
            worst <= tolerances.DriverDeltaE && ssim >= tolerances.DriverSsim,
            mean < Tolerances.JustNoticeableDeltaE && onEdges * 2 > area
        );
    }

    static bool OnEdge(Frame frame, int x, int y)
    {
        var centre = OkLab.At(frame.Rgb, y * frame.Width + x);
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
        {
            var (nx, ny) = (x + dx, y + dy);
            if (nx < 0 || ny < 0 || nx >= frame.Width || ny >= frame.Height)
                continue;
            if (
                centre.DeltaE(OkLab.At(frame.Rgb, ny * frame.Width + nx))
                > Tolerances.JustNoticeableDeltaE
            )
                return true;
        }
        return false;
    }

    // An anti-aliased edge is a band a pixel or two wide; a solid block of changed pixels is a change of fill.
    static bool FillsBlock(bool[] flagged, int width, int height, int x, int y)
    {
        if (x + 2 >= width || y + 2 >= height)
            return false;
        for (var dy = 0; dy < 3; dy++)
        for (var dx = 0; dx < 3; dx++)
            if (!flagged[(y + dy) * width + x + dx])
                return false;
        return true;
    }

    // A pixel only coverage moved stays inside the colours around it in the other frame; a tint leaves them.
    static bool ExplainedByNeighbours(
        Frame frame,
        int x,
        int y,
        Frame other,
        int otherX,
        int otherY,
        double margin
    )
    {
        if (otherX < 0 || otherY < 0 || otherX >= other.Width || otherY >= other.Height)
            return false;

        var value = OkLab.At(frame.Rgb, y * frame.Width + x);
        float minL = float.MaxValue,
            minA = float.MaxValue,
            minB = float.MaxValue,
            maxL = float.MinValue,
            maxA = float.MinValue,
            maxB = float.MinValue;
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
        {
            var (nx, ny) = (otherX + dx, otherY + dy);
            if (nx < 0 || ny < 0 || nx >= other.Width || ny >= other.Height)
                continue;
            var around = OkLab.At(other.Rgb, ny * other.Width + nx);
            (minL, maxL) = (Math.Min(minL, around.L), Math.Max(maxL, around.L));
            (minA, maxA) = (Math.Min(minA, around.A), Math.Max(maxA, around.A));
            (minB, maxB) = (Math.Min(minB, around.B), Math.Max(maxB, around.B));
        }

        var slack = (float)margin + 1e-4f;
        return value.L >= minL - slack
            && value.L <= maxL + slack
            && value.A >= minA - slack
            && value.A <= maxA + slack
            && value.B >= minB - slack
            && value.B <= maxB + slack;
    }
}
