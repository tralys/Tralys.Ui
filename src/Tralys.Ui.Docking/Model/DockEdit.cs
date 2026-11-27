using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace Tralys.Ui.Docking;

internal sealed class DockEdit
{
    readonly DockNode?[] _regions;
    readonly DockManager _manager;

    internal DockEdit(DockManager manager)
    {
        _manager = manager;
        var layout = manager.Current;
        _regions = [.. layout.Regions];
        Floats = [.. layout.Floats];
        Active = manager.CurrentActive;
    }

    internal readonly List<DockFloatPart> Floats;

    internal DockElement? Active;

    internal Dictionary<DockNodeId, float>? Shares;

    internal Dictionary<DockNodeId, DockElement>? ActiveTabs;

    internal Dictionary<DockElement, DockPosition>? Positions;

    internal List<DockElement>? Closing;

    internal List<DockElement>? Handed;

    internal bool Announce;

    internal DockPanelSizes? PanelSizes;

    internal DockManager Manager => _manager;

    internal DockLayout Build() => new([.. _regions], [.. Floats]);

    internal DockNode? Region(DockPosition position) => _regions[DockLayout.RegionIndex(position)];

    internal void SetRegion(DockPosition position, DockNode? node) =>
        _regions[DockLayout.RegionIndex(position)] = node;

    internal DockTabs NewTabs(ImmutableArray<DockElement> elements, DockElement? active)
    {
        var tabs = new DockTabs(_manager.NextId(), elements);
        SetActive(tabs.Id, ActiveOf(tabs, active));
        return tabs;
    }

    internal static DockElement ActiveOf(DockTabs tabs, DockElement? chosen) =>
        chosen is not null && tabs.Elements.Contains(chosen) ? chosen : tabs.Elements[0];

    internal DockElement ActiveOf(DockTabs tabs) =>
        ActiveOf(
            tabs,
            ActiveTabs is { } chosen && chosen.TryGetValue(tabs.Id, out var active)
                ? active
                : _manager.ChosenTab(tabs.Id)
        );

    void SetActive(DockNodeId tabs, DockElement element) => (ActiveTabs ??= [])[tabs] = element;

    internal DockSplit NewSplit(
        DockNode first,
        DockNode second,
        SplitOrientation orientation,
        float share
    )
    {
        var split = new DockSplit(_manager.NextId(), first, second, orientation);
        (Shares ??= [])[split.Id] = share;
        return split;
    }

    internal DockTabs? Locate(DockElement element, out DockPosition position, out int floatAt) =>
        DockLayout.Locate(
            _regions,
            CollectionsMarshal.AsSpan(Floats),
            element,
            out position,
            out floatAt
        );

    internal DockTabs? FindTabs(DockNodeId id, out DockPosition position, out int floatAt) =>
        DockLayout.Find(_regions, CollectionsMarshal.AsSpan(Floats), id, out position, out floatAt);

    internal bool IsPlaced(DockElement element) => Locate(element, out _, out _) is not null;

    // A move keeps the dock's active element; a removal passes it to the tab that took its place.
    internal void Remove(DockElement element, bool moving = false)
    {
        if (Locate(element, out var position, out var floatAt) is not { } tabs)
            return;
        var left = Without(tabs, element);
        if (floatAt >= 0)
        {
            if (left is null)
                Floats.RemoveAt(floatAt);
            else
                Floats[floatAt] = Floats[floatAt] with { Tabs = left };
        }
        else
        {
            var region = Region(position);
            SetRegion(
                position,
                left is null ? DockTree.Without(region, tabs.Id) : DockTree.Replace(region, left)
            );
        }
        if (!moving && ReferenceEquals(Active, element))
            Active = left is null ? null : ActiveOf(left);
    }

    DockTabs? Without(DockTabs tabs, DockElement element)
    {
        var at = tabs.Elements.IndexOf(element);
        if (at < 0)
            return tabs;
        if (tabs.Elements.Length == 1)
            return null;
        var next = tabs.Elements.RemoveAt(at);
        if (ReferenceEquals(ActiveOf(tabs), element))
            SetActive(tabs.Id, next[Math.Min(at, next.Length - 1)]);
        return new DockTabs(tabs.Id, next);
    }

