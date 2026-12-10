using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

[FramePath]
internal sealed class Builder
{
    const int MaxRendersPerUpdate = 16;

    internal readonly UiView View;
    readonly SpareStack<Dictionary<CallSite, Node>> _maps = new();
    readonly SpareStack<List<Node>> _orders = new();
    ValueList<Frame> _frames;
    ValueList<HookFrame> _hookFrames;
    int _faultDepth = int.MaxValue;
    int _hookFaultDepth = int.MaxValue;
    internal bool Aborting;
    internal ComponentHost? CurrentHost;

    internal Builder(UiView view) => View = view;

    internal bool Discarding =>
        _frames.Count > 0 && _frames[_frames.Count - 1].Mode == FrameMode.Discard;

    internal Node OpenNode => _frames[_frames.Count - 1].Parent;

    internal int FrameDepth => _frames.Count;

    internal int HookDepth => _hookFrames.Count;

    internal void Reset()
    {
        while (_frames.Count > 0)
        {
            ref var frame = ref _frames[_frames.Count - 1];
            ReturnMap(ref frame);
            _frames.Truncate(_frames.Count - 1);
        }
        _hookFrames.Clear();
        _faultDepth = _hookFaultDepth = int.MaxValue;
        Aborting = false;
        CurrentHost = null;
    }

    internal void Push(Node node) => _frames.Add(new Frame { Parent = node });

    internal void PushDiscard() =>
        _frames.Add(new Frame { Parent = OpenNode, Mode = FrameMode.Discard });

    internal void Close(int depth, int hookDepth)
    {
        while (_frames.Count > depth)
        {
            var index = _frames.Count - 1;
            ref var frame = ref _frames[index];
            if (frame.Mode == FrameMode.Normal && !Aborting && index < _faultDepth)
                UnmountAfter(ref frame);
            ReturnMap(ref frame);
            _frames.Truncate(index);
        }

        while (_hookFrames.Count > hookDepth)
        {
            var index = _hookFrames.Count - 1;
            var frame = _hookFrames[index];
            if (!Aborting && index < _hookFaultDepth && frame.Owner.Hooks is { } hooks)
                hooks.DiscardFrom(frame.Cursor);
            _hookFrames.Truncate(index);
        }
    }

    void UnmountAfter(ref Frame frame)
    {
        var parent = frame.Parent;
        var node = frame.Prev is null ? parent._first : frame.Prev._next;
        while (node is not null)
        {
            var next = node._next;
            if (!node.Exiting && !View.BeginExit(node))
                View.Unmount(node);
            node = next;
        }
        if (frame.Order is { } order)
            KeepExitingInPlace(parent, frame.SlowStart, order);
    }

    // Moves can carry claimed nodes past one that then exits; it goes back after its nearest earlier survivor.
    void KeepExitingInPlace(Node parent, Node? start, List<Node> order)
    {
        for (var i = 0; i < order.Count; i++)
        {
            var node = order[i];
            if (!node.Exiting || node._parent != parent)
                continue;
            var anchor = start;
            for (var j = i - 1; j >= 0; j--)
            {
                if (order[j]._parent == parent)
                {
                    anchor = order[j];
                    break;
                }
            }
            if (node._prev == anchor)
                continue;
            parent.Unlink(node);
            parent.InsertAfter(anchor, node);
            View.ChildrenChanged(parent);
        }
    }

    static Node? SkipExiting(Node? node)
    {
        while (node is { Exiting: true })
            node = node._next;
        return node;
    }

    static Node? LivePrevious(Node node)
    {
        var previous = node._prev;
        while (previous is { Exiting: true })
            previous = previous._prev;
        return previous;
    }

    void ReturnMap(ref Frame frame)
    {
        if (frame.Order is { } order)
        {
            order.Clear();
            _orders.Return(order);
            frame.Order = null;
        }
        if (frame.Map is null)
            return;
        frame.Map.Clear();
        _maps.Return(frame.Map);
        frame.Map = null;
    }

