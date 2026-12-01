namespace Tralys.Ui.Docking;

internal sealed class SavedPlaces
{
    readonly List<SavedPlace> _places = [];
    readonly Dictionary<string, SavedPlace> _waiting = new(StringComparer.Ordinal);
    readonly Dictionary<string, Saved> _saved = new(StringComparer.Ordinal);

    public void Remember(DockManager manager, DockPosition position, SavedGroup region) =>
        Fold(manager, position, region);

    // Paired off as a load folds a group's children, so a late group splits off where that load would put it.
    SavedSlot? Fold(DockManager manager, DockPosition position, SavedGroup saved)
    {
        if (saved.Children.Count == 0)
        {
            if (saved.Elements.Count == 0)
                return null;
            var place = Keep(manager, position, saved.Elements, saved.ActiveElementId, null, false);
            return place.Slot = new SavedLeaf(place);
        }
        SavedSlot? folded = null;
        var weight = 0f;
        foreach (var child in saved.Children)
        {
            if (Fold(manager, position, child) is not { } slot)
                continue;
            folded = folded is null
                ? slot
                : new SavedPair(folded, slot, saved.Orientation, weight, child.SizeProportion);
            weight += child.SizeProportion;
        }
        return folded;
    }

    public void Remember(
        DockManager manager,
        DockPosition position,
        List<string> ids,
        string? activeId,
        SavedFloatingWindow? window = null,
        bool hidden = false
    ) => Keep(manager, position, ids, activeId, window, hidden);

    SavedPlace Keep(
        DockManager manager,
        DockPosition position,
        List<string> ids,
        string? activeId,
        SavedFloatingWindow? window,
        bool hidden
    )
    {
        var place = new SavedPlace(position, ids, activeId, window, hidden);
        var waits = false;
        foreach (var id in ids)
        {
            var late = manager.GetElement(id) is null && !_waiting.ContainsKey(id);
            if (!hidden)
                _saved.TryAdd(id, new Saved(place, _saved.Count, late));
            if (!late)
                continue;

            _waiting[id] = place;
            waits = true;
        }
        if (waits)
            _places.Add(place);
        return place;
    }

    public void Place(DockEdit edit, DockElement element)
    {
        if (!_waiting.Remove(element.Id, out var place))
            return;

        if (place.Hidden)
        {
            if (place.Position.IsRootRegion())
                edit.SetPosition(element, place.Position);
            return;
        }

        if (Counterpart(edit.Manager, edit, place) is { } tabs)
        {
            var shown = edit.ActiveOf(tabs);
            edit.Insert(element, tabs.Id, SlotFor(element.Id, tabs.Elements, static e => e.Id));
            if (
                edit.FindTabs(tabs.Id, out _, out _) is { } joined
                && !Outranks(element.Id, shown.Id, joined.Elements, static e => e.Id)
            )
                edit.Select(shown);
        }
        else if (place.Window is { } window)
            edit.Float(element, window.X, window.Y, window.Width, window.Height);
        else if (
            place.Slot is { } slot
            && edit.Region(place.Position) is { } region
            && Beside<DockNode>(
                slot,
                saved => Counterpart(edit.Manager, edit, saved),
                (a, b) => Lca(region, a, b, SidesOf)
            )
                is { } beside
        )
        {
            var added = edit.NewTabs([element], element);
            var split = edit.NewSplit(
                beside.Before ? added : beside.Anchor,
                beside.Before ? beside.Anchor : added,
                beside.Split.Orientation,
                LayoutSerializer.FirstShare(beside.Split.FirstWeight, beside.Split.SecondWeight)
            );
            edit.SetRegion(place.Position, DockTree.Replace(region, beside.Anchor.Id, split));
        }
        else if (place.Position.IsRootRegion())
            edit.DockIn(element, place.Position);
    }

