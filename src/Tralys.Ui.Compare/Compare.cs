namespace Tralys.Ui.Compare;

internal sealed record RoutePair(
    string Form,
    string Route,
    string Window,
    string? LayoutA,
    string? LayoutB,
    string? ImageA,
    string? ImageB
);

internal sealed record RunOptions(string ArmA, string ArmB, Tolerances Tolerances);

/// <summary>Where a report's images of a route sit: a box's pixel in either is its view units times the scale plus
/// its arm's offset.</summary>
internal sealed record RouteFrames(
    Frame? A,
    Frame? B,
    byte[]? Heat,
    int Width,
    int Height,
    float Scale,
    float OffsetAx,
    float OffsetAy,
    float OffsetBx,
    float OffsetBy
);

internal sealed class RouteResult
{
    public required RoutePair Pair { get; init; }
    public List<Finding> Findings { get; init; } = [];
    public double ViewSpaceMatch { get; init; } = 1;
    public int DrawnA { get; init; }
    public int DrawnB { get; init; }
    public int PairedCount { get; init; }
    public bool PixelsScored { get; init; }
    public bool InputScored { get; init; }
    public string? Note { get; init; }
    public RouteFrames? Frames { get; init; }
    public CaptureLayout? LayoutA { get; init; }
    public CaptureLayout? LayoutB { get; init; }
}

/// <summary>Compares one route's two captures: boxes first, then what the pixels and the input say about them.</summary>
internal static class RouteCompare
{
    /// <summary>The OKLab distance at which the heat image reaches full red.</summary>
    public const double HeatFull = 0.25;

    public static RouteResult Run(RoutePair route, RunOptions options)
    {
        if (route.LayoutA is null || route.LayoutB is null)
            return Unported(route, options);

        CaptureLayout a,
            b;
        PlacedFrame? placedA = null,
            placedB = null;
        try
        {
            (a, b) = (LayoutFile.Read(route.LayoutA), LayoutFile.Read(route.LayoutB));
            if (route.ImageA is not null && route.ImageB is not null)
                (placedA, placedB) = (
                    PlacedFrame.Place(Frame.Load(route.ImageA), a),
                    PlacedFrame.Place(Frame.Load(route.ImageB), b)
                );
        }
        catch (Exception e) when (Unreadable(e))
        {
            return new RouteResult
            {
                Pair = route,
                Findings = [UnreadableCapture(e)],
                Note = e.Message,
            };
        }

        return Score(route, a, b, placedA, placedB, options);
    }

    static bool Unreadable(Exception e) =>
        e is InvalidDataException or System.Text.Json.JsonException;

    static Finding UnreadableCapture(Exception e) =>
        new()
        {
            Class = DiffClass.Missing,
            Aspect = Aspect.Capture,
            Element = "(capture)",
            ElementType = "capture",
            Summary = "A capture could not be read",
            Brief = "capture unreadable",
            Strength = Strength.Strong,
            Measure = e.Message,
        };

    /// <summary>Scores two layouts and, when both arms have them, their frames.</summary>
    public static RouteResult Score(
        RoutePair route,
        CaptureLayout a,
        CaptureLayout b,
        PlacedFrame? placedA,
        PlacedFrame? placedB,
        RunOptions options
    )
    {
        var pairing = new Pairing();
        var root = pairing.Run(a.Root, b.Root);
        var viewSpace = new ViewSpace(a.Root, b.Root);
        var tolerances = options.Tolerances;
        var findings = LayoutScore.Run(
            root,
            pairing,
            viewSpace,
            tolerances,
            options.ArmA,
            options.ArmB
        );
        var pairs = root.Descendants().ToList();
        var inputScored = a.Consume is not null && b.Consume is not null;
        if (inputScored)
            AddConsume(a, b, tolerances, findings);

        string? note = null;
        RouteFrames? frames = null;
        var pixelsScored = placedA is not null && placedB is not null;
        if (placedA is { } pixelsA && placedB is { } pixelsB)
            frames = ScorePixels(pixelsA, pixelsB, a, b, pairs, options, findings, ref note);
        else if (route.ImageA is not null || route.ImageB is not null)
            note = "only one arm has pixels";

        return new RouteResult
        {
            Pair = route,
            Findings = findings,
            ViewSpaceMatch = viewSpace.Match,
            DrawnA = viewSpace.DrawnA,
            DrawnB = viewSpace.DrawnB,
            PairedCount = pairs.Count,
            PixelsScored = pixelsScored,
            InputScored = inputScored,
            Note = note,
            Frames = frames,
            LayoutA = a,
            LayoutB = b,
        };
    }

