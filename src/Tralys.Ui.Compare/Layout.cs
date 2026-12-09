namespace Tralys.Ui.Compare;

internal readonly record struct Box(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;

    public float Bottom => Y + Height;

    public bool Contains(Box other) =>
        other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;

    public bool Contains(float x, float y) => x >= X && y >= Y && x < Right && y < Bottom;

    public bool Intersects(Box other) =>
        other.X < Right && other.Right > X && other.Y < Bottom && other.Bottom > Y;

    public Box Union(Box other)
    {
        var (left, top) = (MathF.Min(X, other.X), MathF.Min(Y, other.Y));
        return new Box(
            left,
            top,
            MathF.Max(Right, other.Right) - left,
            MathF.Max(Bottom, other.Bottom) - top
        );
    }
}

internal sealed class Node
{
    public required string Path;
    public required string Type;
    public string? Name;
    public int Index;
    public Box Box;

    // Pixels are judged here, not over Box, which a clip above can cut.
    public Box Visible;

    public bool Hidden;
    public bool Collapsed;
    public string? Text;
    public bool UnderHidden;
    public Node? Parent;
    public readonly List<Node> Children = [];

    public ElementKind Kind => Kinds.Of(Type, Children.Count > 0);

    public bool IsText => Kinds.IsText(Type);

    public bool IsDrawn =>
        !UnderHidden && !Hidden && !Collapsed && Visible is { Width: > 0, Height: > 0 };

    public void Move(float dx, float dy)
    {
        Box = Box with { X = Box.X + dx, Y = Box.Y + dy };
        Visible = Visible with { X = Visible.X + dx, Y = Visible.Y + dy };
    }

    public IEnumerable<Node> Self()
    {
        yield return this;
        foreach (var child in Children)
        foreach (var descendant in child.Self())
            yield return descendant;
    }

    public IEnumerable<Node> Drawn() => Self().Where(static node => node.IsDrawn);
}

/// <summary>What a node draws: text, an image, a shape, or nothing but what it holds and its own box's paint.</summary>
internal enum ElementKind
{
    Container,
    Text,
    Image,
    Shape,
}

/// <summary>What a dump's line is, by the node kind its last step names: a component lays out nothing, so it never
/// ends a line.</summary>
internal static class Kinds
{
    static NodeKind? Parse(string type) =>
        Enum.TryParse<NodeKind>(type, out var kind) && Enum.IsDefined(kind) ? kind : null;

    public static bool IsNodeKind(string type) => Parse(type) is not null;

    public static bool IsText(string type) =>
        Parse(type) is NodeKind.Text or NodeKind.Span or NodeKind.EditableText;

    /// <summary>Laid out but drawing nothing of its own but its box's paint.</summary>
    public static bool IsStructural(string type) =>
        Parse(type)
            is NodeKind.Root
                or NodeKind.Box
                or NodeKind.Grid
                or NodeKind.Layout
                or NodeKind.Layer
                or NodeKind.VirtualList;

    /// <summary>A canvas holding nodes lays them out, and one holding none draws its own shapes.</summary>
    public static ElementKind Of(string type, bool holdsNodes) =>
        Parse(type) switch
        {
            NodeKind.Text or NodeKind.Span or NodeKind.EditableText => ElementKind.Text,
            NodeKind.Image => ElementKind.Image,
            NodeKind.Canvas when !holdsNodes => ElementKind.Shape,
            _ => ElementKind.Container,
        };
}

internal sealed record CaptureLayout(
    Node Root,
    float ViewWidth,
    float ViewHeight,
    float Scale,
    Box? Crop,
    string[]? Consume
);

internal static class LayoutFile
{
    public static CaptureLayout Read(string file) => Read(LayoutDump.Load(file));

    public static CaptureLayout Parse(string json) =>
        Read(LayoutDump.Parse(System.Text.Encoding.UTF8.GetBytes(json)));

    // A component lays nothing out, so a dump names it in its descendants' paths but gives it no line.
    static Node? Enclosing(Dictionary<string, Node> nodes, string path, int slash)
    {
        for (; slash > 0; slash = path.LastIndexOf('/', slash - 1))
        {
            if (nodes.TryGetValue(path[..slash], out var parent))
                return parent;
        }
        return null;
    }

    static CaptureLayout Read(LayoutDump dump)
    {
        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        foreach (var entry in dump.Nodes)
        {
            var (type, name, index) = Step(entry.Path[(entry.Path.LastIndexOf('/') + 1)..]);
            nodes[entry.Path] = new Node
            {
                Path = entry.Path,
                Type = type,
                Name = name,
                Index = index,
                Box = Of(entry.Bounds.TransformedBy(entry.Transform)),
                Visible = Of(entry.Visible),
                Hidden = entry.Hidden,
                Collapsed = entry.Collapsed,
                Text = entry.Text,
            };
        }

        var top = new List<Node>();
        foreach (var node in nodes.Values)
        {
            if (Enclosing(nodes, node.Path, node.Path.LastIndexOf('/')) is { } parent)
            {
                node.Parent = parent;
                parent.Children.Add(node);
            }
            else
                top.Add(node);
        }

        var root = top.Count switch
        {
            0 => throw new InvalidDataException("The layout dump lists no node."),
            1 => top[0],
            _ => ViewRoot(dump.View, top),
        };
        foreach (var node in root.Self())
            SeatNamedChildren(node.Children);
        MarkHidden(root, hidden: false);

        return new CaptureLayout(
            root,
            dump.View.Width,
            dump.View.Height,
            dump.Scale,
            dump.Crop is { } crop ? Of(crop) : null,
            [.. dump.ConsumeMap]
        );
    }

    static Box Of(Rect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

    // A view's dump leaves the root out, so several nodes can stand at the top.
    static Node ViewRoot(Size view, List<Node> top)
    {
        var whole = new Box(0, 0, view.Width, view.Height);
        var root = new Node
        {
            Path = "Root",
            Type = nameof(NodeKind.Root),
            Box = whole,
            Visible = whole,
        };
        foreach (var node in top)
        {
            node.Parent = root;
            root.Children.Add(node);
        }
        return root;
    }

    // A hidden node's subtree stays listed, each line reading its own placement.
    static void MarkHidden(Node node, bool hidden)
    {
        node.UnderHidden = hidden;
        foreach (var child in node.Children)
            MarkHidden(child, hidden || node.Hidden);
    }

    // A step names an unnamed child's slot but not a named one's: those take the free slots in reading order.
    static void SeatNamedChildren(List<Node> children)
    {
        var taken = children
            .Where(static c => c.Name is null)
            .Select(static c => c.Index)
            .ToHashSet();
        var slot = 0;
        foreach (
            var named in children
                .Where(static c => c.Name is not null)
                .OrderBy(static c => c.Box.Y)
                .ThenBy(static c => c.Box.X)
        )
        {
            while (!taken.Add(slot))
                slot++;
            named.Index = slot;
        }
        children.Sort(static (a, b) => a.Index.CompareTo(b.Index));
    }

    static (string Type, string? Name, int Index) Step(string step)
    {
        var hash = step.IndexOf('#');
        if (hash >= 0)
            return (step[..hash], step[(hash + 1)..], int.MaxValue);

        var open = step.IndexOf('[');
        if (open < 0)
            return (step, null, 0);

        var type = step[..open];
        var inner = step[(open + 1)..^1];
        return int.TryParse(inner, out var index)
            ? (type, null, index)
            : (type, inner, int.MaxValue);
    }
}