    internal Node Claim(
        NodeKind kind,
        Type? type,
        UiKey key,
        string file,
        int line,
        out bool mounted
    )
    {
        if (CurrentHost is not null)
            UserCode.CountReentry();
        ref var frame = ref _frames[_frames.Count - 1];
#if DEBUG
        if (frame.Mode == FrameMode.Outlet && CurrentHost is { } host)
            throw Faults.InChildren(host.ComponentType, file, line);
#endif
        mounted = false;
        Node node;
        if (frame.Map is { } map)
            node = ClaimSlow(ref frame, map, kind, type, key, file, line, out mounted);
        else
        {
            var cursor = SkipExiting(frame.Prev is null ? frame.Parent._first : frame.Prev._next);
            if (cursor is null)
                node = Mount(
                    ref frame,
                    kind,
                    type,
                    new CallSite(file, line, key, Occurrence(ref frame, key, file, line)),
                    out mounted
                );
            else if (cursor.Site.Is(file, line, key) && Matches(cursor, kind, type))
                node = cursor;
            else
                node = ClaimSlow(
                    ref frame,
                    EnterSlow(ref frame, cursor),
                    kind,
                    type,
                    key,
                    file,
                    line,
                    out mounted
                );
        }

        frame.Prev = node;
        if (!node.IsTransparent)
            AssignRoot(node);
        return node;
    }

    Node ClaimSlow(
        ref Frame frame,
        Dictionary<CallSite, Node> map,
        NodeKind kind,
        Type? type,
        UiKey key,
        string file,
        int line,
        out bool mounted
    )
    {
        var occurrence = Occurrence(ref frame, key, file, line);
#if DEBUG
        if (key.IsKeyed && occurrence == 0 && HasClaimed(ref frame, key, file, line))
            throw Faults.DuplicateKey(key, file, line);
#endif
        var site = new CallSite(file, line, key, occurrence);
        if (!map.Remove(site, out var hit))
            return Mount(ref frame, kind, type, site, out mounted);
        if (!Matches(hit, kind, type))
        {
            View.Unmount(hit);
            return Mount(ref frame, kind, type, site, out mounted);
        }
        mounted = false;
        if (LivePrevious(hit) != frame.Prev)
        {
            frame.Parent.Unlink(hit);
            frame.Parent.InsertAfter(frame.Prev, hit);
            View.ChildrenChanged(frame.Parent);
        }
        return hit;
    }

    static bool Matches(Node node, NodeKind kind, Type? type) =>
        node.Kind == kind && (kind != NodeKind.Component || node.Host?.ComponentType == type);

    static int Occurrence(ref Frame frame, UiKey key, string file, int line)
    {
        if (key.IsKeyed)
            return 0;
        var count = 0;
        for (var n = frame.Prev; n is not null; n = n._prev)
        {
            if (!n.Exiting && n.Site.IsUnkeyedAt(file, line))
                count++;
        }
        return count;
    }

#if DEBUG
    static bool HasClaimed(ref Frame frame, UiKey key, string file, int line)
    {
        for (var n = frame.Prev; n is not null; n = n._prev)
        {
            if (!n.Exiting && n.Site.Is(file, line, key))
                return true;
        }
        return false;
    }
#endif

    Dictionary<CallSite, Node> EnterSlow(ref Frame frame, Node cursor)
    {
        var map = _maps.Rent();
        var start = frame.Prev is null ? frame.Parent._first : frame.Prev._next;
        List<Node>? order = null;
        for (var n = start; n is not null; n = n._next)
        {
            if (!n.Exiting)
                map.TryAdd(n.Site, n);
            if (order is null && (n.Exiting || UiView.PresenceOf(n) is not null))
            {
                order = _orders.Rent();
                for (var m = start; m is not null && m != n; m = m._next)
                    order.Add(m);
            }
            order?.Add(n);
        }
        frame.Map = map;
        frame.Order = order;
        frame.SlowStart = frame.Prev;
        return map;
    }

    Node Mount(ref Frame frame, NodeKind kind, Type? type, in CallSite site, out bool mounted)
    {
        if (
            kind is NodeKind.Component or NodeKind.Layer
            && View.Revive(frame.Parent, frame.Prev, kind, type, site) is { } revived
        )
        {
            mounted = false;
            return revived;
        }
        var node = View.RentNode(kind);
        node.Site = site;
        frame.Parent.InsertAfter(frame.Prev, node);
        View.Mounted(node);
        mounted = true;
        return node;
    }

