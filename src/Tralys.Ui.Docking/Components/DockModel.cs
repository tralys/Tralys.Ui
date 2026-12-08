using System.Collections.Immutable;
using System.Numerics;
using Tralys.Ui.Components;

namespace Tralys.Ui.Docking;

// Points are in the view units of the dragging part's view.
internal interface IDockDragSink
{
    void DragStarted(bool byTitle, DockElement element, Vector2 point, Vector2 grab);

    [FramePath]
    void DragMoved(bool byTitle, Vector2 point, bool overStrip, Node? carried);

    void Dropped(bool byTitle, DockElement element, Vector2 point);

    void DragEnded();
}

internal readonly record struct DockLook(
    bool Shown,
    string? Label,
    Vector2 Pointer,
    Rect Edges,
    Rect CenterBox,
    bool CenterShown,
    int RootLit,
    Rect Compass,
    bool TabsOnly,
    int CompassLit,
    Rect RootPreview,
    Rect GroupPreview
)
{
    public const float RootSize = 40f;
    public const float CompassSize = 48f;
    const float CompassGap = 6f;
    const float LabelOffset = 15f;

    static readonly Vector2[] Steps =
    [
        new(-1f, 0f),
        new(1f, 0f),
        new(0f, -1f),
        new(0f, 1f),
        Vector2.Zero,
    ];

    public bool RootShown(int i) => i < 4 || CenterShown;

    public Rect RootBox(int i) =>
        i switch
        {
            0 => Within(Edges, 0f, 0.5f, RootSize),
            1 => Within(Edges, 1f, 0.5f, RootSize),
            2 => Within(Edges, 0.5f, 0f, RootSize),
            3 => Within(Edges, 0.5f, 1f, RootSize),
            _ => CenterBox,
        };

    /// <summary>Where the dragged tab's title sits: below and right of the pointer, and below the compass while the
    /// pointer is near it, so the title covers none of its targets.</summary>
    public Vector2 LabelSpot
    {
        get
        {
            var at = Pointer + new Vector2(LabelOffset, LabelOffset);
            if (Compass.Width <= 0f)
                return at;
            var top = CompassBox(TabsOnly ? DockModel.CenterIndex : 2);
            var bottom = CompassBox(TabsOnly ? DockModel.CenterIndex : 3);
            var left = CompassBox(TabsOnly ? DockModel.CenterIndex : 0);
            var right = CompassBox(TabsOnly ? DockModel.CenterIndex : 1);
            var near =
                Pointer.X >= left.X - CompassSize
                && Pointer.X <= right.X + right.Width + CompassSize
                && Pointer.Y >= top.Y - CompassSize
                && Pointer.Y <= bottom.Y + bottom.Height + CompassSize;
            return near
                ? new Vector2(at.X, MathF.Max(at.Y, bottom.Y + bottom.Height + CompassGap))
                : at;
        }
    }

    public bool CompassShown(int i) =>
        Compass.Width > 0f && (!TabsOnly || i == DockModel.CenterIndex);

    public Rect CompassBox(int i)
    {
        var step = Steps[i];
        return new Rect(
            Compass.X + (Compass.Width - CompassSize) / 2f + step.X * (CompassSize + CompassGap),
            Compass.Y + (Compass.Height - CompassSize) / 2f + step.Y * (CompassSize + CompassGap),
            CompassSize,
            CompassSize
        );
    }

    public static Rect Within(Rect area, float alongX, float alongY, float size) =>
        new(
            area.X + (area.Width - size) * alongX,
            area.Y + (area.Height - size) * alongY,
            size,
            size
        );
}

/// <summary>What a <see cref="Dock"/> keeps between renders: its edges' sizes, the tab groups it shows, the drag in
/// flight and the windows it tore out.</summary>
[FramePath]
internal sealed class DockModel : UiModel<DockModel.Values>, IDockDragSink
{
    internal const int LeftEdge = 0;
    internal const int RightEdge = 1;
    internal const int TopEdge = 2;
    internal const int BottomEdge = 3;
    internal const int CenterIndex = 4;