    static RouteResult Unported(RoutePair route, RunOptions options)
    {
        var inA = route.LayoutA is not null;
        var arm = inA ? options.ArmA : options.ArmB;
        var image = inA ? route.ImageA : route.ImageB;
        RouteFrames? frames = null;
        List<Finding> findings =
        [
            new Finding
            {
                Class = DiffClass.Missing,
                Aspect = Aspect.Route,
                Element = "(route)",
                ElementType = "route",
                Summary = $"Only {arm} captured this screen",
                Brief = inA ? "screen missing" : "screen extra",
                Strength = Strength.Strong,
                Measure = arm,
                Magnitude = double.MaxValue,
            },
        ];
        string? note = null;
        if (image is not null && (inA ? route.LayoutA : route.LayoutB) is { } layoutPath)
        {
            try
            {
                var placed = PlacedFrame.Place(Frame.Load(image), LayoutFile.Read(layoutPath));
                frames = new RouteFrames(
                    inA ? placed.Frame : null,
                    inA ? null : placed.Frame,
                    null,
                    placed.Frame.Width,
                    placed.Frame.Height,
                    placed.Scale,
                    0,
                    0,
                    0,
                    0
                );
            }
            catch (Exception e) when (Unreadable(e))
            {
                findings.Add(UnreadableCapture(e));
                note = e.Message;
            }
        }

        return new RouteResult
        {
            Pair = route,
            Frames = frames,
            Findings = findings,
            Note = note,
        };
    }

    static void AddConsume(
        CaptureLayout a,
        CaptureLayout b,
        Tolerances tolerances,
        List<Finding> findings
    )
    {
        if (a.Consume is not { } rowsA || b.Consume is not { } rowsB)
            return;
        var cells = new List<(int X, int Y)>();
        for (var y = 0; y < Math.Min(rowsA.Length, rowsB.Length); y++)
        for (var x = 0; x < Math.Min(rowsA[y].Length, rowsB[y].Length); x++)
            if (rowsA[y][x] != rowsB[y][x])
                cells.Add((x, y));

        if (cells.Count <= tolerances.ConsumeCells)
            return;

        var drawnA = a.Root.Drawn().ToList();
        var drawnB = b.Root.Drawn().ToList();
        foreach (
            var group in cells.GroupBy(cell =>
            {
                var (ux, uy) = (
                    (cell.X + 0.5f) * a.ViewWidth / rowsA[0].Length,
                    (cell.Y + 0.5f) * a.ViewHeight / rowsA.Length
                );
                return Deepest(drawnA, ux, uy) ?? Deepest(drawnB, ux, uy);
            })
        )
        {
            var element = group.Key;
            var taken = group.Count(cell => rowsB[cell.Y][cell.X] == '1');
            var list = string.Join(' ', group.Select(static cell => $"{cell.X},{cell.Y}"));
            findings.Add(
                new Finding
                {
                    Class = DiffClass.Input,
                    Aspect = Aspect.Input,
                    Element = element?.Path ?? "(view)",
                    ElementType = element?.Type ?? "view",
                    PathA = element?.Path,
                    PathB = element?.Path,
                    Summary = "Takes the pointer differently",
                    Brief = Words.PointerBrief(group.Count(), taken),
                    Strength = Words.OfCells(group.Count()),
                    Cells =
                    [
                        .. group.Select(cell => (cell.X, cell.Y, rowsB[cell.Y][cell.X] == '1')),
                    ],
                    Measure = list,
                    BoxA = element?.Box,
                    BoxB = element?.Box,
                    Magnitude = group.Count(),
                    Scores =
                    {
                        ["cells"] = group.Count(),
                        ["cellsOnlySecondTakes"] = taken,
                        ["cellsOnlyFirstTakes"] = group.Count() - taken,
                    },
                }
            );
        }
    }

