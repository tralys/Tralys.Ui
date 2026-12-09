namespace Tralys.Ui.Compare;

/// <summary>What a run of text drew in its box: the background it sits on, the ink on it, and where the ink lies.</summary>
internal readonly record struct Ink(bool Present, Lab Background, Lab Colour, Box Bounds);

internal sealed record TextResult(
    double InkDeltaE,
    double BackgroundDeltaE,
    float BoundsDelta,
    double BlurSsim,
    double OnePixelShiftSsim,
    bool InkMissing,
    Lab InkA = default,
    Lab InkB = default,
    Lab BackgroundA = default,
    Lab BackgroundB = default
);

/// <summary>Scores one text element's pixels: its ink colour and bounds, and a blurred SSIM, so a rasteriser's hinting
/// counts for less than its shapes.</summary>
internal static class TextScore
{
    // Fractions of the strongest ink in the box: its core for colour, its faintest edge for bounds.
    const float CoreFraction = 0.8f;
    const float EdgeFraction = 0.25f;

    public static TextResult? Run(Frame a, Box boxA, Frame b, Box boxB)
    {
        var cutA = Clip(a, boxA);
        var cutB = Clip(b, boxB);
        var (width, height) = (Math.Min(cutA.W, cutB.W), Math.Min(cutA.H, cutB.H));
        if (width <= 0 || height <= 0)
            return null;

        var cropA = a.Cut(cutA.X, cutA.Y, width, height);
        var cropB = b.Cut(cutB.X, cutB.Y, width, height);
        if (cropA.Rgb.AsSpan().SequenceEqual(cropB.Rgb))
            return new TextResult(0, 0, 0, 1, 1, false);

        var (inkA, inkB) = (ReadInk(cropA), ReadInk(cropB));
        var (blurredA, blurredB) = (Blur(cropA), Blur(cropB));
        var ssim = Ssim.Mean(blurredA, blurredB, width, 0, 0, width, height);
        var shift = Ssim.OnePixelShift(blurredA, null, width, height, 0, 0, width, height);
        var both = inkA.Present && inkB.Present;
        return new TextResult(
            both ? inkA.Colour.DeltaE(inkB.Colour) : 0,
            inkA.Background.DeltaE(inkB.Background),
            both ? BoundsDelta(inkA.Bounds, inkB.Bounds) : 0,
            ssim,
            shift,
            inkA.Present != inkB.Present,
            inkA.Colour,
            inkB.Colour,
            inkA.Background,
            inkB.Background
        );
    }

    static (int X, int Y, int W, int H) Clip(Frame frame, Box box)
    {
        var left = Math.Clamp((int)MathF.Round(box.X), 0, frame.Width);
        var top = Math.Clamp((int)MathF.Round(box.Y), 0, frame.Height);
        var right = Math.Clamp((int)MathF.Round(box.Right), 0, frame.Width);
        var bottom = Math.Clamp((int)MathF.Round(box.Bottom), 0, frame.Height);
        return (left, top, right - left, bottom - top);
    }

    static float BoundsDelta(Box a, Box b) =>
        MathF.Max(
            MathF.Max(MathF.Abs(a.X - b.X), MathF.Abs(a.Y - b.Y)),
            MathF.Max(MathF.Abs(a.Right - b.Right), MathF.Abs(a.Bottom - b.Bottom))
        );

    public static Ink ReadInk(Frame crop)
    {
        var count = crop.Width * crop.Height;
        var background = Edge(crop);
        var distance = new float[count];
        float strongest = 0;
        for (var i = 0; i < count; i++)
        {
            distance[i] = OkLab.At(crop.Rgb, i).DeltaE(background);
            strongest = MathF.Max(strongest, distance[i]);
        }

        if (strongest <= 0)
            return new Ink(false, background, background, default);

        float sumL = 0,
            sumA = 0,
            sumB = 0;
        var core = 0;
        int minX = int.MaxValue,
            minY = int.MaxValue,
            maxX = -1,
            maxY = -1;
        for (var i = 0; i < count; i++)
        {
            if (distance[i] >= strongest * CoreFraction)
            {
                var lab = OkLab.At(crop.Rgb, i);
                sumL += lab.L;
                sumA += lab.A;
                sumB += lab.B;
                core++;
            }

            if (distance[i] < strongest * EdgeFraction)
                continue;
            var (x, y) = (i % crop.Width, i / crop.Width);
            (minX, minY) = (Math.Min(minX, x), Math.Min(minY, y));
            (maxX, maxY) = (Math.Max(maxX, x), Math.Max(maxY, y));
        }

        return new Ink(
            true,
            background,
            new Lab(sumL / core, sumA / core, sumB / core),
            new Box(minX, minY, maxX - minX + 1, maxY - minY + 1)
        );
    }

    // From the edge alone: inside, a glyph's solid ink can outnumber each shade of a gradient behind it.
    static Lab Edge(Frame crop)
    {
        var (width, height) = (crop.Width, crop.Height);
        var tally = new Dictionary<int, int>();
        for (var y = 0; y < height; y++)
        {
            var step = y == 0 || y == height - 1 ? 1 : Math.Max(1, width - 1);
            for (var x = 0; x < width; x += step)
            {
                var at = (y * width + x) * 3;
                var key = crop.Rgb[at] << 16 | crop.Rgb[at + 1] << 8 | crop.Rgb[at + 2];
                tally[key] = tally.GetValueOrDefault(key) + 1;
            }
        }

        var mode = tally.MaxBy(static pair => pair.Value).Key;
        return OkLab.From((byte)(mode >> 16), (byte)(mode >> 8), (byte)mode);
    }

    static float[] Blur(Frame crop)
    {
        ReadOnlySpan<float> kernel = [1f / 16, 4f / 16, 6f / 16, 4f / 16, 1f / 16];
        var (width, height) = (crop.Width, crop.Height);
        var plane = Ssim.Lightness(crop.Rgb, width * height);
        var across = new float[plane.Length];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            float sum = 0;
            for (var k = -2; k <= 2; k++)
                sum += plane[y * width + Math.Clamp(x + k, 0, width - 1)] * kernel[k + 2];
            across[y * width + x] = sum;
        }

        var blurred = new float[plane.Length];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            float sum = 0;
            for (var k = -2; k <= 2; k++)
                sum += across[Math.Clamp(y + k, 0, height - 1) * width + x] * kernel[k + 2];
            blurred[y * width + x] = sum;
        }

        return blurred;
    }
}