    const float RootMargin = 20f;
    const float TearOutInsetX = 30f;
    const float TearOutInsetY = 12f;

    internal static readonly DockDirection[] Directions =
    [
        DockDirection.Left,
        DockDirection.Right,
        DockDirection.Top,
        DockDirection.Bottom,
        DockDirection.Center,
    ];

    internal readonly TabDragGroup Strips = new();
    SharedList<TabGroupEntry> _groups;
    SharedList<TornOut> _tornOut;

    internal Callback<float> EdgeChange(int edge) =>
        Callback<float>.Of(
            this,
            Edges.Of[edge],
            static (m, edge, size) => m.EdgeChanged(edge.Index, size)
        );

    internal Callback<float> EdgeCommit =>
        Callback<float>.Of(this, static (m, _) => m.EdgeCommitted());

    internal NodeRef Root => Data.Root;

    internal NodeRef Regions => Data.Regions;

    internal NodeRef Center => Data.Center;

    internal Host<DockProps> Host => Data.Host;

    internal State<DockLook> Look
    {
        get => Data.Look;
        set => Data.Look = value;
    }

    UiView? View => Data.Host.View;

    internal DockManager? Manager => Data.Host.Props.Manager;

    internal void Bind(
        Host<DockProps> host,
        NodeRef root,
        NodeRef regions,
        NodeRef center,
        State<int> sizing,
        State<int> torn
    )
    {
        ref var d = ref Data;
        d.Host = host;
        d.Root = root;
        d.Regions = regions;
        d.Center = center;
        d.Sizing = sizing;
        d.Torn = torn;
    }

    internal void Attach(DockManager? manager)
    {
        if (ReferenceEquals(manager, Data.Attached))
            return;
        CloseTornOut();
        Data.Attached = manager;
    }

    protected override void Reset()
    {
        EndDrag();
        CloseTornOut();
        _groups.Release();
        _tornOut.Release();
        Strips.Release();
    }

    internal void Join(TabGroupEntry entry) => _groups.Add(entry);

    internal void Leave(TabGroupEntry entry)
    {
        for (var i = 0; i < _groups.Count; i++)
        {
            if (ReferenceEquals(_groups[i], entry))
            {
                _groups.RemoveAt(i);
                return;
            }
        }
    }

    internal static float SizeOf(in DockPanelSizes sizes, int edge)
    {
        var size = edge switch
        {
            LeftEdge => sizes.LeftWidth,
            RightEdge => sizes.RightWidth,
            TopEdge => sizes.TopHeight,
            _ => sizes.BottomHeight,
        };
        return size > 0f ? size
            : edge is LeftEdge or RightEdge ? 300f
            : 150f;
    }

    // Only when the manager's sizes change, so a render mid-drag can't snap an edge back.
    internal DockPanelSizes Shown(DockPanelSizes fromManager)
    {
        ref var d = ref Data;
        if (fromManager != d.Applied)
        {
            d.Applied = fromManager;
            d.Live = fromManager;
        }
        return d.Live;
    }

    void EdgeChanged(int edge, float size)
    {
        ref var d = ref Data;
        switch (edge)
        {
            case LeftEdge:
                d.Live.LeftWidth = size;
                break;
            case RightEdge:
                d.Live.RightWidth = size;
                break;
            case TopEdge:
                d.Live.TopHeight = size;
                break;
            default:
                d.Live.BottomHeight = size;
                break;
        }
        d.Sizing.Value++;
    }

    // Whole units: a fractional origin blurs a render target drawn into the panel.
    void EdgeCommitted()
    {
        if (Manager is not { } manager)
            return;
        ref var d = ref Data;
        var recorded = new DockPanelSizes
        {
            LeftWidth = MathF.Round(SizeOf(d.Live, LeftEdge)),
            RightWidth = MathF.Round(SizeOf(d.Live, RightEdge)),
            TopHeight = MathF.Round(SizeOf(d.Live, TopEdge)),
            BottomHeight = MathF.Round(SizeOf(d.Live, BottomEdge)),
        };
        d.Applied = recorded;
        d.Live = recorded;
        d.Sizing.Value++;
        manager.ResizePanels(recorded);
        RaiseResize();
    }