    static Node? Deepest(List<Node> nodes, float x, float y)
    {
        Node? best = null;
        foreach (var node in nodes)
        {
            if (!node.Visible.Contains(x, y))
                continue;
            if (best is null || Area(node.Visible) <= Area(best.Visible))
                best = node;
        }
        return best;
    }

    static float Area(Box box) => box.Width * box.Height;

    static RouteFrames ScorePixels(
        PlacedFrame placedA,
        PlacedFrame placedB,
        CaptureLayout a,
        CaptureLayout b,
        List<Pair> pairs,
        RunOptions options,
        List<Finding> findings,
        ref string? note
    )
    {
        var (frameA, frameB) = (placedA.Frame, placedB.Frame);
        var known = placedA.Known && placedB.Known;
        if (!known)
            note = "a frame's crop is unknown, so its text is not masked";

        var (rootA, rootB) = (placedA.ToPixels(a.Root.Box), placedB.ToPixels(b.Root.Box));
        var alignX = (int)MathF.Round(rootB.X - rootA.X);
        var alignY = (int)MathF.Round(rootB.Y - rootA.Y);

        List<Box> text = [];
        if (known)
        {
            foreach (var node in a.Root.Drawn().Where(static n => n.IsText))
                text.Add(placedA.ToPixels(node.Visible));
            foreach (var node in b.Root.Drawn().Where(static n => n.IsText))
                text.Add(Moved(placedB.ToPixels(node.Visible), -alignX, -alignY));
        }

        var pixels = PixelScore.Run(frameA, frameB, alignX, alignY, text, options.Tolerances);
        DropWithNoPixelEvidence(
            findings,
            pairs,
            a,
            b,
            placedA,
            placedB,
            alignX,
            alignY,
            known,
            pixels,
            options
        );

        if (known)
            AddText(pairs, placedA, placedB, options, findings);
        AddPixelClusters(a, b, placedA, placedB, alignX, alignY, pixels, options.ArmB, findings);

        return BuildFrames(frameA, frameB, placedA, placedB, alignX, alignY, pixels, findings);
    }

    static Box Moved(Box box, int dx, int dy) => box with { X = box.X + dx, Y = box.Y + dy };

    // Two rasterisers differ on every glyph, so a moved box's text counts only if it moved with the box.
    static void DropWithNoPixelEvidence(
        List<Finding> findings,
        List<Pair> pairs,
        CaptureLayout layoutA,
        CaptureLayout layoutB,
        PlacedFrame placedA,
        PlacedFrame placedB,
        int alignX,
        int alignY,
        bool textPlaced,
        PixelResult pixels,
        RunOptions options
    )
    {
        var byPath = pairs.ToDictionary(static pair => pair.A.Path, StringComparer.Ordinal);
        var drawnA = layoutA.Root.Drawn().ToList();
        var drawnB = layoutB.Root.Drawn().ToList();
        var shown = new Shown(ByPath(drawnA), ByPath(drawnB), placedA, placedB, alignX, alignY);
        var (dx, dy) = (
            layoutB.Root.Box.X - layoutA.Root.Box.X,
            layoutB.Root.Box.Y - layoutA.Root.Box.Y
        );
        findings.RemoveAll(finding =>
        {
            var (inA, inB) = shown.Of(finding);
            switch (finding.Class)
            {
                case DiffClass.Missing when (inA ?? inB) is { } box:
                    var node = shown.Node(finding);
                    if (node is null)
                        return !pixels.ShowsIn(box);
                    return !ShowsWhereMissing(
                        node,
                        finding.PathA is not null,
                        box,
                        pixels,
                        placedA,
                        placedB,
                        (dx, dy),
                        textPlaced,
                        options.Tolerances
                    );
                case DiffClass.Layout when (inA ?? inB) is { } either:
                    var region = inA is { } a && inB is { } b ? a.Union(b) : either;
                    if (
                        !pixels.ShowsIn(region)
                        && !DrawingFollowed(
                            placedA.Frame,
                            placedB.Frame,
                            inA,
                            shown.Moved(finding),
                            alignX,
                            alignY
                        )
                    )
                        return true;
                    // A box shows its change only through what it holds, or its own paint where the two boxes differ.
                    return inA is { } fromA
                        && inB is { } fromB
                        && byPath.TryGetValue(finding.Element, out var pair)
                        && pair.Children.Count > 0
                        && !pair.A.IsText
                        && !pair.B.IsText
                        && ContentsStayed(pair)
                        && !PaintedWhereBoxesDiffer(
                            pair,
                            fromA,
                            fromB,
                            pixels,
                            drawnA,
                            drawnB,
                            placedA,
                            placedB,
                            alignX,
                            alignY
                        );
                default:
                    return false;
            }
        });
    }