    // A tab already in the target group stays where it is.
    internal void Insert(DockElement element, DockNodeId target, int index)
    {
        if (Locate(element, out _, out _) is { } own && own.Id == target)
            return;
        Remove(element, moving: true);
        if (FindTabs(target, out var position, out var floatAt) is not { } tabs)
            throw new InvalidOperationException("The group of tabs is no longer in the dock.");
        var clamped = Math.Clamp(index, 0, tabs.Elements.Length);
        Put(position, floatAt, new DockTabs(tabs.Id, tabs.Elements.Insert(clamped, element)));
        SetActive(tabs.Id, element);
    }

    internal void Reorder(DockElement element, DockTabs tabs, int index)
    {
        var from = tabs.Elements.IndexOf(element);
        var clamped = Math.Clamp(index, 0, tabs.Elements.Length - 1);
        if (from < 0 || from == clamped)
            return;
        var next = tabs.Elements.RemoveAt(from).Insert(clamped, element);
        if (FindTabs(tabs.Id, out var position, out var floatAt) is not null)
            Put(position, floatAt, new DockTabs(tabs.Id, next));
    }

    void Put(DockPosition position, int floatAt, DockTabs tabs)
    {
        if (floatAt >= 0)
            Floats[floatAt] = Floats[floatAt] with { Tabs = tabs };
        else
            SetRegion(position, DockTree.Replace(Region(position), tabs));
    }

    internal void DockIn(DockElement element, DockPosition position)
    {
        var index = DockLayout.RegionIndex(position);
        Remove(element, moving: true);
        var region = _regions[index];
        if (region is null)
        {
            _regions[index] = NewTabs([element], element);
            return;
        }
        Insert(element, LeafFor(region).Id, int.MaxValue);
    }

    internal DockTabs LeafFor(DockNode node) =>
        Active is { } active && DockTree.TabsOf(node, active) is { } preferred
            ? preferred
            : DockTree.FirstTabs(node);

    internal void Split(DockElement element, DockNodeId target, DockDirection side)
    {
        if (FindTabs(target, out var position, out _) is not { } tabs)
            throw new InvalidOperationException("The group of tabs is no longer in the dock.");
        if (position == DockPosition.Floating)
            throw new ArgumentException(
                "A floating window holds only tabs, so it cannot split.",
                nameof(target)
            );
        var own = tabs.Elements.Contains(element);
        if (own && tabs.Elements.Length == 1)
            return;
        Remove(element, moving: true);
        tabs = FindTabs(target, out position, out _) ?? tabs;
        var added = NewTabs([element], element);
        var orientation = side is DockDirection.Left or DockDirection.Right
            ? SplitOrientation.Horizontal
            : SplitOrientation.Vertical;
        var before = side is DockDirection.Left or DockDirection.Top;
        var split = NewSplit(
            before ? added : tabs,
            before ? tabs : added,
            orientation,
            DockManager.EvenShare
        );
        SetRegion(position, DockTree.Replace(Region(position), tabs.Id, split));
    }

    internal FloatingWindow Float(DockElement element, float x, float y, float width, float height)
    {
        Remove(element, moving: true);
        var window = new FloatingWindow(x, y, width, height);
        Floats.Add(new DockFloatPart(window, NewTabs([element], element)));
        return window;
    }

    internal void Land(DockElement element, in DockDrop drop)
    {
        switch (drop.Kind)
        {
            case DockDrop.Target.Region:
                DockIn(element, drop.Region);
                break;
            case DockDrop.Target.Tabs when drop.Side == DockDirection.Center:
                Insert(element, drop.Tabs, drop.Gap ?? int.MaxValue);
                break;
            case DockDrop.Target.Tabs:
                Split(element, drop.Tabs, drop.Side);
                break;
            default:
                Float(
                    element,
                    drop.At.X,
                    drop.At.Y,
                    DockManager.FloatWidth,
                    DockManager.FloatHeight
                );
                break;
        }
    }

    internal void Activate(DockElement element)
    {
        if (Select(element))
            Active = element;
    }

    internal bool Select(DockElement element)
    {
        if (Locate(element, out _, out _) is not { } tabs)
            return false;
        SetActive(tabs.Id, element);
        return true;
    }

