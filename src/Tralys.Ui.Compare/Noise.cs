using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Tralys.Ui.Compare;

/// <summary>Measures what repeat captures of one stack differ by, for the tolerances to be taken from.</summary>
internal static class NoiseCommand
{
    sealed class Tally
    {
        public int Comparisons,
            ImageBytesEqual,
            PixelsEqual,
            LayoutBytesEqual;
        public MeasuredNoise Worst = MeasuredNoise.None;
        public readonly List<string> Differing = [];
    }

    public static int Run(
        string output,
        string? writeNoise,
        string scope,
        string? gpu,
        string? capture,
        List<(string Label, string Dir)> runs
    )
    {
        if (runs.Count < 2)
        {
            Console.Error.WriteLine("noise needs at least two capture directories");
            return 2;
        }

        var tally = new Tally();
        var routes = 0;
        var first = Index(runs[0].Dir);
        foreach (var (route, stem) in first.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            var stems = new List<string> { stem };
            foreach (var (_, dir) in runs.Skip(1))
            {
                var other = Path.Combine(dir, route);
                if (File.Exists(other + Captures.LayoutExtension))
                    stems.Add(other);
            }

            routes++;
            for (var i = 0; i < stems.Count; i++)
            for (var j = i + 1; j < stems.Count; j++)
                Measure(route, stems[i], stems[j], tally);
        }

        if (tally.Comparisons == 0)
        {
            Console.Error.WriteLine("no route is in two of these captures");
            return 2;
        }

        var worst = tally.Worst;
        var measure = new JsonObject
        {
            ["capture"] = capture,
            ["gpu"] = gpu,
            ["date"] = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["runs"] = new JsonArray([.. runs.Select(static run => (JsonNode?)run.Label)]),
            ["routes"] = routes,
            ["comparisons"] = tally.Comparisons,
            ["imageBytesEqual"] = tally.ImageBytesEqual,
            ["pixelsEqual"] = tally.PixelsEqual,
            ["layoutBytesEqual"] = tally.LayoutBytesEqual,
            ["worst"] = ToJson(worst),
        };
        var report = measure.DeepClone().AsObject();
        report["differing"] = new JsonArray([.. tally.Differing.Select(static d => (JsonNode?)d)]);
        if (Path.GetDirectoryName(Path.GetFullPath(output)) is { } folder)
            Directory.CreateDirectory(folder);
        File.WriteAllText(output, report.ToJsonString(Indented) + "\n");
        if (writeNoise is not null)
            Merge(writeNoise, scope, measure, worst);

        var tolerances = Tolerances.From(worst, MeasuredNoise.None);
        Console.WriteLine(
            $"{routes} routes, {tally.Comparisons} comparisons across {runs.Count} captures"
        );
        Console.WriteLine(
            $"image bytes equal {tally.ImageBytesEqual}, pixels equal {tally.PixelsEqual}, layout bytes equal {tally.LayoutBytesEqual}"
        );
        Console.WriteLine(
            $"worst: non-text ΔE {Format.Score(worst.DeltaE)}, window SSIM {Format.Score(worst.Ssim)}, ink ΔE {Format.Score(worst.InkDeltaE)}, blurred text SSIM {Format.Score(worst.BlurSsim)}, consume cells {worst.ConsumeCells}, layout units {Format.Score(worst.LayoutUnits)}"
        );
        Console.WriteLine(
            $"twice that: ΔE {Format.Score(tolerances.DeltaE)}, SSIM {Format.Score(tolerances.Ssim)}, ink ΔE {Format.Score(tolerances.InkDeltaE)}, blurred SSIM {Format.Score(tolerances.BlurSsim)}"
        );
        Console.WriteLine(output);
        return 0;
    }

    static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    // Each measure stays on record, and the scope's worst is the worst of them all.
    static void Merge(string file, string scope, JsonObject measure, MeasuredNoise worst)
    {
        var root = File.Exists(file)
            ? (
                JsonNode.Parse(File.ReadAllText(file))
                ?? throw new JsonException($"{file} holds no noise record.")
            ).AsObject()
            : [];
        var entry = root[scope]?.AsObject();
        var measures = entry?["measures"]?.AsArray() ?? [];
        if (entry?["worst"] is { } earlier)
            worst = worst.Worst(FromJson(earlier));
        measures.Add(measure);
        root[scope] = new JsonObject
        {
            ["worst"] = ToJson(worst),
            ["measures"] = measures.DeepClone(),
        };
        File.WriteAllText(file, root.ToJsonString(Indented) + "\n");
    }

    static JsonObject ToJson(MeasuredNoise noise) =>
        new()
        {
            ["deltaE"] = noise.DeltaE,
            ["ssim"] = noise.Ssim,
            ["inkDeltaE"] = noise.InkDeltaE,
            ["blurSsim"] = noise.BlurSsim,
            ["consumeCells"] = noise.ConsumeCells,
            ["layoutUnits"] = noise.LayoutUnits,
        };

    static MeasuredNoise FromJson(JsonNode node) =>
        new(
            Field<double>(node, "deltaE"),
            Field<double>(node, "ssim"),
            Field<double>(node, "inkDeltaE"),
            Field<double>(node, "blurSsim"),
            Field<int>(node, "consumeCells"),
            Field<double>(node, "layoutUnits")
        );

    static T Field<T>(JsonNode node, string name) =>
        (node[name] ?? throw new JsonException($"A noise record lacks '{name}'.")).GetValue<T>();