    static Dictionary<string, Node> ByPath(List<Node> drawn)
    {
        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        foreach (var node in drawn)
            nodes.TryAdd(node.Path, node);
        return nodes;
    }

    // A finding holds its element's whole boxes, while its pixels lie only in the part of each a clip leaves.
    sealed class Shown(
        Dictionary<string, Node> nodesA,
        Dictionary<string, Node> nodesB,
        PlacedFrame placedA,
        PlacedFrame placedB,
        int alignX,
        int alignY
    )
    {
        public Node? Node(Finding finding) =>
            finding.PathA is { } pathA ? nodesA.GetValueOrDefault(pathA)
            : finding.PathB is { } pathB ? nodesB.GetValueOrDefault(pathB)
            : null;

        public (Box? A, Box? B) Of(Finding finding)
        {
            var a = finding.BoxA is { } boxA ? Visible(nodesA, finding.PathA) ?? boxA : (Box?)null;
            var b = finding.BoxB is { } boxB ? Visible(nodesB, finding.PathB) ?? boxB : (Box?)null;
            return (
                a is { } inA ? placedA.ToPixels(inA) : null,
                b is { } inB ? InA(placedB.ToPixels(inB)) : null
            );
        }

        public (int X, int Y)? Moved(Finding finding)
        {
            if (finding.BoxA is not { } boxA || finding.BoxB is not { } boxB)
                return null;
            var (from, to) = (placedA.ToPixels(boxA), InA(placedB.ToPixels(boxB)));
            return ((int)MathF.Round(to.X - from.X), (int)MathF.Round(to.Y - from.Y));
        }

        static Box? Visible(Dictionary<string, Node> nodes, string? path) =>
            path is not null && nodes.TryGetValue(path, out var node) ? node.Visible : null;

        Box InA(Box inB) => RouteCompare.Moved(inB, -alignX, -alignY);
    }

    // Two stacks draw one thing a little differently, and one may draw what it lists no element for.
    static bool ShowsWhereMissing(
        Node node,
        bool inA,
        Box box,
        PixelResult pixels,
        PlacedFrame placedA,
        PlacedFrame placedB,
        (float X, float Y) rootOffset,
        bool textPlaced,
        Tolerances tolerances
    )
    {
        if (pixels.ShowsIn(box))
            return true;

        if (!textPlaced)
            return node.Drawn().Any(static below => below.IsText);
        foreach (var text in node.Drawn().Where(static below => below.IsText))
        {
            var (boxA, boxB) = inA
                ? (text.Visible, Shifted(text.Visible, rootOffset))
                : (Shifted(text.Visible, (-rootOffset.X, -rootOffset.Y)), text.Visible);
            var score = TextScore.Run(
                placedA.Frame,
                placedA.ToPixels(boxA),
                placedB.Frame,
                placedB.ToPixels(boxB)
            );
            if (score is not null && Judge(score, tolerances) is { Differs: true, AaOnly: false })
                return true;
        }
        return false;
    }

    static Box Shifted(Box box, (float X, float Y) by) =>
        box with
        {
            X = box.X + by.X,
            Y = box.Y + by.Y,
        };

    readonly record struct TextVerdict(
        bool Differs,
        bool AaOnly,
        bool Bounds,
        bool Ink,
        bool Background,
        bool Shape
    );

