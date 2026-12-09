using System.Numerics;
using Tralys.Ui.Rendering;

namespace Tralys.Ui;

public sealed partial class UiView
{
    ValueList<Node> _layers;
    Vector2 _pointerAt;
    Pointer _pointerAtBy;

    /// <summary>The open layers, in tree order, the order they stack in within a tier.</summary>
    public ReadOnlySpan<Node> Layers => _layers.AsSpan();

    static LayerPayload PayloadOf(Node layer) => layer.PayloadOf<LayerPayload>();

    static bool LayerShown(Node layer) =>
        Drawn(layer) && !ExitingLayer(layer) && DrawsAnything(layer);

    static bool DrawsAnything(Node layer)
    {
        ref readonly var visual = ref layer.Visual;
        return visual.Background.IsVisible
            || visual.BorderPaint.IsVisible
            || visual.Shadow.Color.A > 0
            || HoldsShown(layer);
    }

    static bool HoldsShown(Node node)
    {
        for (var child = node._first; child is not null; child = child._next)
        {
            if (!child.Unshown && (!child.IsTransparent || HoldsShown(child)))
                return true;
        }
        return false;
    }

    /// <summary>Told each layer that takes input as it starts to show, with its root.</summary>
    internal Callback<Node> OnInputLayerShowing;

    /// <summary>Whether a shown layer that takes input was opened from inside <paramref name="node"/>.</summary>
    internal bool HoldsShownInputLayer(Node node)
    {
        for (var i = 0; i < _layers.Count; i++)
        {
            var layer = _layers[i];
            if (
                PayloadOf(layer).Props.Hit == LayerHit.Content
                && node.IsAncestorOrSelfOf(layer._parent)
                && LayerShown(layer)
            )
                return true;
        }
        return false;
    }

    internal bool HoldsEscapableLayer(Node node)
    {
        for (var i = 0; i < _layers.Count; i++)
        {
            var layer = _layers[i];
            if (
                (PayloadOf(layer).Props.DismissOn & Dismiss.Escape) != 0
                && node.IsAncestorOrSelfOf(layer._parent)
                && LayerShown(layer)
                && Reaches(layer)
            )
                return true;
        }
        return false;
    }

    LayersByTier ByTier(bool topmostFirst) => new(this, topmostFirst);

    internal void LayerOpened(Node node)
    {
        var payload = LayerPayload.Rent(this, node);
        payload.PointerAt = _pointerAt;
        if (Focused is { } focused)
        {
            payload.Scope.Opened(focused);
            payload.FocusWithinOwner =
                node._parent is { } owner && owner.IsAncestorOrSelfOf(focused);
        }
        _layers.Add(node);
        _compositeDirty = true;
    }

    void LayerClosed(Node node)
    {
        var index = _layers.IndexOf(node);
        if (index < 0)
            return;
        _layers.RemoveAt(index);
        var scope = PayloadOf(node).Scope;
        if (scope.Active)
        {
            scope.Active = false;
            _activeModals.RemoveAt(_activeModals.IndexOf(scope));
            _scopeActions.Changed();
        }
        _compositeDirty = true;
    }

    Rect LayerArea() => new Rect(_size).Deflate(_safeInsets);

    static Node? BoundaryOf(Node node)
    {
        for (var n = node._parent; n is not null; n = n._parent)
        {
            if (n.Interaction?.Props.ContainsLayers == true)
                return n;
        }
        return null;
    }

    bool Reaches(Node node) => BoundaryOf(node) is not { } boundary || FocusInside(boundary);

    Rect AreaOf(Node layer, LayerPayload payload, Rect view)
    {
        var boundary = BoundaryOf(layer);
        payload.Bounded = boundary is not null;
        payload.Boundary = boundary;
        if (boundary is null)
            return view;
        if (
            boundary.View != this
            || !Drawn(boundary)
            || !ViewRects(boundary, new Rect(FrameSize(boundary)), out _, out var visible)
        )
            return default;
        return visible.Intersect(view);
    }

    void Contain(LayerPayload payload, Rect area)
    {
        if (payload.Area == area)
            return;
        payload.Area = area;
        _compositeDirty = true;
    }

    // Between layout and paint only a scroll offset or a transform moves an anchor or a boundary.
    void PlaceLayers(bool beforePaint)
    {
        if (_layers.Count == 0)
            return;
        SettleMeasures();
        SortLayers();
        using var measuring = Measuring();
        var view = LayerArea();
        for (var i = 0; i < _layers.Count; i++)
        {
            var layer = _layers[i];
            if (!Drawn(layer))
                continue;
            var payload = PayloadOf(layer);
            var positioned = payload.Props.Positioned;
            if (beforePaint && !(positioned ? payload.Placed : payload.Bounded))
                continue;
            var area = AreaOf(layer, payload, view);
            if (beforePaint && !positioned && area == payload.Area)
                continue;
            Contain(payload, area);
            if (positioned)
                PlaceLayer(layer, payload, area, beforePaint);
            else
                Fill(layer, area);
        }
    }