    void AssignRoot(Node node)
    {
        for (var p = node._parent; p is not null && p.IsTransparent; p = p._parent)
        {
            if (p.Host is not { } host)
                continue;
            if (host.RootAssigned)
            {
                if (host.Root == node)
                    continue;
                break;
            }
            host.RootAssigned = true;
            host.Root = node;
        }
    }

    internal static Placement EffectivePlacement(Node node, in Placement own)
    {
        ComponentHost? outermost = null;
        for (var p = node._parent; p is not null && p.IsTransparent; p = p._parent)
        {
            if (p.Host is not { } host)
                continue;
            if (host.Root != node || host.PassesPlacement)
                break;
            outermost = host;
        }
        if (outermost is null)
            return own;
        if (node.Kind == NodeKind.Layer)
        {
#if DEBUG
            if (outermost.Placement with { Id = null } != default)
                throw Faults.PlacementOnLayer(outermost.ComponentType);
            if (outermost.Placement.Id is not null && own.Id is not null)
                throw Faults.PlacementOnRoot(outermost.ComponentType);
#endif
            return own.Id is not null ? own : new Placement { Id = outermost.Placement.Id };
        }
#if DEBUG
        if (own != default)
            throw Faults.PlacementOnRoot(outermost.ComponentType);
#endif
        return outermost.Placement;
    }

    internal ComponentHost<TProps>? Component<TComponent, TProps>(
        in TProps props,
        in Placement place,
        UiKey key,
        string file,
        int line
    )
        where TComponent : Component<TProps>, new()
        where TProps : struct, IEquatable<TProps>
    {
        if (Discarding)
            return null;

        var node = Claim(NodeKind.Component, typeof(TComponent), key, file, line, out _);
        if (node.Host is not ComponentHost<TProps> host)
        {
            host = ComponentHost<TProps>.Rent<TComponent>();
            host.Placement = place;
            host.PassesPlacement = typeof(TComponent) == typeof(RootComponent);
            node.Host = host;
            host.Mounted(View, node, CurrentHost);
            // After the singleton: making it runs the initializer or static constructor registering the props shape.
            host.Store(props);
            Render(host, fromCaller: true);
            return host;
        }

        if (!host.Placement.Equals(place))
        {
            host.Placement = place;
            if (host.Root is { } root)
                View.WritePlacement(root, default);
        }

        if (host.Dirty || !host.Value.Equals(props))
        {
            host.Store(props);
            Render(host, fromCaller: true);
        }
        else
        {
            if (host.Outlet is { IsTransparent: true, IsMounted: true } outlet)
                ReleaseOutletRoots(outlet, host.Node);
            if (host.Root is { } root)
                AssignRoot(root);
        }
        return host;
    }

    // A root the caller's children gave is assigned again by their block, which runs next.
    static void ReleaseOutletRoots(Node outlet, Node? top)
    {
        for (var p = outlet; p is { IsTransparent: true }; p = p._parent)
        {
            if (p.Host is { } host)
            {
                if (host.Root is { } root && !outlet.IsAncestorOrSelfOf(root))
                    return;
                host.RootAssigned = false;
                host.Root = null;
            }
            if (p == top)
                return;
        }
    }