    // Held to what a driver does to text, and to what a one-pixel shift would have done to this text.
    static TextVerdict Judge(TextResult score, Tolerances tolerances)
    {
        var bounds = score.BoundsDelta > Tolerances.LayoutLimit;
        if (
            !score.InkMissing
            && !bounds
            && score.InkDeltaE <= tolerances.InkDeltaE
            && score.BackgroundDeltaE <= tolerances.DeltaE
            && score.BlurSsim >= tolerances.BlurSsim
        )
            return default;

        var ink = score.InkDeltaE > tolerances.DriverInkDeltaE;
        var background = score.BackgroundDeltaE > tolerances.DriverDeltaE;
        var shape =
            score.BlurSsim < tolerances.DriverBlurSsim && score.BlurSsim <= score.OnePixelShiftSsim;
        var aaOnly = !score.InkMissing && !background && !bounds && !ink && !shape;
        return new TextVerdict(true, aaOnly, bounds, ink, background, shape);
    }

    static bool ContentsStayed(Pair pair)
    {
        foreach (var below in pair.Descendants())
        {
            if (below.A.IsText != below.B.IsText)
                return false;
            var (a, b) = (below.A.Box, below.B.Box);
            if (
                MathF.Abs(a.X - b.X) > Tolerances.LayoutLimit
                || MathF.Abs(a.Y - b.Y) > Tolerances.LayoutLimit
                || MathF.Abs(a.Width - b.Width) > Tolerances.LayoutLimit
                || MathF.Abs(a.Height - b.Height) > Tolerances.LayoutLimit
            )
                return false;
        }
        return true;
    }

    static bool PaintedWhereBoxesDiffer(
        Pair pair,
        Box inA,
        Box inB,
        PixelResult pixels,
        List<Node> drawnA,
        List<Node> drawnB,
        PlacedFrame placedA,
        PlacedFrame placedB,
        int alignX,
        int alignY
    )
    {
        var union = inA.Union(inB);
        if (pixels.ReachesUncompared(union))
            return true;
        var overlap = Overlap(inA, inB);
        foreach (var cluster in pixels.Clusters)
        {
            if (!union.Intersects(cluster.Bounds))
                continue;
            if (overlap is { } both && Grown(both, 1).Contains(cluster.Bounds))
                continue;
            if (
                ReferenceEquals(Holder(drawnA, cluster.Bounds, placedA, 0, 0), pair.A)
                || ReferenceEquals(Holder(drawnB, cluster.Bounds, placedB, alignX, alignY), pair.B)
            )
                return true;
        }
        return false;
    }