    void SortLayers()
    {
        for (var i = 1; i < _layers.Count; i++)
        {
            var layer = _layers[i];
            var at = i;
            while (at > 0 && Precedes(layer, _layers[at - 1]))
            {
                _layers[at] = _layers[at - 1];
                at--;
            }
            if (at == i)
                continue;
            _layers[at] = layer;
            _compositeDirty = true;
        }
    }

    static bool Precedes(Node a, Node b)
    {
        var x = a;
        var y = b;
        while (x.Depth > y.Depth && x._parent is { } up)
            x = up;
        while (y.Depth > x.Depth && y._parent is { } up)
            y = up;
        return x == y ? y != b : Before(x, y);
    }

    void Fill(Node layer, Rect area)
    {
        layer.PctBasis = new Vector2(area.Width, area.Height);
        Arrange(layer, area, Matrix3x2.Identity, Matrix3x2.Identity);
    }

    void PlaceLayer(Node layer, LayerPayload payload, Rect area, bool beforePaint)
    {
        var valid = AnchorRect(layer, payload.Props.Anchor, payload.PointerAt, out var anchor);
        if (valid)
        {
            payload.AnchorRect = anchor;
            payload.HasAnchor = true;
        }
        if (valid != payload.AnchorValid || !payload.Placed)
        {
            payload.AnchorValid = valid;
            if (
                !valid
                && (payload.Props.DismissOn & Dismiss.AnchorHidden) != 0
                && !ExitingLayer(layer)
            )
            {
                if (beforePaint)
                    PostAnchorLost(payload);
                else
                    DismissLayer(payload);
            }
        }
        if (
            beforePaint
            && (!valid || anchor == payload.PlacedAgainst)
            && area == payload.PlacedWithin
        )
            return;

        var target = payload.HasAnchor ? payload.AnchorRect : new Rect(area.X, area.Y, 0f, 0f);
        var rect = Place(layer, payload, target, area.Deflate(payload.Props.CollisionPadding));
        payload.PlacedAgainst = target;
        payload.PlacedWithin = area;
        payload.Placed = true;
        Arrange(layer, rect, Matrix3x2.Identity, Matrix3x2.Identity);
    }

    Rect Place(Node layer, LayerPayload payload, Rect anchor, Rect bounds)
    {
        ref readonly var props = ref payload.Props;
        var mode = props.Placement ?? PlacementMode.BottomStart;
        var (edge, gravity, axis) = PopupPositioner.Rules(mode);
        var target =
            mode is PlacementMode.Pointer or PlacementMode.Absolute ? anchor
            : axis == PopupEdge.Horizontal ? anchor.Inflate(props.SideOffset, 0f)
            : anchor.Inflate(0f, props.SideOffset);

        layer.PctBasis = new Vector2(bounds.Width, bounds.Height);
        var width = props.MatchAnchorWidth
            ? Avail.Exact(AnchorWidth(layer, anchor.Width))
            : Avail.AtMost(bounds.Width);
        var height = Avail.AtMost(bounds.Height);
        var size = Measure(layer, width, height);
        if (axis != PopupEdge.None)
        {
            var vertical = axis == PopupEdge.Vertical;
            var length = vertical ? size.Height : size.Width;
            var room = Room(target, edge, gravity, vertical, bounds);
            if (length > room + Epsilon)
            {
                var otherEdge = Flip(edge, axis);
                var otherGravity = Flip(gravity, axis);
                var other = Room(target, otherEdge, otherGravity, vertical, bounds);
                if (length <= other + Epsilon || other > room)
                {
                    edge = otherEdge;
                    gravity = otherGravity;
                }
                var fit = MathF.Max(room, other);
                if (length > fit + Epsilon && fit > 0f)
                    size = vertical
                        ? Measure(layer, width, Avail.AtMost(fit))
                        : Measure(layer, Avail.AtMost(fit), height);
            }
        }
        return PopupPositioner.Place(size, target, edge, gravity, axis, props.Offset, bounds);
    }

    static float AnchorWidth(Node layer, float width)
    {
        var (min, max) = Limits(layer, horizontal: true);
        return Clamp(width, Definite(min, 0f), max);
    }

    static PopupEdge Flip(PopupEdge edge, PopupEdge axis) =>
        (edge & axis) != 0 ? edge ^ axis : edge;