    internal void Render(ComponentHost host, bool fromCaller)
    {
        if (!host.IsMounted)
            return;
        var view = View;
        if (host.RenderStamp != view.UpdateStamp)
        {
            host.RenderStamp = view.UpdateStamp;
            host.Renders = 0;
        }
        if (++host.Renders > MaxRendersPerUpdate)
        {
#if DEBUG
            throw Faults.TooManyRenders(host.ComponentType, MaxRendersPerUpdate);
#else
            view.Defer(host);
            return;
#endif
        }

        host.Dirty = false;
        view.CountRender(host);
        var frameDepth = _frames.Count;
        var hookDepth = _hookFrames.Count;
        _frames.Add(new Frame { Parent = host.Node });
        _hookFrames.Add(new HookFrame { Owner = host.Node });
        var previous = CurrentHost;
        CurrentHost = host;
        var oldRoot = host.Root;
        host.RootAssigned = false;
        host.Outlet = null;
        var envReads = host.EnvReads;
        var stateReads = host.StateReads;
        var usedKeys = host.UsedKeys;
        host.EnvReads = EnvReads.None;
        host.StateReads = InputStates.None;
        host.UsedKeys = default;
        for (var i = 0; i < host.Provided.Count; i++)
            host.Provided[i].Touched = false;
        var wake = host.WakeAt;
        host.WakeAt = long.MaxValue;

        var completed = false;
        var faulted = false;
        var tracking = Observation.Track(host);
        try
        {
            UserCode.CountRetried();
            host.Invoke(new Ui(this));
            completed = true;
        }
        catch (Exception fault) when (ClaimFault(frameDepth, hookDepth))
        {
            faulted = true;
            view.Faulted(host);
            if (!UserCode.Claim(fault))
            {
                Aborting = true;
                throw;
            }
        }
        finally
        {
            tracking.Complete(keepDropped: !completed);
            if (!completed)
            {
                host.WakeAt = Math.Min(host.WakeAt, wake);
                KeepReads(host, envReads, stateReads, usedKeys);
            }
            usedKeys.Release();
            if (host.WakeAt != wake)
                view.Context.ClockMoved(host);
            Close(frameDepth, hookDepth);
            if (!completed)
                host.Outlet = host.PreviousOutlet = KeptOutlet(host);
            if (_faultDepth == frameDepth)
                _faultDepth = _hookFaultDepth = int.MaxValue;
            CurrentHost = previous;
            if (!completed && !faulted && Aborting)
                host.Invalidate();
        }

        if (completed)
            Finish(host, oldRoot, fromCaller);
    }

    bool ClaimFault(int frameDepth, int hookDepth)
    {
        if (Aborting)
            return false;
        _faultDepth = frameDepth;
        _hookFaultDepth = hookDepth;
        return true;
    }

    static void KeepReads(
        ComponentHost host,
        EnvReads envReads,
        InputStates stateReads,
        in SharedList<object> usedKeys
    )
    {
        host.EnvReads |= envReads;
        host.StateReads |= stateReads;
        for (var i = 0; i < usedKeys.Count; i++)
        {
            if (host.UsedKeys.IndexOf(usedKeys[i]) < 0)
                host.UsedKeys.Add(usedKeys[i]);
        }
    }

    // A faulted render can drop the outlet it kept, and a dropped node goes back to the pool.
    static Node? KeptOutlet(ComponentHost host)
    {
        for (var node = host.PreviousOutlet; node is not null; node = node._parent)
        {
            if (node == host.Node)
                return host.PreviousOutlet;
            if (!node.IsMounted || node.Exiting)
                return null;
        }
        return null;
    }

    void Finish(ComponentHost host, Node? oldRoot, bool fromCaller)
    {
        if (!host.RootAssigned)
            host.Root = null;

        for (var i = host.Provided.Count - 1; i >= 0; i--)
        {
            var entry = host.Provided[i];
            if (entry.Touched)
                continue;
            host.Provided.RemoveAt(i);
            entry.Withdraw();
        }

        if (host.Faulted)
            View.Unfaulted(host);

        if (host.Outlet != host.PreviousOutlet)
        {
            host.PreviousOutlet = host.Outlet;
            if (!fromCaller && host.Outlet is not null)
                host.Caller?.Invalidate();
        }

        if (!fromCaller && host.Root != oldRoot && host.Node is { } node)
            OwnerOf(node)?.Invalidate();

        for (var i = 0; i < host.PendingHooks.Count; i++)
            host.PendingHooks[i].Item?.Completed(View);
        host.PendingHooks.Release();
    }

    static ComponentHost? OwnerOf(Node node)
    {
        for (var p = node._parent; p is not null && p.IsTransparent; p = p._parent)
        {
            if (p.Host is { } host)
                return host;
        }
        return null;
    }

    internal void Children()
    {
        if (Discarding || CurrentHost is not { } host)
            return;
        ref var frame = ref _frames[_frames.Count - 1];
#if DEBUG
        if (frame.Prev is { } own)
            throw Faults.InChildren(host.ComponentType, own.Site.File, own.Site.Line);
#endif
        frame.Mode = FrameMode.Outlet;
        host.Outlet = frame.Parent;
    }