    static Box? Overlap(Box a, Box b)
    {
        var (left, top) = (MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y));
        var (right, bottom) = (MathF.Min(a.Right, b.Right), MathF.Min(a.Bottom, b.Bottom));
        return right > left && bottom > top ? new Box(left, top, right - left, bottom - top) : null;
    }

    static bool DrawingFollowed(
        Frame a,
        Frame b,
        Box? inA,
        (int X, int Y)? moved,
        int alignX,
        int alignY
    )
    {
        if (inA is not { } from || moved is not (var dx, var dy))
            return true;
        if (dx == 0 && dy == 0)
            return false;

        var left = Math.Max(0, (int)from.X);
        var top = Math.Max(0, (int)from.Y);
        var right = Math.Min(a.Width, (int)MathF.Ceiling(from.Right));
        var bottom = Math.Min(a.Height, (int)MathF.Ceiling(from.Bottom));
        var stayed = Difference(a, b, left, top, right, bottom, alignX, alignY);
        var followed = Difference(a, b, left, top, right, bottom, alignX + dx, alignY + dy);
        return followed < stayed;
    }

    static double Difference(
        Frame a,
        Frame b,
        int left,
        int top,
        int right,
        int bottom,
        int dx,
        int dy
    )
    {
        double sum = 0;
        var count = 0;
        for (var y = top; y < bottom; y++)
        for (var x = left; x < right; x++)
        {
            var (bx, by) = (x + dx, y + dy);
            if (bx < 0 || by < 0 || bx >= b.Width || by >= b.Height)
                continue;
            sum += Math.Abs(
                OkLab.At(a.Rgb, y * a.Width + x).L - OkLab.At(b.Rgb, by * b.Width + bx).L
            );
            count++;
        }
        return count == 0 ? double.MaxValue : sum / count;
    }

    static void AddText(
        List<Pair> pairs,
        PlacedFrame placedA,
        PlacedFrame placedB,
        RunOptions options,
        List<Finding> findings
    )
    {
        var tolerances = options.Tolerances;
        foreach (var pair in pairs)
        {
            if (!pair.A.IsText || !pair.B.IsText)
                continue;

            var score = TextScore.Run(
                placedA.Frame,
                placedA.ToPixels(pair.A.Visible),
                placedB.Frame,
                placedB.ToPixels(pair.B.Visible)
            );
            if (score is null || Judge(score, tolerances) is not { Differs: true } verdict)
                continue;

            var (aaOnly, bounds, ink, background, shape) = (
                verdict.AaOnly,
                verdict.Bounds,
                verdict.Ink,
                verdict.Background,
                verdict.Shape
            );

            findings.Add(
                new Finding
                {
                    Class = aaOnly ? DiffClass.AaOnly : DiffClass.Text,
                    Aspect = Aspect.TextDrawn,
                    Element = pair.A.Path,
                    ElementType = pair.A.Type,
                    PathA = pair.A.Path,
                    PathB = pair.B.Path,
                    Summary = aaOnly
                        ? "Text edge smoothing"
                        : Words.TextDrawn(
                            score,
                            bounds ? score.BoundsDelta : null,
                            background,
                            ink,
                            shape,
                            options.ArmB
                        ),
                    Headline = aaOnly
                        ? null
                        : Words.TextHeadline(score, bounds, background, ink, options.ArmB),
                    Brief = aaOnly
                        ? "text edge smoothing"
                        : Words.TextDrawnBrief(
                            score,
                            bounds ? score.BoundsDelta : null,
                            background,
                            ink,
                            shape
                        ),
                    Strength = aaOnly
                        ? Strength.Faint
                        : Words.OfText(
                            score.InkMissing,
                            bounds ? score.BoundsDelta : 0,
                            background,
                            score.InkDeltaE,
                            score.BlurSsim
                        ),
                    Measure =
                        $"{Math.Round(score.InkDeltaE, 2)}|{Math.Round(score.BackgroundDeltaE, 2)}|{score.BoundsDelta}|{Math.Round(score.BlurSsim, 2)}",
                    BoxA = pair.A.Box,
                    BoxB = pair.B.Box,
                    ColourA = score.InkA,
                    ColourB = score.InkB,
                    Magnitude = 1 - score.BlurSsim + score.InkDeltaE,
                    Scores =
                    {
                        ["inkDeltaE"] = score.InkDeltaE,
                        ["backgroundDeltaE"] = score.BackgroundDeltaE,
                        ["inkBoundsDelta"] = score.BoundsDelta,
                        ["blurSsim"] = score.BlurSsim,
                        ["onePixelShiftSsim"] = score.OnePixelShiftSsim,
                    },
                }
            );
        }
    }

    static void AddPixelClusters(
        CaptureLayout a,
        CaptureLayout b,
        PlacedFrame placedA,
        PlacedFrame placedB,
        int alignX,
        int alignY,
        PixelResult pixels,
        string armB,
        List<Finding> findings
    )
    {
        if (pixels.Clusters.Count == 0)
            return;

        var drawnA = a.Root.Drawn().ToList();
        var drawnB = b.Root.Drawn().ToList();
        var shown = new Shown(ByPath(drawnA), ByPath(drawnB), placedA, placedB, alignX, alignY);
        var groups = new Dictionary<Node, List<PixelCluster>>();
        foreach (var cluster in pixels.Clusters)
        {
            if (Explained(cluster, findings, shown))
                continue;

            var owner =
                Holder(drawnA, cluster.Bounds, placedA, 0, 0)
                ?? Holder(drawnB, cluster.Bounds, placedB, alignX, alignY)
                ?? a.Root;
            if (!groups.TryGetValue(owner, out var list))
                groups[owner] = list = [];
            list.Add(cluster);
        }

        foreach (var (owner, clusters) in groups)
        {
            var edges = clusters.TrueForAll(static c => c.EdgesOnly);
            var belowDriver = clusters.TrueForAll(static c => c.BelowDriverNoise);
            var faintEdges = clusters.TrueForAll(static c => c.FaintOnEdges);
            var aaOnly = edges || belowDriver || faintEdges;
            var area = clusters.Sum(static c => c.Area);
            var worst = clusters.Max(static c => c.MaxDeltaE);
            var mean = clusters.Sum(static c => c.MeanDeltaE * c.Area) / Math.Max(1, area);
            var bounds = clusters
                .Select(static c => c.Bounds)
                .Aggregate(static (x, y) => x.Union(y));
            var strength = aaOnly ? Strength.Faint : Words.OfColour(worst, area);
            var (colourA, colourB) = MeanColours(
                placedA.Frame,
                placedB.Frame,
                alignX,
                alignY,
                pixels,
                bounds
            );
            var summary = aaOnly
                ? edges
                    ? "Edge smoothing"
                    : belowDriver
                        ? "Within GPU driver noise"
                        : "Too faint to see, along edges"
                : Words.Colour(strength, area, colourA, colourB, armB);
            findings.Add(
                new Finding
                {
                    Class = aaOnly ? DiffClass.AaOnly : DiffClass.NonText,
                    Aspect = Aspect.Pixels,
                    Element = owner.Path,
                    ElementType = owner.Type,
                    PathA = owner.Path,
                    Summary = summary,
                    Headline = aaOnly ? null : Words.ColourHeadline(colourA, colourB, armB),
                    Brief = Words.PaintBrief(worst, area, colourA, colourB),
                    Strength = strength,
                    Measure =
                        $"{Format.Score(Rounded(worst))}|{Format.Score(Rounded(mean))}|{Format.Score(Rounded(area))}",
                    BoxA = new Box(
                        (bounds.X + placedA.OriginX) / placedA.Scale,
                        (bounds.Y + placedA.OriginY) / placedA.Scale,
                        bounds.Width / placedA.Scale,
                        bounds.Height / placedA.Scale
                    ),
                    ColourA = colourA,
                    ColourB = colourB,
                    Magnitude = worst * area,
                    Scores =
                    {
                        ["maxDeltaE"] = worst,
                        ["meanDeltaE"] = mean,
                        ["area"] = area,
                        ["ssim"] = clusters.Min(static c => c.Ssim),
                        ["onePixelShiftSsim"] = clusters.Max(static c => c.OnePixelShiftSsim),
                    },
                }
            );
        }
    }

    static (Lab A, Lab B) MeanColours(
        Frame a,
        Frame b,
        int alignX,
        int alignY,
        PixelResult pixels,
        Box bounds
    )
    {
        var (left, top) = (Math.Max(0, (int)bounds.X), Math.Max(0, (int)bounds.Y));
        var right = Math.Min(pixels.Width, (int)MathF.Ceiling(bounds.Right));
        var bottom = Math.Min(pixels.Height, (int)MathF.Ceiling(bounds.Bottom));
        double aL = 0,
            aA = 0,
            aB = 0,
            bL = 0,
            bA = 0,
            bB = 0;
        var count = 0;
        for (var y = top; y < bottom; y++)
        for (var x = left; x < right; x++)
        {
            var source = y * pixels.Width + x;
            var (bx, by) = (x + alignX, y + alignY);
            if (
                pixels.DeltaE[source] <= 0
                || pixels.Masked[source]
                || bx < 0
                || by < 0
                || bx >= b.Width
                || by >= b.Height
            )
                continue;

            var (first, second) = (OkLab.At(a.Rgb, source), OkLab.At(b.Rgb, by * b.Width + bx));
            (aL, aA, aB) = (aL + first.L, aA + first.A, aB + first.B);
            (bL, bA, bB) = (bL + second.L, bA + second.A, bB + second.B);
            count++;
        }

        return count == 0
            ? (default, default)
            : (
                new Lab((float)(aL / count), (float)(aA / count), (float)(aB / count)),
                new Lab((float)(bL / count), (float)(bA / count), (float)(bB / count))
            );
    }

    static double Rounded(double value)
    {
        if (value == 0)
            return 0;
        var scale = Math.Pow(10, Math.Floor(Math.Log10(Math.Abs(value))) - 1);
        return Math.Round(value / scale) * scale;
    }

    // A moved or missing element's pixels are the difference already reported, not a second one.
    static bool Explained(PixelCluster cluster, List<Finding> findings, Shown shown)
    {
        foreach (var finding in findings)
        {
            if (finding.Class is not (DiffClass.Layout or DiffClass.Missing))
                continue;

            var (boxA, boxB) = shown.Of(finding);
            if ((boxA ?? boxB) is not { } first || (boxB ?? boxA) is not { } second)
                continue;

            var whole = first.Union(second);
            if (!whole.Contains(Grown(cluster.Bounds, -1)))
                continue;

            var movedOrMissing =
                finding.Class is DiffClass.Missing
                || MathF.Abs(finding.Dx) >= Tolerances.LayoutPrecision
                || MathF.Abs(finding.Dy) >= Tolerances.LayoutPrecision;
            if (movedOrMissing)
                return true;

            // A box that only resized owns the strip it gained or lost, not what still sits inside both.
            if (boxA is { } both && boxB is { } other && !Inside(cluster.Bounds, both, other))
                return true;
        }
        return false;
    }

    static bool Inside(Box cluster, Box a, Box b) => a.Contains(cluster) && b.Contains(cluster);

    static Box Grown(Box box, float by) =>
        new(
            box.X - by,
            box.Y - by,
            MathF.Max(0, box.Width + 2 * by),
            MathF.Max(0, box.Height + 2 * by)
        );

    static Node? Holder(List<Node> nodes, Box cluster, PlacedFrame placed, int alignX, int alignY)
    {
        Node? best = null;
        foreach (var node in nodes)
        {
            var box = Moved(placed.ToPixels(node.Visible), -alignX, -alignY);
            if (!Grown(box, 1).Contains(cluster))
                continue;
            if (best is null || Area(node.Visible) <= Area(best.Visible))
                best = node;
        }
        return best;
    }

    static RouteFrames BuildFrames(
        Frame frameA,
        Frame frameB,
        PlacedFrame placedA,
        PlacedFrame placedB,
        int alignX,
        int alignY,
        PixelResult pixels,
        List<Finding> findings
    )
    {
        var (left, top) = (Math.Max(0, -alignX), Math.Max(0, -alignY));
        var width = Math.Max(0, Math.Min(frameA.Width, frameB.Width - alignX) - left);
        var height = Math.Max(0, Math.Min(frameA.Height, frameB.Height - alignY) - top);
        if (findings.Count == 0 || width == 0 || height == 0)
            return new RouteFrames(null, null, null, width, height, placedA.Scale, 0, 0, 0, 0);

        return new RouteFrames(
            frameA.Cut(left, top, width, height),
            frameB.Cut(left + alignX, top + alignY, width, height),
            Heat(frameA, pixels, left, top, width, height),
            width,
            height,
            placedA.Scale,
            -placedA.OriginX - left,
            -placedA.OriginY - top,
            -placedB.OriginX - alignX - left,
            -placedB.OriginY - alignY - top
        );
    }

    // Red by OKLab distance over a dimmed copy of the first frame; text is dimmer still, since it is scored apart.
    static byte[] Heat(Frame frame, PixelResult pixels, int left, int top, int width, int height)
    {
        var heat = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var source = (y + top) * frame.Width + x + left;
            var (r, g, b) = (
                frame.Rgb[source * 3],
                frame.Rgb[source * 3 + 1],
                frame.Rgb[source * 3 + 2]
            );
            var grey = (r * 77 + g * 150 + b * 29) >> 8;
            var dim = pixels.Masked[source] ? grey / 5 : grey / 3;
            var d = Math.Min(1, pixels.DeltaE[source] / HeatFull);
            var to = (y * width + x) * 3;
            var lifted = d > 0 ? 0.25 + 0.75 * d : 0;
            heat[to] = (byte)(dim + (255 - dim) * lifted);
            heat[to + 1] = (byte)(dim * (1 - lifted));
            heat[to + 2] = (byte)(dim * (1 - lifted));
        }
        return heat;
    }
}