    internal void RaiseResize() => Data.Host.Props.OnResize.Invoke();

    internal void KeepFloatsWithin(Size area)
    {
        if (Manager is not { } manager)
            return;
        var windows = manager.FloatingWindows;
        for (var i = 0; i < windows.Count; i++)
            windows[i].KeepWithin(area.Width, area.Height);
    }

    internal TabGroupEntry? EntryOf(DockTabs tabs)
    {
        for (var i = 0; i < _groups.Count; i++)
        {
            if (_groups[i].Tabs?.Id == tabs.Id)
                return _groups[i];
        }
        return null;
    }

    internal DockTabs? TabsOf(UiKey key)
    {
        for (var i = 0; i < _groups.Count; i++)
        {
            if (_groups[i].Tabs is { } tabs && key == tabs.Id.Value)
                return tabs;
        }
        return null;
    }

    Vector2 Origin =>
        Data.Root.Node is { } root ? new Vector2(root.ViewBounds.X, root.ViewBounds.Y) : default;

    Vector2 Local(Vector2 viewPoint) => viewPoint - Origin;

    Rect LocalBounds(NodeRef node)
    {
        var at = node.Node?.ViewBounds ?? default;
        var origin = Origin;
        return new Rect(at.X - origin.X, at.Y - origin.Y, at.Width, at.Height);
    }

    void IDockDragSink.DragStarted(bool byTitle, DockElement element, Vector2 point, Vector2 grab)
    {
        ref var d = ref Data;
        d.Dragging = true;
        d.LeftWindow = false;
        d.CrossSource = null;
        d.Grab = byTitle ? grab : default;
        ShowOverlay(byTitle ? null : element.Title);
        MoveLabel(Local(point));
        Publish();
    }

    void IDockDragSink.DragMoved(bool byTitle, Vector2 point, bool overStrip, Node? carried)
    {
        ref var d = ref Data;
        if (!d.Dragging)
            return;

        var local = Local(point);
        MoveLabel(local);
        if (
            d.Host.Props.WindowHost is { } host
            && !d.LeftWindow
            && !host.MainWindowBounds.Contains(host.CursorPosition)
        )
            d.LeftWindow = true;

        if (overStrip)
        {
            ClearTargets();
            Publish();
            return;
        }

        d.StripGroup = byTitle ? StripAt(point, carried, out d.StripGap) : null;
        if (d.StripGroup is { } strip)
        {
            ClearTargets();
            Strips.Hint(strip.Id.Value, d.StripGap);
            Publish();
            return;
        }
        Strips.Hint(null, 0);
        UpdateTargets(local);
        Publish();
    }

    void IDockDragSink.Dropped(bool byTitle, DockElement element, Vector2 point)
    {
        ref var d = ref Data;
        if (!d.Dragging)
            return;

        if (
            d.RootHit is null
            && d.CompassHit is null
            && d.StripGroup is null
            && d.Host.Props.WindowHost is { } host
        )
        {
            var cursor = host.CursorPosition;
            if (!host.MainWindowBounds.Contains(cursor) || d.LeftWindow)
            {
                TearOut(byTitle, element, cursor);
                return;
            }
        }
        DropOn(byTitle, element, Local(point));
    }

    void IDockDragSink.DragEnded() => EndDrag();

    DockTabs? StripAt(Vector2 point, Node? carried, out int gap)
    {
        gap = 0;
        if (View is not { } view || Strips.HitTest(view, point, carried, out gap) is not { } key)
            return null;
        return TabsOf(key);
    }

    void ShowOverlay(string? label)
    {
        ref var d = ref Data;
        var size = d.Root.Node?.ViewBounds.Size ?? default;
        var center = LocalBounds(d.Center);
        d.Draft = new DockLook(
            Shown: true,
            Label: label,
            Pointer: default,
            Edges: new Rect(
                RootMargin,
                RootMargin,
                size.Width - RootMargin * 2f,
                size.Height - RootMargin * 2f
            ),
            CenterBox: DockLook.Within(center, 0.5f, 0.5f, DockLook.RootSize),
            CenterShown: CenterTakesDrops(),
            RootLit: -1,
            Compass: default,
            TabsOnly: false,
            CompassLit: -1,
            RootPreview: default,
            GroupPreview: default
        );
        d.Hover = null;
        d.RootHit = null;
        d.CompassHit = null;
    }