    public void WriteBack(
        DockManager manager,
        SavedLayout layout,
        Dictionary<DockNodeId, ISavedTabs> tabs
    )
    {
        var written = new Dictionary<SavedPlace, SavedGroup>();
        SavedGroup? WrittenAt(SavedPlace place) =>
            written.GetValueOrDefault(place)
            ?? (Counterpart(manager, null, place) is { } live ? (SavedGroup)tabs[live.Id] : null);

        foreach (var place in _places)
        {
            var waiting = new List<string>();
            foreach (var id in place.Ids)
            {
                if (IsWaiting(place, id))
                    waiting.Add(id);
            }
            if (waiting.Count == 0)
                continue;

            if (place.Hidden)
            {
                foreach (var id in waiting)
                    layout.HiddenElements.Add(
                        new SavedElementPosition { Id = id, Position = place.Position }
                    );
                continue;
            }

            var into =
                Counterpart(manager, null, place) is { } live ? tabs[live.Id]
                : place.Window is not null ? null
                : place.Slot is { } slot
                && Beside(
                    slot,
                    WrittenAt,
                    (a, b) => Lca(layout.Region(place.Position), a, b, ChildrenOf)
                )
                    is { } beside
                    ? SplitOff(layout, place.Position, beside.Split, beside.Before, beside.Anchor)
                : place.Position.IsRootRegion() ? layout.Region(place.Position)
                : null;
            if (into is null)
            {
                var window = place.Window ?? new SavedFloatingWindow();
                var floating = new SavedFloatingWindow
                {
                    X = window.X,
                    Y = window.Y,
                    Width = window.Width,
                    Height = window.Height,
                };
                layout.FloatingWindows.Add(floating);
                into = floating;
            }
            if (into is SavedGroup group)
                written[place] = group;

            foreach (var id in waiting)
                into.Elements.Insert(SlotFor(id, into.Elements, static tab => tab), id);
            if (
                Shown(place, into.Elements, static tab => tab) is { } shown
                && waiting.Contains(shown)
                && (
                    into.ActiveElementId is not { } active
                    || Outranks(shown, active, into.Elements, static tab => tab)
                )
            )
                into.ActiveElementId = shown;
        }
    }

    static DockTabs? HostOf(DockManager manager, DockEdit? edit, SavedPlace place)
    {
        foreach (var id in place.Ids)
        {
            if (manager.GetElement(id) is not { } element)
                continue;
            DockPosition position;
            var tabs = edit is null
                ? manager.Current.Locate(element, out position)
                : edit.Locate(element, out position, out _);
            if (tabs is not null && position == place.Position)
                return tabs;
        }
        return null;
    }

    DockTabs? Counterpart(DockManager manager, DockEdit? edit, SavedPlace place) =>
        HostOf(manager, edit, place)
        ?? (
            IsFirst(place)
                ? StandIn(
                    edit is null
                        ? manager.Current.Region(place.Position)
                        : edit.Region(place.Position),
                    place.Position
                )
                : null
        );

    // A load docks what its layout leaves out into the first group, so such a group stands in for that one.
    DockTabs? StandIn(DockNode? region, DockPosition position)
    {
        var groups = new List<DockTabs>();
        DockTree.CollectTabs(region, groups);
        foreach (var group in groups)
        {
            if (!Names(group, position))
                return group;
        }
        return null;
    }

    bool Names(DockTabs group, DockPosition position)
    {
        foreach (var element in group.Elements)
        {
            if (
                _saved.TryGetValue(element.Id, out var saved)
                && saved.Place.Slot is not null
                && saved.Place.Position == position
            )
                return true;
        }
        return false;
    }

    static bool IsFirst(SavedPlace place)
    {
        if (place.Slot is not { } slot)
            return false;
        SavedSlot first = slot;
        while (first.Parent is { } parent)
            first = parent;
        while (first is SavedPair pair)
            first = pair.First;
        return ReferenceEquals(first, slot);
    }

    static (SavedPair Split, bool Before, T Anchor)? Beside<T>(
        SavedSlot slot,
        Func<SavedPlace, T?> counterpart,
        Func<T, T, T> join
    )
        where T : class
    {
        for (; slot.Parent is { } split; slot = split)
        {
            var before = ReferenceEquals(split.First, slot);
            if (AnchorIn(before ? split.Second : split.First, counterpart, join) is { } anchor)
                return (split, before, anchor);
        }
        return null;
    }

    static T? AnchorIn<T>(SavedSlot slot, Func<SavedPlace, T?> counterpart, Func<T, T, T> join)
        where T : class
    {
        if (slot is not SavedPair pair)
            return slot is SavedLeaf leaf ? counterpart(leaf.Place) : null;
        var first = AnchorIn(pair.First, counterpart, join);
        var second = AnchorIn(pair.Second, counterpart, join);
        return first is null ? second
            : second is null ? first
            : join(first, second);
    }

    static T Lca<T>(T node, T a, T b, Func<T, IReadOnlyList<T>> children)
        where T : class
    {
        foreach (var child in children(node))
        {
            if (Holds(child, a, children) && Holds(child, b, children))
                return Lca(child, a, b, children);
        }
        return node;
    }

    static bool Holds<T>(T node, T target, Func<T, IReadOnlyList<T>> children)
        where T : class
    {
        if (ReferenceEquals(node, target))
            return true;
        foreach (var child in children(node))
        {
            if (Holds(child, target, children))
                return true;
        }
        return false;
    }

    static IReadOnlyList<DockNode> SidesOf(DockNode node) =>
        node is DockSplit split ? [split.First, split.Second] : [];

    static IReadOnlyList<SavedGroup> ChildrenOf(SavedGroup group) => group.Children;

