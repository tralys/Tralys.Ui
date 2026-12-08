namespace Tralys.Ui;

public sealed partial class UiView
{
    Node? _rowBarrier;

    internal readonly SpareStack<Dictionary<UiKey, Node>> RowKeys = new();

    RowsScope Rows(Node list)
    {
        var outer = _rowBarrier;
        _rowBarrier = list;
        return new RowsScope(this, outer);
    }

    Size ListMeasured(Node node, Avail width, Avail height)
    {
        using var rows = Rows(node);
        return node.PayloadOf<ListPayload>().Measure(width, height);
    }

    void ListArranged(Node node, Size size)
    {
        bool remeasure;
        using (Rows(node))
            remeasure = node.PayloadOf<ListPayload>().Arrange(size);
        if (remeasure)
            InvalidateMeasure(node);
    }

    readonly ref struct RowsScope(UiView view, Node? outer)
    {
        public void Dispose() => view._rowBarrier = outer;
    }

    internal Node MountRow(
        Node list,
        ComponentHost host,
        ComponentHost? caller,
        string file,
        int line,
        UiKey key
    )
    {
        var node = RentNode(NodeKind.Component);
        node.Site = new CallSite(file, line, key, 0);
        list.InsertAfter(list._last, node);
        Mounted(node);
        node.Host = host;
        host.PassesPlacement = true;
        host.Mounted(this, node, caller);
        host.Dirty = true;
        return node;
    }

    internal void RenderRow(Node list, Node row)
    {
        Builder.Render(row.HostOf<ComponentHost>(), fromCaller: true);
        ResolveEnv(row, list.Env, force: false);
    }

    internal void RetireRow(Node row)
    {
        Departed(row);
        Retire(row);
        row.SpareRow = true;
        row.Place = new Placement { Collapsed = true };
        TreeStamp++;
        _compositeDirty = true;
    }

    void Retire(Node node)
    {
        node.Expire();
        node.MeasurePending = false;
        node.Payload?.Retired(this);
        if (node.Host is { } host)
        {
            var caller = host.Caller;
            host.Unmounted();
            host.Caller = caller;
        }
        if (node.Hooks is { } hooks)
        {
            ref var items = ref hooks.Items;
            for (var i = items.Count - 1; i >= 0; i--)
            {
                if (items[i] is ModelHook model)
                {
                    model.Recycle();
                    continue;
                }
                items[i].Discard();
                items.RemoveAt(i);
            }
        }
        node.RowFocusable = false;
        node.SetRowSelected(false);
        for (var child = node._first; child is not null; child = child._next)
            Retire(child);
    }

    internal void ReuseRow(Node row, UiKey key, ComponentHost? caller)
    {
        row.SpareRow = false;
        row.Place = default;
        row.Site = row.Site.WithKey(key);
        Reuse(row, caller);
        row.HostOf<ComponentHost>().Caller = caller;
        TreeStamp++;
        _compositeDirty = true;
    }

    void Reuse(Node node, ComponentHost? caller)
    {
        node.Expire();
        if (node.Host is { } host)
        {
            host.Mounted(this, node, host.Caller ?? caller);
            host.Dirty = true;
        }
        for (var child = node._first; child is not null; child = child._next)
            Reuse(child, caller);
    }

    internal void HandFocus(Node node, bool visible)
    {
        if (CanFocus(node))
            MoveFocus(node, FocusCause.Code, visible);
    }

    internal UiKey FocusedRow(Node list)
    {
        var focused = Focused;
        for (var n = focused; n is not null; n = n._parent)
        {
            if (n._parent == list)
                return !n.SpareRow && n.Host?.Root == focused ? n.Site.Key : default;
        }
        return default;
    }
}