    internal void AddFloat(FloatingWindow window, DockTabs tabs) =>
        Floats.Add(new DockFloatPart(window, tabs));

    internal List<DockElement> Clear()
    {
        var documents = new List<DockElement>();
        var elements = _manager.Registered;
        for (var i = 0; i < elements.Count; i++)
        {
            var element = elements[i];
            if (element.DockType == DockType.Document && IsPlaced(element))
                documents.Add(element);
            SetPosition(element, DockPosition.None);
        }
        Array.Clear(_regions);
        Floats.Clear();
        Active = null;
        return documents;
    }

    // Unlike a panel, nothing lists a hidden document to show it again.
    internal void DockBack(List<DockElement> documents)
    {
        foreach (var document in documents)
        {
            if (!IsPlaced(document) && ReferenceEquals(document.Manager, _manager))
                DockIn(document, ShowPosition(document));
        }
    }

    internal void SetPosition(DockElement element, DockPosition position) =>
        (Positions ??= [])[element] = position;

    // A position this edit set wins over the one the element still reads.
    internal DockPosition PositionOf(DockElement element) =>
        Positions is { } positions && positions.TryGetValue(element, out var kept)
            ? kept
            : element.Position;

    internal DockPosition ShowPosition(DockElement element) =>
        element.ResolveShowPosition(PositionOf(element));
}

internal static class DockTree
{
    public static DockTabs? TabsOf(DockNode? node, DockElement element) =>
        node switch
        {
            DockTabs tabs => tabs.Elements.Contains(element) ? tabs : null,
            DockSplit split => TabsOf(split.First, element) ?? TabsOf(split.Second, element),
            _ => null,
        };

    public static DockTabs? FindTabs(DockNode? node, DockNodeId id) =>
        node switch
        {
            DockTabs tabs => tabs.Id == id ? tabs : null,
            DockSplit split => FindTabs(split.First, id) ?? FindTabs(split.Second, id),
            _ => null,
        };

    public static DockTabs FirstTabs(DockNode node)
    {
        while (node is DockSplit split)
            node = split.First;
        return (DockTabs)node;
    }

    public static DockNode? Replace(DockNode? node, DockTabs replacement) =>
        Replace(node, replacement.Id, replacement);

    public static DockNode? Replace(DockNode? node, DockNodeId id, DockNode replacement)
    {
        if (node is null)
            return null;
        if (node.Id == id)
            return replacement;
        if (node is not DockSplit split)
            return node;
        var first = Replace(split.First, id, replacement);
        var second = Replace(split.Second, id, replacement);
        return ReferenceEquals(first, split.First) && ReferenceEquals(second, split.Second)
            ? split
            : new DockSplit(
                split.Id,
                first ?? split.First,
                second ?? split.Second,
                split.Orientation
            );
    }

    // A split left one-sided becomes its other side.
    public static DockNode? Without(DockNode? node, DockNodeId id)
    {
        if (node is null || node.Id == id)
            return null;
        if (node is not DockSplit split)
            return node;
        var first = Without(split.First, id);
        var second = Without(split.Second, id);
        if (first is null)
            return second;
        if (second is null)
            return first;
        return ReferenceEquals(first, split.First) && ReferenceEquals(second, split.Second)
            ? split
            : new DockSplit(split.Id, first, second, split.Orientation);
    }

    public static void Collect(DockNode? node, List<DockElement> into)
    {
        switch (node)
        {
            case DockTabs tabs:
                foreach (var element in tabs.Elements)
                    into.Add(element);
                break;
            case DockSplit split:
                Collect(split.First, into);
                Collect(split.Second, into);
                break;
        }
    }

    public static void CollectTabs(DockNode? node, List<DockTabs> into)
    {
        switch (node)
        {
            case DockTabs tabs:
                into.Add(tabs);
                break;
            case DockSplit split:
                CollectTabs(split.First, into);
                CollectTabs(split.Second, into);
                break;
        }
    }

    public static void CollectSplits(DockNode? node, HashSet<DockNodeId> into)
    {
        if (node is not DockSplit split)
            return;
        into.Add(split.Id);
        CollectSplits(split.First, into);
        CollectSplits(split.Second, into);
    }
}
