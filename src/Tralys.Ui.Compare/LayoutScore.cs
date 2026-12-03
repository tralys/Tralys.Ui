namespace Tralys.Ui.Compare;

/// <summary>Whatever the two trees' shapes: does what one drew have a box in the other, relative to each capture's
/// root, a text's box holding text there too? It is the check that survives a list whose rows pairing lined up one off,
/// and it leaves what each element paints to the pixels: one stack's nest of parts on one box can be one element on the
/// other.</summary>
internal sealed class ViewSpace
{
    readonly List<Box>[] _boxesA;
    readonly List<Box>[] _boxesB;
    readonly float _dx,
        _dy;

    public int DrawnA { get; }
    public int DrawnB { get; }
    public int MatchedA { get; }
    public int MatchedB { get; }

    public ViewSpace(Node a, Node b)
    {
        (_dx, _dy) = (b.Box.X - a.Box.X, b.Box.Y - a.Box.Y);
        var (drawnA, drawnB) = (a.Drawn().ToList(), b.Drawn().ToList());
        (_boxesA, _boxesB) = (Boxes(drawnA, 0, 0), Boxes(drawnB, _dx, _dy));
        DrawnA = drawnA.Count;
        DrawnB = drawnB.Count;
        MatchedA = drawnA.Count(n => Has(_boxesB, n, n.Box, Tolerances.LayoutLimit));
        MatchedB = drawnB.Count(n =>
            Has(_boxesA, n, Shifted(n.Box, _dx, _dy), Tolerances.LayoutLimit)
        );
    }

    public double Match =>
        DrawnA + DrawnB == 0 ? 1 : (double)(MatchedA + MatchedB) / (DrawnA + DrawnB);

    public bool AHasExact(Node a) => Has(_boxesB, a, a.Box, Tolerances.LayoutPrecision);

    public bool BHasExact(Node b) =>
        Has(_boxesA, b, Shifted(b.Box, _dx, _dy), Tolerances.LayoutPrecision);

    static Box Shifted(Box box, float dx, float dy) => box with { X = box.X - dx, Y = box.Y - dy };

    static int Side(Node node) => node.Kind == ElementKind.Text ? 1 : 0;

    static List<Box>[] Boxes(List<Node> nodes, float dx, float dy)
    {
        List<Box>[] boxes =
        [
            [],
            [],
        ];
        foreach (var node in nodes)
            boxes[Side(node)].Add(Shifted(node.Box, dx, dy));
        return boxes;
    }

    static bool Has(List<Box>[] boxes, Node node, Box box, float limit) =>
        boxes[Side(node)].Exists(other => Within(other, box, limit));

    static bool Within(Box a, Box b, float limit) =>
        MathF.Abs(a.X - b.X) <= limit
        && MathF.Abs(a.Y - b.Y) <= limit
        && MathF.Abs(a.Width - b.Width) <= limit
        && MathF.Abs(a.Height - b.Height) <= limit;
}

/// <summary>Holds each paired element to its parent, so a shift reports once, on the element that moved.</summary>
internal static class LayoutScore
{
    public readonly record struct Delta(float Dx, float Dy, float Dw, float Dh)
    {
        public float Largest =>
            MathF.Max(
                MathF.Max(MathF.Abs(Dx), MathF.Abs(Dy)),
                MathF.Max(MathF.Abs(Dw), MathF.Abs(Dh))
            );

        public bool Moved =>
            MathF.Abs(Dx) >= Tolerances.LayoutPrecision
            || MathF.Abs(Dy) >= Tolerances.LayoutPrecision;

        public bool Resized =>
            MathF.Abs(Dw) >= Tolerances.LayoutPrecision
            || MathF.Abs(Dh) >= Tolerances.LayoutPrecision;
    }

    public static Delta Of(Pair pair)
    {
        var (a, b) = (pair.A.Box, pair.B.Box);
        var (pa, pb) = pair.Parent is { } parent
            ? (parent.A.Box, parent.B.Box)
            : (default, default);
        return new Delta(
            (b.X - pb.X) - (a.X - pa.X),
            (b.Y - pb.Y) - (a.Y - pa.Y),
            b.Width - a.Width,
            b.Height - a.Height
        );
    }