    static float Room(Rect target, PopupEdge edge, PopupEdge gravity, bool vertical, Rect bounds)
    {
        if (vertical)
        {
            var y =
                (edge & PopupEdge.Top) != 0 ? target.Y
                : (edge & PopupEdge.Bottom) != 0 ? target.Bottom
                : target.Y + target.Height / 2f;
            return (gravity & PopupEdge.Top) != 0 ? y - bounds.Y : bounds.Bottom - y;
        }
        var x =
            (edge & PopupEdge.Left) != 0 ? target.X
            : (edge & PopupEdge.Right) != 0 ? target.Right
            : target.X + target.Width / 2f;
        return (gravity & PopupEdge.Left) != 0 ? x - bounds.X : bounds.Right - x;
    }

    bool AnchorRect(Node layer, in Anchor anchor, Vector2 pointerAt, out Rect rect)
    {
        Node? node;
        switch (anchor.Kind)
        {
            case AnchorKind.View:
                rect = anchor.Area;
                return true;
            case AnchorKind.Pointer:
                rect = new Rect(pointerAt.X, pointerAt.Y, 0f, 0f);
                return true;
            case AnchorKind.Owner:
                node = layer.LayoutParent;
                break;
            default:
                node = anchor.Node.Node;
                break;
        }

        rect = default;
        if (node is null || node.View != this || !Drawn(node))
            return false;
        var local = anchor.Kind == AnchorKind.Within ? anchor.Area : new Rect(FrameSize(node));
        if (!ViewRects(node, local, out var full, out _))
            return false;
        rect = full;
        return true;
    }

    static bool ViewRects(Node node, Rect local, out Rect full, out Rect visible)
    {
        full = local;
        visible = local;
        for (var n = node; ; )
        {
            var toParent = LocalTransform(n);
            full = full.TransformedBy(toParent);
            visible = visible.TransformedBy(toParent);
            if (n.Kind is NodeKind.Layer or NodeKind.Root || n.LayoutParent is not { } parent)
                break;
            if (parent.ScrollApplied != default)
            {
                var scrolled = Matrix3x2.CreateTranslation(-parent.ScrollApplied);
                full = full.TransformedBy(scrolled);
                visible = visible.TransformedBy(scrolled);
            }
            if (
                parent.Layout.Overflow != Overflow.Visible
                && !Clip(ref visible, PaddingBox(parent, FrameSize(parent)))
            )
                return false;
            n = parent;
        }
        return true;
    }

    // A point or a line anchor stays visible on the clip's edge; an area needs some of itself inside.
    static bool Clip(ref Rect visible, Rect clip)
    {
        var left = MathF.Max(visible.X, clip.X);
        var top = MathF.Max(visible.Y, clip.Y);
        var right = MathF.Min(visible.Right, clip.Right);
        var bottom = MathF.Min(visible.Bottom, clip.Bottom);
        var outside = visible.IsEmpty
            ? right < left || bottom < top
            : right <= left || bottom <= top;
        if (outside)
            return false;
        visible = Rect.FromEdges(left, top, right, bottom);
        return true;
    }

    void PostAnchorLost(LayerPayload payload)
    {
        if (payload.AnchorLostPosted)
            return;
        payload.AnchorLostPosted = true;
        Context.Dispatcher.Post(Callback.Of(payload, static p => p.Scope.View?.AnchorLost(p)));
    }

    void AnchorLost(LayerPayload payload)
    {
        payload.AnchorLostPosted = false;
        if (payload.Scope.IsLive && !payload.AnchorValid && LayerShown(payload.Scope.Node))
            DismissLayer(payload);
    }

    // A layer a boundary holds draws with that box, in view space, so what is stacked above the box covers it too.
    void DrawLayers(DrawList list, Node? boundary)
    {
        foreach (var layer in ByTier(topmostFirst: false))
        {
            var payload = PayloadOf(layer);
            if (payload.Boundary != boundary || !Drawn(layer))
                continue;
            if (payload.Bounded)
                list.PushClip(payload.Area, default);
            DrawNode(layer, list);
            if (payload.Bounded)
                list.Pop();
        }
    }

    bool HoldsLayers(Node node)
    {
        if (node.Interaction?.Props.ContainsLayers != true)
            return false;
        for (var i = 0; i < _layers.Count; i++)
        {
            if (PayloadOf(_layers[i]).Boundary == node)
                return true;
        }
        return false;
    }

    void DrawHeldLayers(Node boundary, DrawList list)
    {
        if (!Matrix3x2.Invert(ToView(boundary), out var fromView))
            return;
        list.PushTransform(fromView);
        DrawLayers(list, boundary);
        list.Pop();
    }