    bool CenterTakesDrops() =>
        Manager is { } manager
        && (Data.Host.Props.CenterDockable ?? true)
        && manager.Layout.Center is null;

    void MoveLabel(Vector2 local) => Data.Draft = Data.Draft with { Pointer = local };

    void Publish() => Data.Look.Value = Data.Draft;

    void ClearTargets()
    {
        ref var d = ref Data;
        d.RootHit = null;
        d.CompassHit = null;
        d.Hover = null;
        d.Draft = d.Draft with
        {
            RootLit = -1,
            Compass = default,
            CompassLit = -1,
            RootPreview = default,
            GroupPreview = default,
        };
    }

    void UpdateTargets(Vector2 local)
    {
        ref var d = ref Data;
        d.RootHit = null;
        d.CompassHit = null;
        var rootHit = -1;
        for (var i = 0; i < 5 && rootHit < 0; i++)
        {
            if (d.Draft.RootShown(i) && d.Draft.RootBox(i).Contains(local))
                rootHit = i;
        }
        if (rootHit >= 0)
        {
            d.RootHit = DockPositionExtensions.RootRegions[rootHit];
            d.Hover = null;
            var area =
                rootHit == CenterIndex
                    ? LocalBounds(d.Center)
                    : new Rect(d.Root.Node?.ViewBounds.Size ?? default);
            d.Draft = d.Draft with
            {
                RootLit = rootHit,
                RootPreview = Slice(area, Directions[rootHit], 0.25f),
                Compass = default,
                CompassLit = -1,
                GroupPreview = default,
            };
            return;
        }

        var hover = HoveredGroup(local);
        if (hover is null)
        {
            ClearTargets();
            return;
        }
        d.Hover = hover;

        var bounds = LocalBounds(hover.Ref);
        var tabsOnly = hover.Floating;
        var looked = d.Draft with
        {
            RootLit = -1,
            RootPreview = default,
            Compass = bounds,
            TabsOnly = tabsOnly,
        };
        var compassHit = -1;
        for (var i = 0; i < 5 && compassHit < 0; i++)
        {
            if (looked.CompassShown(i) && looked.CompassBox(i).Contains(local))
                compassHit = i;
        }
        if (compassHit >= 0)
            d.CompassHit = Directions[compassHit];
        d.Draft = looked with
        {
            CompassLit = compassHit,
            GroupPreview = compassHit >= 0 ? Slice(bounds, Directions[compassHit], 0.5f) : default,
        };
    }

    TabGroupEntry? HoveredGroup(Vector2 local)
    {
        if (Manager is not { } manager)
            return null;
        if (Data.Hover is { } hovered && OnCompass(hovered, local))
            return hovered;
        var floats = manager.Layout.Floats;
        for (var i = floats.Length - 1; i >= 0; i--)
        {
            if (IsTornOut(floats[i].Window))
                continue;
            if (EntryOf(floats[i].Tabs) is { } entry && Covers(entry, local))
                return entry;
        }
        for (var i = 0; i < _groups.Count; i++)
        {
            var entry = _groups[i];
            if (entry.Tabs is not null && !entry.Floating && Covers(entry, local))
                return entry;
        }
        return null;
    }

    bool Covers(TabGroupEntry entry, Vector2 local) =>
        entry.Ref.Node is { ViewBounds.Width: > 0f } node
        && InView(node)
        && LocalBounds(entry.Ref).Contains(local);

    bool OnCompass(TabGroupEntry entry, Vector2 local)
    {
        if (
            entry.Tabs is null
            || entry.Ref.Node is not { ViewBounds.Width: > 0f } node
            || !InView(node)
        )
            return false;
        var look = Data.Draft with { Compass = LocalBounds(entry.Ref), TabsOnly = entry.Floating };
        for (var i = 0; i < 5; i++)
        {
            if (look.CompassShown(i) && look.CompassBox(i).Contains(local))
                return true;
        }
        return false;
    }

