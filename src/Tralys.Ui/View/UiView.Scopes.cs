namespace Tralys.Ui;

public sealed partial class UiView
{
    ValueList<FocusScope> _modalBoxes;
    ValueList<FocusScope> _activeModals;
    ValueList<FocusScope> _entering;
    SharedList<Held<Node>> _returnAncestors;
    FocusReturn _return;
    bool _layersInactive;

    internal void ModalWritten(Node node)
    {
        for (var i = 0; i < _modalBoxes.Count; i++)
        {
            var known = _modalBoxes[i];
            if (known.Holds(node))
                return;
        }
        var scope = Pool.Rent<FocusScope>();
        scope.Init(this, node, null);
        _modalBoxes.Add(scope);
    }

    internal Node FocusScopeRoot()
    {
        for (var n = Focused; n is not null; n = n._parent)
        {
            if (HoldingScope(n) is not null)
                return n;
        }
        return TopmostModal() ?? _root;
    }

    internal Node? CommandTarget()
    {
        if (Focused is { Payload: IEditCommandTarget })
            return Focused;
        for (var n = Focused; n is not null; n = n._parent)
        {
            if (n.Kind != NodeKind.Layer)
                continue;
            var scope = PayloadOf(n).Scope;
            if (scope.Opener.Item is { Payload: IEditCommandTarget } opener)
                return opener;
        }
        return null;
    }

    internal void LayersWindowFocus(bool active)
    {
        _layersInactive = !active;
        if (active)
            CheckFocusOutside();
    }

    Node? TopmostModal() => TopmostScope()?.Node;

    FocusScope? TopmostScope()
    {
        FocusScope? top = null;
        for (var i = 0; i < _activeModals.Count; i++)
        {
            var scope = _activeModals[i];
            if (
                scope.IsLive
                && Reaches(scope.Node)
                && (top is not { Node: { } above } || StacksAbove(scope.Node, above))
            )
                top = scope;
        }
        return top;
    }

    bool Covered(FocusScope scope)
    {
        if (!scope.IsLive)
            return false;
        for (var i = 0; i < _activeModals.Count; i++)
        {
            var other = _activeModals[i];
            if (
                other != scope
                && other.IsLive
                && Reaches(other.Node)
                && StacksAbove(other.Node, scope.Node)
            )
                return true;
        }
        return false;
    }

    static bool StacksAbove(Node a, Node b)
    {
        var over = LayerOf(a);
        var under = LayerOf(b);
        if (over == under)
            return Precedes(b, a);
        if (over is null || under is null)
            return under is null;
        var tier = PayloadOf(over).Props.Tier;
        var other = PayloadOf(under).Props.Tier;
        return tier != other ? tier > other : Precedes(under, over);
    }

    static Node? LayerOf(Node node)
    {
        for (var n = node; n is not null; n = n._parent)
        {
            if (n.Kind == NodeKind.Layer)
                return n;
        }
        return null;
    }

    Node? KeyScopeRoot()
    {
        if (TopmostModal() is { } modal)
            return modal;
        foreach (var layer in ByTier(topmostFirst: true))
        {
            if (
                PayloadOf(layer).Props.Hit == LayerHit.Content
                && LayerShown(layer)
                && Reaches(layer)
            )
                return layer;
        }
        return null;
    }

    FocusScope? HoldingScope(Node node)
    {
        if (node.Kind == NodeKind.Layer)
            return PayloadOf(node).Scope;
        if (node.Interaction?.Props.Modal != true)
            return null;
        for (var i = 0; i < _activeModals.Count; i++)
        {
            var scope = _activeModals[i];
            if (scope.Node == node && scope.Layer is null && scope.IsLive)
                return scope;
        }
        return null;
    }

    bool InFocusScope(Node node)
    {
        for (var n = node; n is not null; n = n._parent)
        {
            if (HoldingScope(n) is not null)
                return true;
        }
        return false;
    }

    internal bool FocusInside(Node node) =>
        Focused is { } focused && node.IsAncestorOrSelfOf(focused);

    internal Node? FirstStop(Node within) =>
        IsStop(within) && CanFocus(within) ? within : FirstIn(within, within);

    internal Node? LastStop(Node within) =>
        LastIn(within, within) ?? (IsStop(within) && CanFocus(within) ? within : null);

    void SyncScopes()
    {
        for (var i = 0; i < _modalBoxes.Count; i++)
        {
            var scope = _modalBoxes[i];
            var node = scope.IsLive ? scope.Node : null;
            var modal = node?.Interaction?.Props.Modal == true;
            SyncModal(scope, node is not null && modal && Drawn(node), live: node is not null);
            if (modal)
                continue;
            _modalBoxes.RemoveAt(i--);
            scope.Retire();
        }

        for (var i = 0; i < _layers.Count; i++)
        {
            var layer = _layers[i];
            var payload = PayloadOf(layer);
            var scope = payload.Scope;
            var shown = LayerShown(layer);
            SyncModal(scope, shown && layer.Interaction?.Props.Modal == true, live: true);
            if (shown != scope.Shown)
            {
                scope.Shown = shown;
                scope.AutoFocusPending = shown && payload.Props.AutoFocus;
                if (!shown && FocusInside(layer))
                    ReturnFocus(scope);
                if (shown && payload.Props.Hit == LayerHit.Content)
                    OnInputLayerShowing.Invoke(layer);
            }
            // Content that has nothing to focus yet, such as a render that threw, may have a stop once it renders.
            if (scope.AutoFocusPending)
                scope.AutoFocusPending = !FocusInside(layer) && !AutoFocus(layer, payload);
        }
    }

