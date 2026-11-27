using System.Diagnostics.CodeAnalysis;

namespace Tralys.Ui;

/// <summary>A node held past the frame it was found in, such as a scripted step's target, as <see cref="Node.Handle"/>
/// takes it: it lets go once the view releases the node or recycles its row, rather than following the node into the
/// next use the view puts it to. The default handle holds no node.</summary>
[FramePath]
public readonly struct NodeHandle : IEquatable<NodeHandle>, IHandle
{
    readonly Held<Node> _held;

    internal NodeHandle(Node node) => _held = new Held<Node>(node);

    /// <summary>Whether the handle is none: the default, or one whose node has unmounted or been reused.</summary>
    public bool IsNone => _held.Item is not { IsMounted: true };

    /// <summary>The node while it is still the one this handle was taken of and mounted.</summary>
    public bool TryGet([NotNullWhen(true)] out Node? node)
    {
        node = _held.Item is { IsMounted: true } held ? held : null;
        return node is not null;
    }

    public bool Equals(NodeHandle other) => _held.Equals(other._held);

    public override bool Equals(object? obj) => obj is NodeHandle other && Equals(other);

    public override int GetHashCode() => _held.GetHashCode();

    public static bool operator ==(NodeHandle left, NodeHandle right) => left.Equals(right);

    public static bool operator !=(NodeHandle left, NodeHandle right) => !left.Equals(right);
}
