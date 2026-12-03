namespace Tralys.Ui.Compare;

internal sealed record Pair(Node A, Node B, Pair? Parent)
{
    public readonly List<Pair> Children = [];

    public IEnumerable<Pair> Descendants()
    {
        foreach (var child in Children)
        {
            yield return child;
            foreach (var below in child.Descendants())
                yield return below;
        }
    }
}

/// <summary>Pairs the drawn elements of two captures by what each one is rather than where its tree holds it: by name,
/// text by its string, then by its box, a container by the content it holds, an element by its place in a paired
/// container, and last by overlap. A wrapper only one stack has pairs with nothing, and holding paired content it is no
/// difference. Boxes are compared relative to each capture's root.</summary>
internal sealed class Pairing
{
    const float HalfOverlap = 0.5f;

    readonly Dictionary<Node, Node> _toB = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<Node, Node> _toA = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<Node, int> _order = new(ReferenceEqualityComparer.Instance);
    List<Node> _drawnA = [];
    List<Node> _drawnB = [];
    HashSet<Node> _inA = new(ReferenceEqualityComparer.Instance);
    Node? _rootA,
        _rootB;
    float _dx,
        _dy;

    public List<Node> UnpairedA { get; } = [];

    public List<Node> UnpairedB { get; } = [];

    public bool IsPaired(Node node) => _toB.ContainsKey(node) || _toA.ContainsKey(node);

    /// <summary>Whether the other capture holds an element where this unpaired one sits in its nearest paired ancestor:
    /// a part of a container that moved, which the container's own difference covers.</summary>
    public bool HasPlaceInCounterpart(Node node)
    {
        var counterparts = _inA.Contains(node) ? _toB : _toA;
        for (var up = node.Parent; up is not null; up = up.Parent)
        {
            if (!counterparts.TryGetValue(up, out var other))
                continue;
            var place = Relative(node.Box, up.Box);
            return other
                .Drawn()
                .Any(below =>
                    TextAlike(node, below)
                    && Within(Relative(below.Box, other.Box), place, Tolerances.LayoutLimit)
                );
        }
        return false;
    }

    readonly record struct Candidate(Node A, Node B, int Tier, float Score);

    public Pair Run(Node a, Node b)
    {
        _drawnA = [.. a.Drawn()];
        _inA = new HashSet<Node>(_drawnA, ReferenceEqualityComparer.Instance);
        _drawnB = [.. b.Drawn()];
        for (var i = 0; i < _drawnA.Count; i++)
            _order[_drawnA[i]] = i;
        for (var i = 0; i < _drawnB.Count; i++)
            _order[_drawnB[i]] = i;
        (_rootA, _rootB) = (a, b);
        (_dx, _dy) = (b.Box.X - a.Box.X, b.Box.Y - a.Box.Y);

        ByName(unique: true);
        ByString();
        ByName(unique: false);
        BySameBox();
        Settle();
        ByOverlap();
        Settle();

        UnpairedA.AddRange(_drawnA.Where(node => !_toB.ContainsKey(node)));
        UnpairedB.AddRange(_drawnB.Where(node => !_toA.ContainsKey(node)));
        return Build(a, b);
    }

    void Settle()
    {
        while (ByContent() | ByPlace()) { }
    }

    // A shared name pairs only in place: list rows share names, and a window and its dialog each have a Close.
    void ByName(bool unique)
    {
        var right = Named(Free(_drawnB))
            .ToLookup(static x => x.Name, static x => x.Node, StringComparer.Ordinal);
        var candidates = new List<Candidate>();
        foreach (
            var named in Named(Free(_drawnA))
                .GroupBy(static x => x.Name, static x => x.Node, StringComparer.Ordinal)
        )
        {
            var others = right[named.Key].ToList();
            if (others.Count == 0 || unique != (others.Count == 1 && named.Count() == 1))
                continue;
            foreach (var x in named)
            foreach (var y in others)
                if (
                    TextAlike(x, y)
                    && (unique ? Plausible(x, y) : Overlap(x.Box, Shifted(y)) > HalfOverlap)
                )
                    candidates.Add(new Candidate(x, y, Tier(x, y), Distance(x.Box, Shifted(y))));
        }
        Take(candidates);
    }