    /// <summary>Every box difference under <paramref name="root"/>, and the unpaired elements as missing.</summary>
    public static List<Finding> Run(
        Pair root,
        Pairing pairing,
        ViewSpace viewSpace,
        Tolerances tolerances,
        string armA = "first",
        string armB = "second"
    )
    {
        var findings = new List<Finding>();
        var textChanged = new Dictionary<Pair, bool>();
        TextChanged(root, textChanged);
        Walk(root, viewSpace, tolerances, textChanged, findings);
        AddText(root, findings);
        AddMissing(pairing.UnpairedA, pairing, viewSpace.AHasExact, armA, isFirst: true, findings);
        AddMissing(pairing.UnpairedB, pairing, viewSpace.BHasExact, armB, isFirst: false, findings);
        return findings;
    }

    static bool Same(float a, float b) => MathF.Abs(a - b) < Tolerances.LayoutPrecision;

    static bool Flagged(Delta delta, Tolerances tolerances) =>
        delta.Largest >= MathF.Max(Tolerances.LayoutPrecision, (float)tolerances.LayoutUnits);

    static void Walk(
        Pair parent,
        ViewSpace viewSpace,
        Tolerances tolerances,
        Dictionary<Pair, bool> textChanged,
        List<Finding> findings
    )
    {
        var parentDelta = parent.Parent is null ? default : Of(parent);
        var runs = new List<(Delta Delta, Finding Leader)>();
        foreach (var pair in parent.Children)
        {
            var delta = Of(pair);
            if (
                Flagged(delta, tolerances)
                && !(viewSpace.AHasExact(pair.A) && viewSpace.BHasExact(pair.B))
            )
            {
                var leader = Follows(delta, runs);
                if (leader is not null)
                    leader.Followers++;
                else if (parent.Parent is null || !FollowsParent(delta, parentDelta))
                {
                    var finding = Box(pair, delta, Cause(pair, delta, textChanged));
                    findings.Add(finding);
                    runs.Add((delta, finding));
                }
            }
            Walk(pair, viewSpace, tolerances, textChanged, findings);
        }
    }

    static bool FollowsParent(Delta delta, Delta parent) =>
        !delta.Moved && delta.Resized && Same(delta.Dw, parent.Dw) && Same(delta.Dh, parent.Dh);

    // A run of siblings moved by what an earlier one moved or grew by is that one's doing, reported on it.
    static Finding? Follows(Delta delta, List<(Delta Delta, Finding Leader)> runs)
    {
        if (delta.Resized || !delta.Moved)
            return null;

        foreach (var (earlier, leader) in runs)
        {
            var sameMove = Same(earlier.Dx, delta.Dx) && Same(earlier.Dy, delta.Dy);
            var grewBy =
                (Same(earlier.Dh, delta.Dy) && Same(delta.Dx, 0))
                || (Same(earlier.Dw, delta.Dx) && Same(delta.Dy, 0));
            if (sameMove || grewBy)
                return leader;
        }
        return null;
    }

    static Finding Box(Pair pair, Delta delta, string cause)
    {
        var within = delta.Largest <= Tolerances.LayoutLimit;
        return new Finding
        {
            Class = within ? DiffClass.Within1 : DiffClass.Layout,
            Aspect = Aspect.Box,
            Element = pair.A.Path,
            ElementType = pair.A.Type,
            PathA = pair.A.Path,
            PathB = pair.B.Path,
            Summary = Words.Box(delta.Dx, delta.Dy, delta.Dw, delta.Dh),
            Brief = Words.BoxBrief(delta.Dx, delta.Dy, delta.Dw, delta.Dh),
            Strength = Words.OfBox(delta.Largest, cause),
            Measure =
                $"Δx {Format.Signed(delta.Dx)} Δy {Format.Signed(delta.Dy)} Δw {Format.Signed(delta.Dw)} Δh {Format.Signed(delta.Dh)}",
            BoxA = pair.A.Box,
            BoxB = pair.B.Box,
            Dx = delta.Dx,
            Dy = delta.Dy,
            Dw = delta.Dw,
            Dh = delta.Dh,
            Cause = cause,
            Magnitude = delta.Largest,
        };
    }