    bool InView(Node node)
    {
        var root = View?.Root;
        for (Node? at = node; at is not null; at = at.Parent)
        {
            if (ReferenceEquals(at, root))
                return true;
        }
        return false;
    }

    static Rect Slice(Rect area, DockDirection side, float fraction)
    {
        var width = area.Width * fraction;
        var height = area.Height * fraction;
        return side switch
        {
            DockDirection.Left => new Rect(area.X, area.Y, width, area.Height),
            DockDirection.Right => new Rect(
                area.X + area.Width - width,
                area.Y,
                width,
                area.Height
            ),
            DockDirection.Top => new Rect(area.X, area.Y, area.Width, height),
            DockDirection.Bottom => new Rect(
                area.X,
                area.Y + area.Height - height,
                area.Width,
                height
            ),
            _ => area,
        };
    }

    void DropOn(bool byTitle, DockElement element, Vector2 local)
    {
        if (Manager is not { } manager)
            return;

        ref var d = ref Data;
        ReadOnlySpan<DockElement> tabs =
            byTitle && manager.TabsOf(element) is { } group ? group.Elements.AsSpan() : [element];
        var first = tabs[0];

        if (d.RootHit is { } root)
            manager.Drop(tabs, element, DockDrop.Into(root));
        else if (d.StripGroup is { } strip)
        {
            if (strip.Elements.Contains(first))
            {
                manager.Activate(element);
                return;
            }

            manager.Drop(
                tabs,
                element,
                DockDrop.Beside(strip.Id, DockDirection.Center, d.StripGap)
            );
        }
        else if (d.CompassHit is { } direction && d.Hover?.Tabs is { } target)
        {
            // Splitting a group against its only element would leave an empty side.
            if (
                target.Elements.Contains(first)
                && (direction == DockDirection.Center || target.Elements.Length <= 1)
            )
                return;

            manager.Drop(tabs, element, DockDrop.Beside(target.Id, direction));
        }
        else
        {
            if (byTitle || manager.WindowOf(element)?.Tabs is { Elements.Length: <= 1 })
                return;

            manager.Drop([element], element, DockDrop.Floating(local));
        }
    }

    void EndDrag()
    {
        ref var d = ref Data;
        Strips.Hint(null, 0);
        d.RootHit = null;
        d.CompassHit = null;
        d.Hover = null;
        d.Draft = default;
        Publish();
        d.Dragging = false;
        d.StripGroup = null;
        d.CrossSource = null;
    }

    internal bool IsTornOut(FloatingWindow window) => IndexOfTornOut(window) >= 0;

    int IndexOfTornOut(FloatingWindow window)
    {
        for (var i = 0; i < _tornOut.Count; i++)
        {
            if (ReferenceEquals(_tornOut[i].Window, window))
                return i;
        }
        return -1;
    }

    internal void KeepTornOut(ImmutableArray<DockFloatPart> floats)
    {
        for (var i = _tornOut.Count - 1; i >= 0; i--)
        {
            if (!Holds(floats, _tornOut[i].Window))
                UntearAt(i);
        }
    }

    static bool Holds(ImmutableArray<DockFloatPart> floats, FloatingWindow window)
    {
        foreach (var part in floats)
        {
            if (ReferenceEquals(part.Window, window))
                return true;
        }
        return false;
    }

    void TearOut(bool byTitle, DockElement element, Vector2 cursor)
    {
        ref var d = ref Data;
        if (Manager is not { } manager || d.Host.Props.WindowHost is not { } host)
            return;

        var whole = byTitle || manager.TabsOf(element)?.Elements.Length == 1;
        var floating = (whole ? manager.WindowOf(element) : null) ?? manager.Float(element, 0f, 0f);
        var grab = d.Grab == default ? new Vector2(TearOutInsetX, TearOutInsetY) : d.Grab;
        var toDesktop = (View?.Scale ?? 1f) / host.MainWindowDensity;
        var torn = new TornOut(this, floating, grab);
        torn.Open(host, cursor - grab * toDesktop);
        _tornOut.Add(torn);
        d.Torn.Value++;
        manager.Activate(element);
    }