    static SavedGroup SplitOff(
        SavedLayout layout,
        DockPosition position,
        SavedPair split,
        bool before,
        SavedGroup anchor
    )
    {
        var added = new SavedGroup
        {
            SizeProportion = before ? split.FirstWeight : split.SecondWeight,
        };
        var pair = new SavedGroup
        {
            Orientation = split.Orientation,
            SizeProportion = anchor.SizeProportion,
            Children = before ? [added, anchor] : [anchor, added],
        };
        anchor.SizeProportion = before ? split.SecondWeight : split.FirstWeight;
        var root = layout.Region(position);
        if (ReferenceEquals(root, anchor))
            layout.SetRegion(position, pair);
        else
            Replace(root, anchor, pair);
        return added;
    }

    static void Replace(SavedGroup node, SavedGroup old, SavedGroup with)
    {
        for (var i = 0; i < node.Children.Count; i++)
        {
            if (ReferenceEquals(node.Children[i], old))
                node.Children[i] = with;
            else
                Replace(node.Children[i], old, with);
        }
    }

    // A tab the saved layout leaves out counts as saved after every one, as a load docks it after them.
    int SlotFor<T>(string id, IReadOnlyList<T> tabs, Func<T, string> idOf)
    {
        var order = _saved[id].Order;
        for (var i = 0; i < tabs.Count; i++)
        {
            if (!_saved.TryGetValue(idOf(tabs[i]), out var saved) || saved.Order > order)
                return i;
        }
        return tabs.Count;
    }

    // A fixed order, so a group ends up showing the same tab whichever element registers first.
    bool Outranks<T>(string id, string over, IReadOnlyList<T> tabs, Func<T, string> idOf) =>
        Priority(id, tabs, idOf).CompareTo(Priority(over, tabs, idOf)) > 0;

    (int Tier, int Order) Priority<T>(string id, IReadOnlyList<T> tabs, Func<T, string> idOf)
    {
        if (!_saved.TryGetValue(id, out var saved) || !saved.Late)
            return (2, 0);
        if (Shown(saved.Place, tabs, idOf) != id)
            return (0, 0);
        return (Owns(saved.Place, tabs, idOf) ? 3 : 1, -saved.Order);
    }

    string? Shown<T>(SavedPlace place, IReadOnlyList<T> tabs, Func<T, string> idOf)
    {
        if (
            place.ActiveId is { } active
            && place.Ids.Contains(active)
            && Present(place, active, tabs, idOf)
        )
            return active;
        foreach (var id in place.Ids)
        {
            if (Present(place, id, tabs, idOf))
                return id;
        }
        return null;
    }

    bool Present<T>(SavedPlace place, string id, IReadOnlyList<T> tabs, Func<T, string> idOf)
    {
        if (IsWaiting(place, id))
            return true;
        for (var i = 0; i < tabs.Count; i++)
        {
            if (idOf(tabs[i]) == id)
                return true;
        }
        return false;
    }

    bool Owns<T>(SavedPlace place, IReadOnlyList<T> tabs, Func<T, string> idOf)
    {
        for (var i = 0; i < tabs.Count; i++)
        {
            if (
                _saved.TryGetValue(idOf(tabs[i]), out var saved)
                && ReferenceEquals(saved.Place, place)
                && !saved.Late
            )
                return true;
        }
        return false;
    }

    bool IsWaiting(SavedPlace place, string id) =>
        _waiting.TryGetValue(id, out var at) && ReferenceEquals(at, place);

    readonly record struct Saved(SavedPlace Place, int Order, bool Late);

    abstract class SavedSlot
    {
        public SavedPair? Parent { get; set; }
    }

    sealed class SavedLeaf(SavedPlace place) : SavedSlot
    {
        public SavedPlace Place { get; } = place;
    }

    sealed class SavedPair : SavedSlot
    {
        public SavedPair(
            SavedSlot first,
            SavedSlot second,
            SplitOrientation orientation,
            float firstWeight,
            float secondWeight
        )
        {
            First = first;
            Second = second;
            Orientation = orientation;
            FirstWeight = firstWeight;
            SecondWeight = secondWeight;
            first.Parent = this;
            second.Parent = this;
        }

        public SavedSlot First { get; }

        public SavedSlot Second { get; }

        public SplitOrientation Orientation { get; }

        public float FirstWeight { get; }

        public float SecondWeight { get; }
    }

    sealed class SavedPlace(
        DockPosition position,
        List<string> ids,
        string? activeId,
        SavedFloatingWindow? window,
        bool hidden
    )
    {
        public DockPosition Position { get; } = position;

        public List<string> Ids { get; } = ids;

        public string? ActiveId { get; } = activeId;

        public SavedFloatingWindow? Window { get; } = window;

        public bool Hidden { get; } = hidden;

        public SavedLeaf? Slot { get; set; }
    }
}