    // What a text says outranks where it sits: two lists scrolled or realised differently hold the same rows elsewhere.
    void ByString()
    {
        var right = Saying(Free(_drawnB))
            .ToLookup(static x => x.Text, static x => x.Node, StringComparer.Ordinal);
        var candidates = new List<Candidate>();
        foreach (var x in Free(_drawnA))
        {
            if (Says(x) is not { } text)
                continue;
            foreach (var y in right[text])
                candidates.Add(new Candidate(x, y, 0, Distance(x.Box, Shifted(y))));
        }
        Take(candidates);
    }

    static IEnumerable<(string Name, Node Node)> Named(IEnumerable<Node> nodes)
    {
        foreach (var node in nodes)
            if (node.Name is { } name)
                yield return (name, node);
    }

    static IEnumerable<(string Text, Node Node)> Saying(IEnumerable<Node> nodes)
    {
        foreach (var node in nodes)
            if (Says(node) is { } text)
                yield return (text, node);
    }

    static string? Says(Node node) =>
        node.Kind == ElementKind.Text && !string.IsNullOrWhiteSpace(node.Text) ? node.Text : null;

    void BySameBox()
    {
        var cells = new Dictionary<(int, int), List<Node>>();
        foreach (var y in Free(_drawnB))
        {
            var box = Shifted(y);
            var cell = ((int)MathF.Floor(box.X), (int)MathF.Floor(box.Y));
            if (!cells.TryGetValue(cell, out var list))
                cells[cell] = list = [];
            list.Add(y);
        }

        var candidates = new List<Candidate>();
        foreach (var x in Free(_drawnA))
        {
            var (cx, cy) = ((int)MathF.Floor(x.Box.X), (int)MathF.Floor(x.Box.Y));
            for (var i = -1; i <= 1; i++)
            for (var j = -1; j <= 1; j++)
            {
                if (!cells.TryGetValue((cx + i, cy + j), out var list))
                    continue;
                foreach (var y in list)
                {
                    var box = Shifted(y);
                    if (TextAlike(x, y) && Within(x.Box, box, Tolerances.LayoutLimit))
                        candidates.Add(new Candidate(x, y, Tier(x, y), Distance(x.Box, box)));
                }
            }
        }
        Take(candidates);
    }

    // One that resized around content that stayed differs only in its paint, which the pixels judge.
    bool ByContent()
    {
        var right = new Dictionary<Content, List<Node>>();
        Contents(_rootB, _toA, right);
        if (right.Count == 0)
            return false;

        var left = new Dictionary<Content, List<Node>>();
        Contents(_rootA, _toB, left);
        var candidates = new List<Candidate>();
        foreach (var (content, nodes) in left)
        {
            if (!right.TryGetValue(content, out var others))
                continue;
            foreach (var x in nodes)
            foreach (var y in others)
                if (SameSize(x.Box, Shifted(y)))
                    candidates.Add(new Candidate(x, y, 0, Distance(x.Box, Shifted(y))));
        }
        return Take(candidates) > 0;
    }

    readonly record struct Content(int Count, ulong Sum, ulong Mixed)
    {
        public Content Add(Content other) =>
            new(Count + other.Count, Sum + other.Sum, Mixed ^ other.Mixed);

        public static Content Of(int id)
        {
            var hash = (ulong)(id + 1) * 0x9E3779B97F4A7C15UL;
            return new Content(1, hash, hash ^ (hash >> 29));
        }
    }

    // Each paired content element is named by its first arm's place, so both arms name one pair alike.
    Content Contents(
        Node? node,
        Dictionary<Node, Node> paired,
        Dictionary<Content, List<Node>> free
    )
    {
        if (node is null)
            return default;
        var content = default(Content);
        foreach (var child in node.Children)
            content = content.Add(Contents(child, paired, free));

        if (!node.IsDrawn)
            return content;
        if (node.Kind != ElementKind.Container)
        {
            if (paired.TryGetValue(node, out var other))
                content = content.Add(
                    Content.Of(_order[ReferenceEquals(paired, _toB) ? node : other])
                );
            return content;
        }
        if (content.Count > 0 && !paired.ContainsKey(node))
        {
            if (!free.TryGetValue(content, out var list))
                free[content] = list = [];
            list.Add(node);
        }
        return content;
    }

