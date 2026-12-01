using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Tralys.Ui;

[FramePath]
internal record struct LayerProps
{
    public LayerHit Hit;
    public Callback OnDismiss;
    public Dismiss DismissOn;
    public bool RestoreFocus;
    public bool AutoFocus;
    public LayerTier Tier;
    public NodeRef DismissExempt;
    public NodeRef Content;
    public bool Positioned;
    public Anchor Anchor;
    public PlacementMode? Placement;
    public float SideOffset;
    public Vector2 Offset;
    public bool MatchAnchorWidth;
    public Thickness CollisionPadding;
}

[FramePath]
internal sealed class LayerPayload : NodePayload
{
    FocusScope? _scope;
    public LayerProps Props;
    public Vector2 PointerAt;
    public Rect AnchorRect;
    public Rect PlacedAgainst;
    public Rect PlacedWithin;
    public Rect Area;
    public bool Bounded;
    public Node? Boundary;
    public bool HasAnchor;
    public bool AnchorValid;
    public bool Placed;
    public bool AnchorLostPosted;
    public bool FocusWithinOwner;

    public FocusScope Scope =>
        _scope
        ?? throw new InvalidOperationException("A layer has a focus scope only while it is open.");

    public static LayerPayload Rent(UiView view, Node node)
    {
        var payload = Pool.Rent<LayerPayload>();
        var scope = Pool.Rent<FocusScope>();
        scope.Init(view, node, payload);
        payload._scope = scope;
        node.Payload = payload;
        return payload;
    }

    public bool Write(UiView view, in LayerProps props)
    {
        if (Props == props)
            return false;
        Props = props;
        view.MarkComposite();
        return true;
    }

    public override void Release(UiView view)
    {
        _scope?.Retire();
        _scope = null;
        Props = default;
        PointerAt = default;
        AnchorRect = PlacedAgainst = PlacedWithin = Area = default;
        HasAnchor = AnchorValid = Placed = AnchorLostPosted = FocusWithinOwner = Bounded = false;
        Boundary = null;
        Pool<LayerPayload>.Return(this);
    }
}

[FramePath]
internal sealed class FocusScope : Pooled
{
    Held<Node> _node;
    public UiView? View;
    public LayerPayload? Layer;
    public Held<Node> Opener;
    public SharedList<Held<Node>> OpenerAncestors;
    public Held<Node> Deferred;
    public bool Shown;
    public bool Active;
    public bool EnterPending;
    public bool Beneath;
    public bool AutoFocusPending;

    public Node? Node => _node.Item;

    [MemberNotNullWhen(true, nameof(Node))]
    public bool IsLive => Node is { IsMounted: true };

    public bool Holds(Node node) => _node.Is(node);

    public void Init(UiView view, Node node, LayerPayload? layer)
    {
        View = view;
        _node = new Held<Node>(node);
        Layer = layer;
    }

    // An opener that leaves the tree loses its parent link, so its ancestors are kept as they stand now.
    public void Opened(Node opener)
    {
        Opener = new Held<Node>(opener);
        SnapshotAncestors(opener, ref OpenerAncestors);
    }

    public static void SnapshotAncestors(Node? node, ref SharedList<Held<Node>> into)
    {
        into.Clear();
        for (var a = node?._parent; a is not null; a = a._parent)
        {
            if (a.IsFocusable)
                into.Add(new Held<Node>(a));
        }
    }

    public void Clear()
    {
        _node = default;
        View = null;
        Layer = null;
        OpenerAncestors.Release();
        Opener = Deferred = default;
        AutoFocusPending = false;
        Shown = Active = EnterPending = Beneath = false;
    }

    public void Retire()
    {
        Clear();
        Pool<FocusScope>.Return(this);
    }
}