    void SyncModal(FocusScope scope, bool active, bool live)
    {
        if (active == scope.Active)
            return;
        scope.Active = active;
        _scopeActions.Changed();
        if (active)
        {
            Activate(scope);
            return;
        }
        _activeModals.RemoveAt(_activeModals.IndexOf(scope));
        if (live && scope.Layer is null && scope.Node is { } node && FocusInside(node))
            ReturnFocus(scope);
    }

    void Activate(FocusScope scope)
    {
        _activeModals.Add(scope);
        scope.Beneath = Covered(scope);
        if (!scope.Beneath)
            TakeFocus(scope);
        if (scope.EnterPending)
            return;
        scope.EnterPending = true;
        _entering.Add(scope);
    }

    void TakeFocus(FocusScope scope)
    {
        if (Focused is { } focused && scope.Node is { } node && !node.IsAncestorOrSelfOf(focused))
        {
            scope.Opened(focused);
            MoveFocus(null, FocusCause.Code, visible: false);
        }
    }

    void EnterModals()
    {
        var kept = 0;
        for (var i = 0; i < _entering.Count; i++)
        {
            var scope = _entering[i];
            if (!scope.EnterPending)
                continue;
            if (!scope.Active || !scope.IsLive || FocusInside(scope.Node))
            {
                scope.EnterPending = scope.Beneath = false;
                continue;
            }
            if (Covered(scope))
            {
                _entering[kept++] = scope;
                continue;
            }
            if (scope.Beneath)
            {
                scope.Beneath = false;
                TakeFocus(scope);
            }
            if (FirstStop(scope.Node) is not { } first)
            {
                _entering[kept++] = scope;
                continue;
            }
            scope.EnterPending = false;
            MoveFocus(first, FocusCause.Code, _keyboardLast);
        }
        _entering.Truncate(kept);
    }

    bool AutoFocus(Node layer, LayerPayload payload)
    {
        var content = payload.Props.Content.Node ?? layer;
        if (FirstStop(content) is not { } first)
            return false;
        Focus(first, FocusCause.Code, visible: false);
        return true;
    }

    bool DeferFocus(Node node)
    {
        var deferred = false;
        for (var n = Focused; n is not null; n = n._parent)
        {
            if (HoldingScope(n) is not { } scope)
                continue;
            if (n.IsAncestorOrSelfOf(node))
                break;
            scope.Deferred = new Held<Node>(node);
            deferred = true;
        }
        return deferred;
    }

    void FocusMoved()
    {
        _return = default;
        _returnAncestors.Release();
        CheckFocusOutside();
    }

    void CheckFocusOutside()
    {
        if (_layersInactive)
            return;
        for (var i = _layers.Count - 1; i >= 0; i--)
        {
            var layer = _layers[i];
            var payload = PayloadOf(layer);
            var within = layer._parent is { } owner && FocusInside(owner);
            var left = payload.FocusWithinOwner && !within;
            payload.FocusWithinOwner = within;
            if (left && (payload.Props.DismissOn & Dismiss.FocusOutside) != 0 && LayerShown(layer))
                DismissLayer(payload);
        }
    }

    // The tree still holds as a node leaves; what focus returns to is chosen once it has gone.
    void FocusDeparting(Node departing, Node focused)
    {
        FocusScope? outermost = null;
        for (var n = focused; n is not null; n = n._parent)
        {
            if (HoldingScope(n) is { } scope)
                outermost = scope;
            if (n == departing)
                break;
        }
        _return.Pending = outermost is not null;
        if (outermost is not null)
            Snapshot(outermost);
    }

    bool ReturnDeparted()
    {
        if (!_return.Pending)
            return false;
        _return.Pending = false;
        MoveFocus(PickReturn(), FocusCause.Code, _keyboardLast);
        return true;
    }

    void ReturnFocus(FocusScope scope)
    {
        Snapshot(scope);
        _return.Pending = false;
        MoveFocus(PickReturn(), FocusCause.Code, _keyboardLast);
    }

    void Snapshot(FocusScope scope)
    {
        _return.Restore = scope.Layer?.Props.RestoreFocus ?? true;
        _return.Deferred = scope.Deferred;
        _returnAncestors.Clear();
        if (!scope.Opener.IsEmpty)
        {
            _return.Opener = scope.Opener;
            for (var i = 0; i < scope.OpenerAncestors.Count; i++)
                _returnAncestors.Add(scope.OpenerAncestors[i]);
            return;
        }
        var owner = scope.Node?._parent;
        _return.Opener = new Held<Node>(owner);
        FocusScope.SnapshotAncestors(owner, ref _returnAncestors);
    }

    Node? PickReturn()
    {
        Node? target = null;
        if (_return.Restore && Returnable(_return.Opener) is { } opener)
            target = opener;
        else if (Returnable(_return.Deferred) is { } deferred)
            target = deferred;
        else
        {
            for (var i = 0; i < _returnAncestors.Count && target is null; i++)
                target = Returnable(_returnAncestors[i]);
        }
        _return = default;
        _returnAncestors.Release();
        return target is null ? null : Trapped(target);
    }

    Node Trapped(Node target)
    {
        if (
            TopmostScope() is not { Node: { } modal } scope
            || modal.IsAncestorOrSelfOf(target)
            || FirstStop(modal) is not { } first
        )
            return target;
        // A modal that took the focus once keeps the opener it took then.
        if (scope.Beneath)
        {
            scope.Beneath = false;
            scope.Opened(target);
        }
        return first;
    }

    Node? Returnable(Held<Node> held) => held.Item is { } node && CanFocus(node) ? node : null;

    struct FocusReturn
    {
        public bool Pending;
        public bool Restore;
        public Held<Node> Opener;
        public Held<Node> Deferred;
    }
}