    // A row is itself wherever the same place holds the same kind, which keeps a dropped row from sliding the rest up.
    bool ByPlace()
    {
        var candidates = new List<Candidate>();
        foreach (var (a, b) in _toB.ToList())
        {
            var left = Frontier(a, _toB);
            if (left.Count == 0)
                continue;
            var right = Frontier(b, _toA);
            foreach (var x in left)
            {
                var placeA = Relative(x.Box, a.Box);
                foreach (var y in right)
                {
                    var placeB = Relative(y.Box, b.Box);
                    if (!TextAlike(x, y))
                        continue;
                    if (Within(placeA, placeB, Tolerances.LayoutLimit))
                        candidates.Add(new Candidate(x, y, Tier(x, y), Distance(placeA, placeB)));
                    else if (
                        x.Kind == y.Kind
                        && x.Kind != ElementKind.Container
                        && Stretched(placeA, placeB)
                    )
                        candidates.Add(new Candidate(x, y, 3, Distance(placeA, placeB)));
                    else if (Lone(x) && Lone(y) && x.Type == y.Type && SameSize(placeA, placeB))
                        candidates.Add(new Candidate(x, y, 4, Distance(placeA, placeB)));
                }
            }
        }
        return Take(candidates) > 0;
    }

    // A box that draws only its own paint: text is matched by what it says, and a holder by what it holds.
    static bool Lone(Node node) => node.Kind != ElementKind.Text && !node.Drawn().Skip(1).Any();

    // What a parent that grew stretches along with it.
    static bool Stretched(Box a, Box b) =>
        Near(a.X, b.X) && Near(a.Y, b.Y) && (Near(a.Width, b.Width) || Near(a.Height, b.Height));

    static Box Relative(Box box, Box parent) =>
        box with
        {
            X = box.X - parent.X,
            Y = box.Y - parent.Y,
        };

    static List<Node> Frontier(Node node, Dictionary<Node, Node> paired)
    {
        var free = new List<Node>();
        Gather(node, paired, free);
        return free;

        static void Gather(Node node, Dictionary<Node, Node> paired, List<Node> free)
        {
            foreach (var child in node.Children)
            {
                if (paired.ContainsKey(child))
                    continue;
                if (child.IsDrawn)
                    free.Add(child);
                Gather(child, paired, free);
            }
        }
    }

    // Two containers that merely overlap are not one: a holder pairs by what it holds, or by holding it in the same places.
    void ByOverlap()
    {
        var right = Free(_drawnB)
            .Where(node => !HoldsPaired(node, _toA))
            .Select(node => (Node: node, Content: Drawing(node)))
            .ToList();
        var candidates = new List<Candidate>();
        foreach (var x in Free(_drawnA))
        {
            if (HoldsPaired(x, _toB))
                continue;
            var content = Drawing(x);
            foreach (var (y, held) in right)
            {
                if (!TextAlike(x, y))
                    continue;
                var box = Shifted(y);
                var overlap = Overlap(x.Box, box);
                var alike =
                    content.Count > 0 || held.Count > 0
                        ? SameDrawing(x, content, y, held) && Plausible(x, y)
                        : overlap > HalfOverlap
                            || (x.Kind == ElementKind.Text && Aligned(x.Box, box));
                if (alike)
                    candidates.Add(new Candidate(x, y, Tier(x, y), -overlap));
            }
        }
        Take(candidates);
    }

    static bool HoldsPaired(Node node, Dictionary<Node, Node> paired)
    {
        foreach (var child in node.Children)
            if ((child.IsDrawn && paired.ContainsKey(child)) || HoldsPaired(child, paired))
                return true;
        return false;
    }

    // Each stack wraps the same content in its own containers.
    static List<Node> Drawing(Node node) =>
        [.. node.Drawn().Skip(1).Where(static below => below.Kind != ElementKind.Container)];

    static bool SameDrawing(Node a, List<Node> drawnA, Node b, List<Node> drawnB)
    {
        if (drawnA.Count != drawnB.Count)
            return false;
        for (var i = 0; i < drawnA.Count; i++)
            if (
                drawnA[i].Kind != drawnB[i].Kind
                || !Within(
                    Relative(drawnA[i].Box, a.Box),
                    Relative(drawnB[i].Box, b.Box),
                    Tolerances.LayoutLimit
                )
            )
                return false;
        return true;
    }

    // A label whose string changed keeps its line and the edge or centre it is aligned on.
    static bool Aligned(Box a, Box b) =>
        a.Intersects(b)
        && Near(a.Y, b.Y)
        && Near(a.Height, b.Height)
        && (Near(a.X, b.X) || Near(a.Right, b.Right) || Near(a.X + a.Right, b.X + b.Right));

    static bool Near(float a, float b) => MathF.Abs(a - b) <= Tolerances.LayoutLimit;