    internal THook UseHook<THook>(UiKey key, string file, int line, out bool created)
        where THook : Hook, new()
    {
        if (CurrentHost is not null)
            UserCode.CountReentry();
        ref var frame = ref _hookFrames[_hookFrames.Count - 1];
        var list = frame.Owner.Hooks ??= Pool.Rent<HookList>();
        ref var items = ref list.Items;
        var at = frame.Cursor;
        created = false;
        if (at < items.Count)
        {
            var next = items[at];
            if (next.Site.Is(file, line, key) && next is THook typed)
            {
                frame.Cursor++;
                return typed;
            }
        }

        var occurrence = 0;
        if (!key.IsKeyed)
        {
            for (var i = 0; i < at; i++)
            {
                if (items[i].Site.IsUnkeyedAt(file, line))
                    occurrence++;
            }
        }

        var site = new CallSite(file, line, key, occurrence);
        for (var i = at + 1; i < items.Count; i++)
        {
            var candidate = items[i];
            if (!candidate.Site.Equals(site))
                continue;
            if (candidate is THook typed)
            {
                items.Move(i, at);
                frame.Cursor++;
                return typed;
            }
            candidate.Discard();
            items.RemoveAt(i);
            break;
        }

        var hook = Pool.Rent<THook>();
        hook.Site = site;
        items.Insert(at, hook);
        frame.Cursor++;
        created = true;
        return hook;
    }

    internal void PushHooks(Node owner) => _hookFrames.Add(new HookFrame { Owner = owner });

    internal void AfterRender(Hook hook) => CurrentHost?.PendingHooks.Add(new Held<Hook>(hook));

    internal enum FrameMode : byte
    {
        Normal,

        Outlet,

        Discard,
    }

    struct Frame
    {
        public Node Parent;
        public Node? Prev;
        public Dictionary<CallSite, Node>? Map;
        public List<Node>? Order;
        public Node? SlowStart;
        public FrameMode Mode;
    }

    struct HookFrame
    {
        public Node Owner;
        public int Cursor;
    }
}

static class Faults
{
    public static CheckFailure Broken(Node node, string what) => new($"A {node.Kind} node {what}.");

    public static CheckFailure FrameDiffers(string difference) =>
        new(
            $"The frame kept or patched differs from the frame drawn afresh: {difference}. What some node draws changed without marking it to paint again."
        );

    [ColdPath]
    public static InvalidOperationException UnboundedList(
        bool horizontal,
        string file,
        int line,
        ComponentHost? owner
    )
    {
        var (axis, track, scroll) = horizontal
            ? ("width", "column", "horizontal")
            : ("height", "row", "vertical");
        var within = owner is { Node.Site: { File: { } at } site }
            ? $", inside the {NameOf(owner.ComponentType)} at {at}:{site.Line},"
            : "";
        return new(
            $"The virtual list at {file}:{line}{within} is measured with no {axis} limit, so it would realize every row on each layout. Give it a {axis} or a max {axis}, let it grow in a parent of bounded {axis} (a grid {track} of fixed or star size, not auto, and no {scroll} scroll area), or set realizeAll on a short list sized to its rows."
        );
    }

    static string NameOf(Type component) =>
        component.Name.IndexOf('`') is >= 0 and var tick ? component.Name[..tick] : component.Name;

    public static InvalidOperationException Missing(NodeKind kind, Type part) =>
        new($"A {kind} node carries no {NameOf(part)}.");

    [ColdPath]
    public static InvalidOperationException DuplicateKey(UiKey key, string file, int line) =>
        new($"Two siblings share the key '{key}' at {file}:{line}.");

    public static InvalidOperationException InChildren(Type component, string? file, int line) =>
        new(
            $"{NameOf(component)} renders a node at {file}:{line} into the box that holds its caller's children, where the caller's next render removes it; render it outside that box."
        );

    public static InvalidOperationException PlacementOnRoot(Type component) =>
        new($"{component.Name} sets placement on its root; placement belongs to its caller.");

    public static InvalidOperationException PlacementOnLayer(Type component) =>
        new(
            $"{component.Name}'s root is a layer, which the view places; of its caller's placement only an id applies."
        );

    public static InvalidOperationException TooManyRenders(Type component, int limit) =>
        new($"{component.Name} rendered more than {limit} times in one update.");

    public static ArgumentOutOfRangeException OutOfRange<T>(string name, T value, string message) =>
        new(name, value, message);

    [ColdPath]
    public static InvalidOperationException CustomLayout(Type algorithm, string what) =>
        new($"{algorithm.Name} {what}.");
}
