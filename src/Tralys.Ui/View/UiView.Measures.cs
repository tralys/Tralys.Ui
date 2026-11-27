namespace Tralys.Ui;

public sealed partial class UiView
{
    ValueList<PendingMeasure> _pendingMeasures;
    int _measuring;

    MeasuringScope Measuring()
    {
        _measuring++;
        return new MeasuringScope(this);
    }

    // Outside layout a change keeps its ancestors' measures until layout finds the sizes they read have moved.
    bool Deferring => _measuring == 0 && _rowBarrier is null;

    // A node's size feeds its parent's measure even when the node is a layout root.
    internal void InvalidateSize(Node node)
    {
        node.ClearCache();
        var parent = node.Kind is NodeKind.Layer or NodeKind.Root ? null : Measured(node._parent);
        if (!Deferring)
        {
            node.Dirty |= Dirty.Layout;
            InvalidateMeasure(parent ?? node);
            return;
        }
        MarkLayoutUp(node, measure: true);
        if (parent is not null)
            Hold(parent);
    }

    void ContentChanged(Node node)
    {
        if (Measured(node) is not { } changed)
            return;
        MarkLayoutUp(changed, measure: true);
        Hold(changed);
    }

    // A span's text is read by its paragraph, not measured on its own.
    static Node? Measured(Node? node)
    {
        for (var n = node; n is not null; n = n._parent)
        {
            if (!n.IsTransparent && n.Kind != NodeKind.Span)
                return n;
        }
        return null;
    }

    // A measure stops at a layer and at the list whose rows it is in; an arrange goes on to the root, which idleness reads.
    void MarkLayoutUp(Node node, bool measure)
    {
        for (var n = node; n is not null; n = n._parent)
        {
            if (measure && n == _rowBarrier)
                return;
            if (n.IsTransparent)
                continue;
            if ((n.Dirty & Dirty.Layout) != 0 && n != node)
                return;
            n.Dirty |= Dirty.Layout;
            if (measure && n.Kind == NodeKind.Layer)
                return;
        }
    }

    void Hold(Node node)
    {
        if (node.MeasurePending || !node.MeasuresHeld)
            return;
        node.MeasurePending = true;
        _pendingMeasures.Add(new PendingMeasure(new Held<Node>(node), node.TakeCache()));
    }

    // Deepest first, so a node is measured again only after every change below it has settled.
    void SettleMeasures()
    {
        if (_pendingMeasures.Count == 0)
            return;
        using var measuring = Measuring();
        while (_pendingMeasures.Count > 0)
        {
            var deepest = -1;
            for (var i = 0; i < _pendingMeasures.Count; i++)
                deepest = Math.Max(deepest, _pendingMeasures[i].Node.Item?.Depth ?? -1);
            for (var i = _pendingMeasures.Count - 1; i >= 0; i--)
            {
                var pending = _pendingMeasures[i];
                var node = pending.Node.Item;
                if ((node?.Depth ?? -1) != deepest)
                    continue;
                _pendingMeasures.RemoveAtSwap(i);
                if (node is null)
                    continue;
                node.MeasurePending = false;
                if (
                    !node.IsMounted
                    || node.Kind is NodeKind.Layer or NodeKind.Root
                    || !Moved(node, pending.Cache)
                )
                    continue;
                if (Measured(node._parent) is { } parent)
                    Hold(parent);
            }
        }
    }

    bool Moved(Node node, in Node.MeasureCache cache)
    {
        if (cache.Evicted || cache.Baselined)
            return true;
        var basis = node.PctBasis;
        var moved = false;
        for (var i = 0; i < cache.Count && !moved; i++)
        {
            var entry = cache.Entries[i];
            node.PctBasis = entry.Basis;
            moved = CachedContent(node, entry.Width, entry.Height) != entry.Size;
        }
        node.PctBasis = basis;
        return moved;
    }

    record struct PendingMeasure(Held<Node> Node, Node.MeasureCache Cache);

    readonly ref struct MeasuringScope(UiView view)
    {
        public void Dispose() => view._measuring--;
    }
}