    static bool TextChanged(Pair pair, Dictionary<Pair, bool> memo)
    {
        var any = pair.A.IsText && pair.B.IsText && TextDiffers(pair);
        foreach (var child in pair.Children)
            any |= TextChanged(child, memo);
        memo[pair] = any;
        return any;
    }

    static bool TextDiffers(Pair pair)
    {
        var (a, b) = (pair.A, pair.B);
        return a.Text is not null && b.Text is not null && a.Text != b.Text;
    }

    static string Cause(Pair pair, Delta delta, Dictionary<Pair, bool> textChanged)
    {
        if (delta.Resized && textChanged[pair])
            return "Its own text measures differently";

        if (delta.Moved && pair.Parent is { } parent)
            foreach (var sibling in parent.Children)
            {
                if (ReferenceEquals(sibling, pair))
                    break;
                if (textChanged[sibling])
                    return "Text before it measures differently";
            }

        if (
            pair.A.Name is null
            && pair.B.Name is null
            && Pairing.Overlap(pair.A.Box, pair.B.Box) < 0.5f
        )
            return "May be two different rows paired by mistake";

        return "";
    }

    static void AddText(Pair root, List<Finding> findings)
    {
        foreach (var pair in root.Descendants())
        {
            var (a, b) = (pair.A, pair.B);
            if (!a.IsText || !b.IsText)
                continue;

            if (a.Text is not null && b.Text is not null && a.Text != b.Text)
                findings.Add(
                    new Finding
                    {
                        Class = DiffClass.Text,
                        Aspect = Aspect.TextString,
                        Element = a.Path,
                        ElementType = a.Type,
                        PathA = a.Path,
                        PathB = b.Path,
                        Summary = Words.TextShown(a.Text, b.Text),
                        Brief = Words.TextShownBrief(a.Text, b.Text),
                        Strength = Strength.Strong,
                        Measure = $"{a.Text}|{b.Text}",
                        BoxA = a.Box,
                        BoxB = b.Box,
                        Magnitude = Math.Abs(a.Text.Length - b.Text.Length) + 1,
                    }
                );
        }
    }

    static bool HasAncestorIn(Node node, HashSet<Node> set)
    {
        for (var up = node.Parent; up is not null; up = up.Parent)
            if (set.Contains(up))
                return true;
        return false;
    }

    // A wrapper only one stack has holds paired content or draws nothing, and is no difference.
    static void AddMissing(
        IReadOnlyList<Node> unpaired,
        Pairing pairing,
        Func<Node, bool> hasExact,
        string arm,
        bool isFirst,
        List<Finding> findings
    )
    {
        var reported = new HashSet<Node>();
        foreach (var node in unpaired)
        {
            if (HasAncestorIn(node, reported))
                continue;
            var drawn = node.Drawn().ToList();
            if (
                drawn.Exists(pairing.IsPaired)
                || drawn.TrueForAll(static below => below.Kind == ElementKind.Container)
                || hasExact(node)
                || pairing.HasPlaceInCounterpart(node)
            )
                continue;

            reported.Add(node);
            findings.Add(
                new Finding
                {
                    Class = DiffClass.Missing,
                    Aspect = Aspect.Presence,
                    Element = node.Path,
                    ElementType = node.Type,
                    PathA = isFirst ? node.Path : null,
                    PathB = isFirst ? null : node.Path,
                    Summary = $"Only in {arm}",
                    Brief = isFirst ? "missing" : "extra",
                    Strength = Strength.Strong,
                    Measure =
                        $"{arm}|{node.Type}|{Format.Units(node.Box.Width)}x{Format.Units(node.Box.Height)}",
                    BoxA = isFirst ? node.Box : null,
                    BoxB = isFirst ? null : node.Box,
                    Magnitude = node.Box.Width * node.Box.Height,
                }
            );
        }
    }
}