    void Untear(FloatingWindow window)
    {
        if (IndexOfTornOut(window) is var at and >= 0)
            UntearAt(at);
    }

    void UntearAt(int at)
    {
        var torn = _tornOut[at];
        _tornOut.RemoveAt(at);
        torn.Dispose();
        Data.Torn.Value++;
    }

    void CloseTornOut()
    {
        if (_tornOut.Count == 0)
            return;
        while (_tornOut.Count > 0)
        {
            var torn = _tornOut[_tornOut.Count - 1];
            _tornOut.RemoveAt(_tornOut.Count - 1);
            torn.Dispose();
        }
        Data.Torn.Value++;
    }

    internal void TornOutClosed(FloatingWindow window)
    {
        window.RequestClose();
        Untear(window);
    }

    Vector2 MainLocal(IDockWindowHost host, Vector2 desktop)
    {
        var bounds = host.MainWindowBounds;
        var viewPoint =
            (desktop - new Vector2(bounds.X, bounds.Y))
            * host.MainWindowDensity
            / (View?.Scale ?? 1f);
        return Local(viewPoint);
    }

    internal void CrossStarted(TornOut source)
    {
        ref var d = ref Data;
        if (d.Dragging)
            return;

        d.Dragging = true;
        d.CrossSource = source;
        d.Grab = default;
        ShowOverlay(null);
        Publish();
    }

    internal void CrossMoved(TornOut source, bool byTitle, bool overStrip)
    {
        ref var d = ref Data;
        if (
            !d.Dragging
            || !ReferenceEquals(d.CrossSource, source)
            || d.Host.Props.WindowHost is not { } host
        )
            return;

        var cursor = host.CursorPosition;
        if (byTitle)
            source.MoveTo(cursor, host.MainWindowDensity);
        if (!overStrip && host.MainWindowBounds.Contains(cursor))
            UpdateTargets(MainLocal(host, cursor));
        else
            ClearTargets();
        Publish();
    }

    internal void CrossDropped(TornOut source, bool byTitle, DockElement element)
    {
        ref var d = ref Data;
        if (!d.Dragging || !ReferenceEquals(d.CrossSource, source))
            return;

        if (d.RootHit is not null || d.CompassHit is not null)
        {
            DropOn(byTitle, element, default);
            return;
        }

        if (
            byTitle
            || Manager?.TabsOf(element) is not { Elements.Length: > 1 }
            || d.Host.Props.WindowHost is not { } host
        )
            return;

        var cursor = host.CursorPosition;
        if (host.MainWindowBounds.Contains(cursor))
            DropOn(byTitle, element, MainLocal(host, cursor));
        else
            TearOut(byTitle, element, cursor);
    }

    internal void CrossEnded(TornOut source)
    {
        if (ReferenceEquals(Data.CrossSource, source))
            EndDrag();
    }

    internal struct Values
    {
        public Host<DockProps> Host;
        public NodeRef Root;
        public NodeRef Regions;
        public NodeRef Center;
        public State<int> Sizing;
        public State<int> Torn;
        public State<DockLook> Look;
        public DockManager? Attached;
        public DockPanelSizes Applied;
        public DockPanelSizes Live;
        public DockLook Draft;
        public TornOut? CrossSource;
        public TabGroupEntry? Hover;
        public DockPosition? RootHit;
        public DockDirection? CompassHit;
        public DockTabs? StripGroup;
        public int StripGap;
        public Vector2 Grab;
        public bool Dragging;
        public bool LeftWindow;
    }

    sealed class Edges(int index)
    {
        public static readonly Edges[] Of = [new(0), new(1), new(2), new(3)];

        public int Index { get; } = index;
    }
}

internal static class DockHandlers
{
    [ColdPath]
    public static Action Closing(TornOut torn) => () => torn.Closed();

    [ColdPath]
    public static Action Resizing(TornOut torn) => () => torn.Resized();
}