    static Dictionary<string, string> Index(string dir)
    {
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (
            var file in Directory.EnumerateFiles(
                dir,
                "*" + Captures.LayoutExtension,
                SearchOption.AllDirectories
            )
        )
        {
            var stem = file[..^Captures.LayoutExtension.Length];
            index[Path.GetRelativePath(dir, stem)] = stem;
        }
        return index;
    }

    static void Measure(string route, string stemA, string stemB, Tally tally)
    {
        tally.Comparisons++;
        var (layoutA, layoutB) = (
            File.ReadAllBytes(stemA + Captures.LayoutExtension),
            File.ReadAllBytes(stemB + Captures.LayoutExtension)
        );
        var layoutsEqual = layoutA.AsSpan().SequenceEqual(layoutB);
        if (layoutsEqual)
            tally.LayoutBytesEqual++;

        var (a, b) = (
            LayoutFile.Read(stemA + Captures.LayoutExtension),
            LayoutFile.Read(stemB + Captures.LayoutExtension)
        );
        var noise = layoutsEqual
            ? MeasuredNoise.None
            : MeasuredNoise.None with
            {
                LayoutUnits = WorstBox(a, b),
                ConsumeCells = ConsumeDifference(a, b),
            };

        var (imageA, imageB) = (Captures.Image(stemA), Captures.Image(stemB));
        var pixelsEqual = true;
        var imagesEqual = true;
        if (imageA is not null && imageB is not null)
        {
            var (bytesA, bytesB) = (File.ReadAllBytes(imageA), File.ReadAllBytes(imageB));
            imagesEqual = bytesA.AsSpan().SequenceEqual(bytesB);
            if (!imagesEqual)
            {
                var (frameA, frameB) = (Frame.Load(imageA), Frame.Load(imageB));
                pixelsEqual =
                    frameA.Width == frameB.Width
                    && frameA.Height == frameB.Height
                    && frameA.Rgb.AsSpan().SequenceEqual(frameB.Rgb);
                if (!pixelsEqual)
                    noise = noise.Worst(PixelNoise(a, frameA, b, frameB));
            }
        }

        if (imagesEqual)
            tally.ImageBytesEqual++;
        if (pixelsEqual)
            tally.PixelsEqual++;
        if (!imagesEqual || !layoutsEqual)
            tally.Differing.Add(
                $"{route}: {stemA} {stemB}: {(imagesEqual ? "image bytes equal" : pixelsEqual ? "pixels equal" : $"ΔE {Format.Score(noise.DeltaE)}, SSIM {Format.Score(noise.Ssim)}, ink ΔE {Format.Score(noise.InkDeltaE)}, blurred SSIM {Format.Score(noise.BlurSsim)}")}{(layoutsEqual ? "" : $", drawn layout {Format.Score(noise.LayoutUnits)}")}"
            );
        tally.Worst = tally.Worst.Worst(noise);
    }

    static MeasuredNoise PixelNoise(CaptureLayout a, Frame rawA, CaptureLayout b, Frame rawB)
    {
        var (placedA, placedB) = (PlacedFrame.Place(rawA, a), PlacedFrame.Place(rawB, b));
        var text = a.Root.Drawn().Where(static n => n.IsText).ToList();
        List<Box> boxes = [.. text.Select(node => placedA.ToPixels(node.Visible))];
        var pixels = PixelScore.Run(placedA.Frame, placedB.Frame, 0, 0, boxes, Tolerances.Zero);
        double ink = 0,
            blur = 1;
        var inB = b.Root.Self().ToDictionary(static n => n.Path);
        foreach (var node in text)
        {
            if (
                !inB.TryGetValue(node.Path, out var other)
                || TextScore.Run(
                    placedA.Frame,
                    placedA.ToPixels(node.Visible),
                    placedB.Frame,
                    placedB.ToPixels(other.Visible)
                )
                    is not { } score
            )
                continue;
            ink = Math.Max(ink, Math.Max(score.InkDeltaE, score.BackgroundDeltaE));
            blur = Math.Min(blur, score.BlurSsim);
        }

        return new MeasuredNoise(pixels.WorstDeltaE, pixels.WorstSsim, ink, blur, 0, 0);
    }

    // A collapsed element keeps whatever box it last had, which draws nothing and differs from run to run.
    static double WorstBox(CaptureLayout a, CaptureLayout b)
    {
        var inB = b.Root.Self().ToDictionary(static n => n.Path);
        double worst = 0;
        foreach (var node in a.Root.Drawn())
        {
            if (!inB.TryGetValue(node.Path, out var other))
                continue;
            worst = Math.Max(worst, MathF.Abs(node.Box.X - other.Box.X));
            worst = Math.Max(worst, MathF.Abs(node.Box.Y - other.Box.Y));
            worst = Math.Max(worst, MathF.Abs(node.Box.Width - other.Box.Width));
            worst = Math.Max(worst, MathF.Abs(node.Box.Height - other.Box.Height));
        }
        return worst;
    }

    static int ConsumeDifference(CaptureLayout a, CaptureLayout b)
    {
        if (a.Consume is not { } rowsA || b.Consume is not { } rowsB)
            return 0;
        var cells = 0;
        for (var y = 0; y < Math.Min(rowsA.Length, rowsB.Length); y++)
        for (var x = 0; x < Math.Min(rowsA[y].Length, rowsB[y].Length); x++)
            if (rowsA[y][x] != rowsB[y][x])
                cells++;
        return cells;
    }
}