    Node? HitLayers(Vector2 point, bool pick = false, Node? boundary = null)
    {
        foreach (var layer in ByTier(topmostFirst: true))
        {
            var payload = PayloadOf(layer);
            if (
                payload.Boundary != boundary
                || (payload.Props.Hit == LayerHit.PassThrough && !pick)
                || !LayerShown(layer)
                || (payload.Bounded && !payload.Area.Contains(point))
            )
                continue;
            if (Hit(layer, point, point, pick) is { } hit)
                return hit;
        }
        return null;
    }

    bool DismissOnPress(PointerState state, MouseButton button, Node? hit)
    {
        var bit = 1 << (int)button;
        state.DismissedButtons &= ~bit;
        var dismissed = false;
        for (var i = _layers.Count - 1; i >= 0; i--)
        {
            var layer = _layers[i];
            var payload = PayloadOf(layer);
            if (!PressDismisses(layer, payload, state.Position, hit))
                continue;
            DismissLayer(payload);
            dismissed = true;
        }
        if (dismissed)
            state.DismissedButtons |= bit;
        return dismissed;
    }

    bool PressDismissesAny(Vector2 at, Node? hit)
    {
        for (var i = _layers.Count - 1; i >= 0; i--)
        {
            if (PressDismisses(_layers[i], PayloadOf(_layers[i]), at, hit))
                return true;
        }
        return false;
    }

    bool PressDismisses(Node layer, LayerPayload payload, Vector2 at, Node? hit) =>
        (payload.Props.DismissOn & Dismiss.OutsidePress) != 0
        && LayerShown(layer)
        && !(payload.Bounded && !payload.Area.Contains(at))
        && !Inside(layer, payload, hit)
        && !UnderModal(layer);

    bool UnderModal(Node layer)
    {
        for (var i = 0; i < _activeModals.Count; i++)
        {
            var scope = _activeModals[i];
            if (
                scope.IsLive
                && Reaches(scope.Node)
                && !scope.Node.IsAncestorOrSelfOf(layer)
                && !layer.IsAncestorOrSelfOf(scope.Node)
                && StacksAbove(scope.Node, layer)
            )
                return true;
        }
        return false;
    }

    static bool ReleaseDismissed(PointerState state, MouseButton button)
    {
        var bit = 1 << (int)button;
        if ((state.DismissedButtons & bit) == 0)
            return false;
        state.DismissedButtons &= ~bit;
        return true;
    }

    static bool Inside(Node layer, LayerPayload payload, Node? hit)
    {
        if (hit is null)
            return false;
        if (payload.Props.DismissExempt.Node is { } exempt && exempt.IsAncestorOrSelfOf(hit))
            return true;
        var content = payload.Props.Content.Node ?? layer;
        var nested = false;
        for (var n = hit; n is not null; n = n._parent)
        {
            if (n == content)
                return true;
            if (n == layer)
                return nested;
            if (n.Kind == NodeKind.Layer)
                nested = true;
        }
        return false;
    }

    internal bool DismissTopmostLayer()
    {
        foreach (var layer in ByTier(topmostFirst: true))
        {
            var payload = PayloadOf(layer);
            if (
                (payload.Props.DismissOn & Dismiss.Escape) == 0
                || !LayerShown(layer)
                || !Reaches(layer)
            )
                continue;
            DismissLayer(payload);
            return true;
        }
        return false;
    }

    Node? KeyParent(Node node, Key key) =>
        key == Key.Escape
        && node.Kind == NodeKind.Layer
        && (PayloadOf(node).Props.DismissOn & Dismiss.Escape) != 0
        && Drawn(node)
            ? null
            : node._parent;

    static void DismissLayer(LayerPayload payload) => payload.Props.OnDismiss.Invoke();

    struct LayersByTier
    {
        readonly UiView _view;
        readonly bool _down;
        int _tier;
        int _index;

        public LayersByTier(UiView view, bool topmostFirst)
        {
            _view = view;
            _down = topmostFirst;
            _tier = topmostFirst ? (int)LayerTier.Tooltip : 0;
            _index = topmostFirst ? view._layers.Count : -1;
        }

        public readonly Node Current => _view._layers[_index];

        public readonly LayersByTier GetEnumerator() => this;

        public bool MoveNext()
        {
            var layers = _view._layers.AsSpan();
            while (_tier is >= 0 and <= (int)LayerTier.Tooltip)
            {
                _index += _down ? -1 : 1;
                if (_index < 0 || _index >= layers.Length)
                {
                    _tier += _down ? -1 : 1;
                    _index = _down ? layers.Length : -1;
                    continue;
                }
                if ((int)PayloadOf(layers[_index]).Props.Tier == _tier)
                    return true;
            }
            return false;
        }
    }
}