    int Take(List<Candidate> candidates)
    {
        candidates.Sort(
            (x, y) =>
                x.Tier != y.Tier ? x.Tier.CompareTo(y.Tier)
                : x.Score != y.Score ? x.Score.CompareTo(y.Score)
                : _order[x.A] != _order[y.A] ? _order[x.A].CompareTo(_order[y.A])
                : _order[x.B].CompareTo(_order[y.B])
        );
        var taken = 0;
        foreach (var candidate in candidates)
        {
            if (_toB.ContainsKey(candidate.A) || _toA.ContainsKey(candidate.B))
                continue;
            _toB[candidate.A] = candidate.B;
            _toA[candidate.B] = candidate.A;
            taken++;
        }
        return taken;
    }

    IEnumerable<Node> Free(List<Node> drawn) =>
        drawn.Where(node => !_toB.ContainsKey(node) && !_toA.ContainsKey(node));

    static int Tier(Node a, Node b) =>
        a.Type == b.Type ? 0
        : a.Kind == b.Kind ? 1
        : 2;

    static bool TextAlike(Node a, Node b) =>
        (a.Kind == ElementKind.Text) == (b.Kind == ElementKind.Text);

    // One thing that moved keeps its size, and one that resized keeps most of its place or grew along one axis alone.
    bool Plausible(Node a, Node b)
    {
        var (x, y) = (a.Box, Shifted(b));
        return SameSize(x, y)
            || Overlap(x, y) > HalfOverlap
            || (
                x.Intersects(y)
                && (
                    (Near(x.X, y.X) && Near(x.Width, y.Width))
                    || (Near(x.Y, y.Y) && Near(x.Height, y.Height))
                )
            );
    }

    static bool SameSize(Box a, Box b) => Near(a.Width, b.Width) && Near(a.Height, b.Height);

    Box Shifted(Node b) => b.Box with { X = b.Box.X - _dx, Y = b.Box.Y - _dy };

    static float Distance(Box a, Box b) =>
        MathF.Abs(a.X - b.X)
        + MathF.Abs(a.Y - b.Y)
        + MathF.Abs(a.Width - b.Width)
        + MathF.Abs(a.Height - b.Height);

    static bool Within(Box a, Box b, float limit) =>
        MathF.Abs(a.X - b.X) <= limit
        && MathF.Abs(a.Y - b.Y) <= limit
        && MathF.Abs(a.Width - b.Width) <= limit
        && MathF.Abs(a.Height - b.Height) <= limit;

    /// <summary>Intersection over union.</summary>
    public static float Overlap(Box a, Box b)
    {
        var width = MathF.Min(a.Right, b.Right) - MathF.Max(a.X, b.X);
        var height = MathF.Min(a.Bottom, b.Bottom) - MathF.Max(a.Y, b.Y);
        if (width <= 0 || height <= 0)
            return 0;
        var shared = width * height;
        return shared / (a.Width * a.Height + b.Width * b.Height - shared);
    }

    // Stories can root at different types, so the tree starts above both.
    Pair Build(Node a, Node b)
    {
        var root = new Pair(Top(a), Top(b), null);
        var pairs = new Dictionary<Node, Pair>(ReferenceEqualityComparer.Instance);
        foreach (var nodeA in _drawnA)
        {
            if (!_toB.TryGetValue(nodeA, out var nodeB))
                continue;
            var parent = root;
            for (var up = nodeA.Parent; up is not null; up = up.Parent)
            {
                if (pairs.TryGetValue(up, out var above) && Holds(above.B, nodeB))
                {
                    parent = above;
                    break;
                }
            }
            var pair = new Pair(nodeA, nodeB, parent);
            parent.Children.Add(pair);
            pairs[nodeA] = pair;
        }

        foreach (var pair in pairs.Values.Prepend(root))
            pair.Children.Sort(
                static (x, y) =>
                    x.A.Box.Y != y.A.Box.Y
                        ? x.A.Box.Y.CompareTo(y.A.Box.Y)
                        : x.A.Box.X.CompareTo(y.A.Box.X)
            );
        return root;
    }

    static bool Holds(Node ancestor, Node node)
    {
        for (var up = node.Parent; up is not null; up = up.Parent)
            if (ReferenceEquals(up, ancestor))
                return true;
        return false;
    }

    static Node Top(Node root)
    {
        var top = new Node { Path = "", Type = "<top>" };
        top.Children.Add(root);
        return top;
    }
}
