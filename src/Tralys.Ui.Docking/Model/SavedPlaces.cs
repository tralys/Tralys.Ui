namespace Tralys.Ui.Docking;

internal sealed class SavedPlaces
{
    readonly List<SavedPlace> _places = [];
    readonly Dictionary<string, SavedPlace> _waiting = new(StringComparer.Ordinal);

    public void Remember(
        DockManager manager,
        DockPosition position,
        List<string> ids,
        string? activeId,
        SavedFloatingWindow? window = null,
        bool hidden = false
    )
    {
        SavedPlace? place = null;
        foreach (var id in ids)
        {
            if (manager.GetElement(id) is not null || _waiting.ContainsKey(id))
                continue;

            place ??= new SavedPlace(position, ids, activeId, window, hidden);
            _waiting[id] = place;
        }
        if (place is not null)
            _places.Add(place);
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

        if (HostOf(edit.Manager, edit, place) is { } host)
        {
            var active = edit.ActiveOf(host);
            edit.Insert(
                element,
                host.Id,
                SlotFor(place, element.Id, host.Elements, static e => e.Id)
            );
            if (place.ActiveId != element.Id)
                edit.Select(active);
        }
        else if (place.Window is { } window)
            edit.Float(element, window.X, window.Y, window.Width, window.Height);
        else if (place.Position.IsRootRegion())
            edit.DockIn(element, place.Position);
    }

    public void WriteBack(
        DockManager manager,
        SavedLayout layout,
        Dictionary<DockNodeId, List<string>> tabs
    )
    {
        foreach (var place in _places)
        {
            var waiting = new List<string>();
            foreach (var id in place.Ids)
            {
                if (
                    _waiting.TryGetValue(id, out var waitingAt) && ReferenceEquals(waitingAt, place)
                )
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

            var active = waiting.Contains(place.ActiveId ?? "") ? place.ActiveId : null;
            var into =
                HostOf(manager, null, place) is { } host ? tabs.GetValueOrDefault(host.Id)
                : place.Window is not null ? null
                : manager.Current.Region(place.Position) is { } root
                    ? tabs.GetValueOrDefault(DockTree.FirstTabs(root).Id)
                : place.Position.IsRootRegion() ? EmptyRegion(layout, place.Position, active)
                : null;
            if (into is null)
            {
                var window = place.Window ?? new SavedFloatingWindow();
                layout.FloatingWindows.Add(
                    new SavedFloatingWindow
                    {
                        X = window.X,
                        Y = window.Y,
                        Width = window.Width,
                        Height = window.Height,
                        Elements = waiting,
                        ActiveElementId = active,
                    }
                );
                continue;
            }

            foreach (var id in waiting)
                into.Insert(SlotFor(place, id, into, static tab => tab), id);
        }
    }

    static List<string> EmptyRegion(SavedLayout layout, DockPosition position, string? active)
    {
        var region = layout.Region(position);
        if (region.Elements.Count == 0)
            region.ActiveElementId = active;
        return region.Elements;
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

    static int SlotFor<T>(SavedPlace place, string id, IReadOnlyList<T> tabs, Func<T, string> idOf)
    {
        var at = place.Ids.IndexOf(id);
        var slot = 0;
        for (var i = 0; i < tabs.Count; i++)
        {
            var saved = place.Ids.IndexOf(idOf(tabs[i]));
            if (saved >= 0 && saved < at)
                slot = i + 1;
        }
        return slot;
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
    }
}
