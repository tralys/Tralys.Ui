using System.Diagnostics.CodeAnalysis;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct GroupedListProps<TGroup, TItem>
{
    /// <summary>The groups, each a header row followed by its items while it is open.</summary>
    public IItemsSource<TGroup>? Groups { get; init; }

    /// <summary>A group's identity, by which it stays folded as the groups are rebuilt.</summary>
    public KeyOf<TGroup> GroupKey { get; init; }

    /// <summary>A group's items; a change to them reaches the list. A group it throws for shows none.</summary>
    public Query<TGroup, IItemsSource<TItem>?> GroupItems { get; init; }

    /// <summary>What a header shows while <see cref="Header"/> is empty; a group it throws for shows none.</summary>
    public Query<TGroup, TextValue> GroupText { get; init; }

    public Slot<TGroup> Header { get; init; }

    public KeyOf<TItem> ItemKey { get; init; }

    /// <summary>What an item's row shows while <see cref="Item"/> is empty; an item it throws for shows none.</summary>
    public Query<TItem, TextValue> ItemText { get; init; }

    public Slot<TItem> Item { get; init; }

    /// <summary>The selected item's key; never a group's.</summary>
    public UiKey Value { get; init; }

    public Callback<UiKey> OnValueChange { get; init; }

    /// <summary>Enter on the focused item, or a double click on one.</summary>
    public Callback<UiKey> OnItemActivate { get; init; }

    /// <summary>The folded groups' keys; null leaves the folds to the list.</summary>
    public ISelection? CollapsedGroups { get; init; }

    /// <summary>A group folding or unfolding, as a toggle of its key, which <c>SelectionSet.Apply</c> takes over
    /// <see cref="Groups"/>.</summary>
    public Callback<SelectionChange> OnCollapsedGroupsChange { get; init; }

    /// <summary>Builds every row, however many the viewport shows, as a short catalog does.</summary>
    public bool RealizeAll { get; init; }

    /// <summary>The rows' size; <see cref="ComponentSize.Md"/> by default.</summary>
    public ComponentSize? Size { get; init; }

    public Length Width { get; init; }

    public Length Height { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>A list of <see cref="GroupedListProps{TGroup, TItem}.Groups"/>, each a header row followed by its items, in
/// one virtualized list. <see cref="GroupedListProps{TGroup, TItem}.Value"/> is an item's key, which a press or an
/// arrow reaching an item reports through <see cref="GroupedListProps{TGroup, TItem}.OnValueChange"/>; a header never
/// selects.</summary>
/// <remarks>A press, Enter or Space on a header folds or unfolds its group, as Left on an open one and Right on a folded
/// one do, and its chevron turns with it. The folds are <see cref="GroupedListProps{TGroup, TItem}.CollapsedGroups"/>, or the
/// list's own while that is null, and each fold reports through
/// <see cref="GroupedListProps{TGroup, TItem}.OnCollapsedGroupsChange"/>. An item in two groups shows selected in the row a
/// press or an arrow reached, and a value set from outside scrolls its row into view.</remarks>
public sealed partial class GroupedList<TGroup, TItem> : Component<GroupedListProps<TGroup, TItem>>
{
    protected override void Render(Ui ui, in GroupedListProps<TGroup, TItem> p)
    {
        var groups = p.Groups ?? throw Missing(nameof(p.Groups));
        var groupKey = p.GroupKey.IsEmpty ? throw Missing(nameof(p.GroupKey)) : p.GroupKey;
        var groupItems = p.GroupItems.IsEmpty ? throw Missing(nameof(p.GroupItems)) : p.GroupItems;
        var itemKey = p.ItemKey.IsEmpty ? throw Missing(nameof(p.ItemKey)) : p.ItemKey;
        var model = ui.Model<GroupedListModel<TGroup, TItem>>();
        ref var d = ref model.Data;
        d.Host = ui.Self(p);
        d.Changes = ui.State(0);
        var folds = p.CollapsedGroups ?? model.OwnFolds;
        var rows = model.Rows;
        var scroll = ui.ScrollHandle();
        rows.Bind(
            ui.Builder.View,
            d.Changes,
            scroll,
            groups,
            groupKey,
            groupItems,
            itemKey,
            folds,
            folds.Version
        );
        rows.Select(p.Value, model.PickedFor(p.Value));
        var lost = rows.TakeLostScroll();
        if (rows.SelectedIndex < 0)
            d.Revealed = default;
        else if (p.Value != d.Revealed || lost)
        {
            d.Revealed = p.Value;
            scroll.ScrollToIndex(rows.SelectedIndex);
        }
        ui.Provide(
            GroupedListModel<TGroup, TItem>.Context,
            new GroupedRowsContext<TGroup, TItem>(
                p.Header,
                p.GroupText,
                p.Item,
                p.ItemText,
                p.Size ?? ComponentSize.Md
            )
        );
        using (
            ui.Box(
                direction: Direction.Column,
                width: p.Width,
                height: p.Height,
                onKeyDown: ListEnds.UpDown
            )
        )
        {
            ui.VirtualList(
                items: rows,
                itemKey: GroupedRows<TGroup, TItem>.ById,
                item: model.Row,
                gutter: ListBarParts.Gutter,
                scroll: scroll,
                realizeAll: p.RealizeAll,
                selectionMode: SelectionMode.Single,
                selection: model.Selection(),
                onSelectionChange: model.Pick,
                onAction: p.OnItemActivate.IsEmpty ? default : model.Activate,
                grow: 1f
            );
            ui.ListBar(scroll: scroll, visibility: ScrollbarVisibility.Auto);
        }
    }

    static ArgumentException Missing(string prop) => new($"A grouped list needs its {prop}.", prop);
}

internal readonly record struct GroupedRowsContext<TGroup, TItem>(
    Slot<TGroup> Header,
    Query<TGroup, TextValue> GroupText,
    Slot<TItem> Item,
    Query<TItem, TextValue> ItemText,
    ComponentSize Size
);

[FramePath]
internal sealed class GroupedListModel<TGroup, TItem>
    : UiModel<GroupedListModel<TGroup, TItem>.Values>
{
    internal static readonly ContextKey<GroupedRowsContext<TGroup, TItem>> Context = new(
        "GroupedList",
        default
    );

    internal readonly GroupedRows<TGroup, TItem> Rows = new();
    internal readonly KeySet OwnFolds = new();
    readonly SelectedRow<TGroup, TItem> _one;
    readonly SelectedRow<TGroup, TItem> _other;
    SelectedRow<TGroup, TItem> _shown;

    public GroupedListModel()
    {
        _one = new SelectedRow<TGroup, TItem>(Rows);
        _other = new SelectedRow<TGroup, TItem>(Rows);
        _shown = _one;
    }

    internal Slot<GroupedEntry<TGroup, TItem>> Row =>
        Slot<GroupedEntry<TGroup, TItem>>.Of(
            this,
            static (ui, m, entry, _) =>
            {
                // A row the list has yet to rebind, as one a closed collapsible holds, can outlive its entry.
                if (!entry.HasGroup)
                    return;
                var c = ui.Use(Context);
                if (!entry.HasItem)
                {
                    using (
                        ui.ListBoxRow(
                            size: c.Size,
                            onClick: Callback.Of(m, entry, static (m, e) => m.Toggle(e.GroupKey)),
                            onKeyDown: Handler<KeyEvent>.Of(
                                m,
                                entry,
                                static (m, e, ref k) => m.HeaderKey(e, ref k)
                            )
                        )
                    )
                    {
                        if (!c.Header.IsEmpty)
                            using (ui.Box(grow: 1f))
                                c.Header.Render(ui, entry.Group, entry.Index);
                        else if (c.GroupText is { IsEmpty: false } text)
                            ui.Text(text.Ask(entry.Group, default), grow: 1f);
                        var turn = ui.Animate(entry.Open ? 1f : 0f);
                        using (
                            ui.Box(
                                margin: new Thickness(4f, 0f, 0f, 0f),
                                shrink: 0f,
                                transform: Transform.Rotate(turn * 90f)
                            )
                        )
                            ui.Icon(
                                glyph: IconGlyph.Of(IconRole.ChevronRight),
                                size: 14f,
                                color: ui.Theme.Color(ColorToken.Icon)
                            );
                    }
                    return;
                }
                using (ui.ListBoxRow(size: c.Size))
                {
                    if (!c.Item.IsEmpty)
                        c.Item.Render(ui, entry.Item, entry.Index);
                    else if (c.ItemText is { IsEmpty: false } text)
                        ui.Text(text.Ask(entry.Item, default));
                }
            }
        );

    internal Callback<SelectionChange> Pick =>
        Callback<SelectionChange>.Of(this, static (m, change) => m.Picking(change));

    internal Callback<UiKey> Activate =>
        Callback<UiKey>.Of(this, static (m, key) => m.Activating(key));

    ref readonly GroupedListProps<TGroup, TItem> Props => ref Data.Host.Props;

    /// <summary>The selected row, live through rebuilds, and a new selection whenever it changes, so the list re-reads
    /// which rows are selected.</summary>
    internal ISelection Selection()
    {
        if (_shown.Id != Rows.SelectedId)
        {
            _shown = ReferenceEquals(_shown, _one) ? _other : _one;
            _shown.Id = Rows.SelectedId;
        }
        return _shown;
    }

    void Picking(in SelectionChange change)
    {
        if (
            change.Action != SelectionAction.Replace
            || Rows.Find(change.Key) is not { IsHeader: false } entry
        )
            return;
        ref var d = ref Data;
        d.Asked = entry;
        if (entry.ItemKey == Props.Value)
            d.Changes.Value = d.Changes.Peek + 1;
        else
            Props.OnValueChange.Invoke(entry.ItemKey);
    }

    // A row pressed is the one shown selected only once the owner takes its item's key.
    internal long PickedFor(UiKey value)
    {
        ref var d = ref Data;
        if (d.Asked is { Released: false } asked && asked.ItemKey == value)
            d.Picked = asked.Id;
        return d.Picked;
    }

    void Activating(UiKey key)
    {
        if (Rows.Find(key) is { IsHeader: false } entry)
            Props.OnItemActivate.Invoke(entry.ItemKey);
    }

    void Toggle(UiKey group)
    {
        if (Props.CollapsedGroups is null)
            OwnFolds.Toggle(group);
        Props.OnCollapsedGroupsChange.Invoke(
            new SelectionChange(SelectionAction.Toggle, group, group)
        );
    }

    void HeaderKey(GroupedEntry<TGroup, TItem> header, ref KeyEvent e)
    {
        if (e.Modifiers != ModifierKeys.None)
            return;
        switch (e.Key)
        {
            case Key.Left when header.Open:
            case Key.Right when !header.Open:
            case Key.Enter or Key.Space:
                Toggle(header.GroupKey);
                break;
            case Key.Left or Key.Right:
                break;
            default:
                return;
        }
        e.Take();
    }

    internal override void LetGo()
    {
        Rows.Unbind();
        OwnFolds.Release();
        _one.Id = -1;
        _other.Id = -1;
        _shown = _one;
    }

    internal struct Values
    {
        public Host<GroupedListProps<TGroup, TItem>> Host;
        public State<int> Changes;
        public GroupedEntry<TGroup, TItem>? Asked;
        public long Picked;
        public UiKey Revealed;
    }
}

[FramePath]
internal sealed class SelectedRow<TGroup, TItem>(GroupedRows<TGroup, TItem> rows) : ISelection
{
    internal long Id = -1;

    public int Version => 0;

    public bool Contains(UiKey key) => key.TryGetLong(out var id) && id == rows.SelectedId;
}

/// <summary>A row of a <see cref="GroupedList{TGroup, TItem}"/>: a group's header, or one of its items.</summary>
[FramePath]
internal sealed class GroupedEntry<TGroup, TItem>
{
    internal long Id;
    internal int Index;
    internal bool IsHeader;
    internal bool Open;
    internal bool Shown;
    internal int Seen;
    internal bool Released;
    internal UiKey GroupKey;
    internal UiKey ItemKey;
    internal TGroup? Group;
    internal TItem? Item;

    [MemberNotNullWhen(true, nameof(Group))]
    internal bool HasGroup => !Released;

    [MemberNotNullWhen(true, nameof(Group), nameof(Item))]
    internal bool HasItem => !Released && !IsHeader;
}

/// <summary>The rows of a grouped list, flattened: each group's header, then its items while it is open. One entry per
/// group and item key outlives a rebuild, so a row keeps its identity, and a folded group keeps its items'.</summary>
[FramePath]
internal sealed class GroupedRows<TGroup, TItem>
    : IItemsSource<GroupedEntry<TGroup, TItem>>,
        IItemsSourceListener
{
    internal static readonly KeyOf<GroupedEntry<TGroup, TItem>> ById = KeyOf<
        GroupedEntry<TGroup, TItem>
    >.Of(static entry => entry.Id);

    readonly List<GroupedEntry<TGroup, TItem>> _rows = [];
    readonly Dictionary<
        (UiKey Group, UiKey Item, bool Header),
        GroupedEntry<TGroup, TItem>
    > _entries = [];
    readonly Dictionary<long, GroupedEntry<TGroup, TItem>> _byId = [];
    readonly Queue<(GroupedEntry<TGroup, TItem> Entry, int DroppedAt)> _dropped = new();
    readonly Stack<GroupedEntry<TGroup, TItem>> _free = new();
    readonly List<(
        TGroup Group,
        UiKey Key,
        bool Open,
        IItemsSource<TItem>? Items,
        int First
    )> _readGroups = [];
    readonly List<(TItem Item, UiKey Key)> _readItems = [];
    List<IItemsSource> _held = [];
    List<IItemsSource> _holding = [];
    ItemsSourceListeners _listeners;
    IItemsSource<TGroup>? _groups;
    KeyOf<TGroup> _groupKey;
    Query<TGroup, IItemsSource<TItem>?> _groupItems;
    KeyOf<TItem> _itemKey;
    ISelection? _folds;
    int _foldVersion;
    bool _built;
    bool _unseen;
    bool _lostScroll;
    State<int> _changes;
    ScrollHandle _scroll;
    UiView? _view;
    long _nextId;
    int _stamp;
    UiKey _value;
    long _picked = -1;

    public long SelectedId { get; private set; } = -1;

    public int SelectedIndex { get; private set; } = -1;

    public int Count => _rows.Count;

    public object? this[int index] => _rows[index];

    public GroupedEntry<TGroup, TItem> ItemAt(int index) => _rows[index];

    public int IndexOf(object? item) =>
        item is GroupedEntry<TGroup, TItem> entry ? _rows.IndexOf(entry) : -1;

    public void AddListener(IItemsSourceListener listener) => _listeners.Add(listener);

    public void RemoveListener(IItemsSourceListener listener) => _listeners.Remove(listener);

    public GroupedEntry<TGroup, TItem>? Find(UiKey key) =>
        key.TryGetLong(out var id) && _byId.TryGetValue(id, out var entry) && entry.Shown
            ? entry
            : null;

    public void Bind(
        UiView view,
        State<int> changes,
        ScrollHandle scroll,
        IItemsSource<TGroup> groups,
        KeyOf<TGroup> groupKey,
        Query<TGroup, IItemsSource<TItem>?> groupItems,
        KeyOf<TItem> itemKey,
        ISelection folds,
        int foldVersion
    )
    {
        _view = view;
        _changes = changes;
        _scroll = scroll;
        if (
            _built
            && ReferenceEquals(groups, _groups)
            && groupKey == _groupKey
            && groupItems == _groupItems
            && itemKey == _itemKey
            && ReferenceEquals(folds, _folds)
            && foldVersion == _foldVersion
        )
        {
            DropUnseen();
            return;
        }
        if (!ReferenceEquals(groups, _groups))
        {
            _groups?.RemoveListener(this);
            groups.AddListener(this);
            _groups = groups;
        }
        _groupKey = groupKey;
        _groupItems = groupItems;
        _itemKey = itemKey;
        _folds = folds;
        _foldVersion = foldVersion;
        Rebuild();
        DropUnseen();
    }

    public void Select(UiKey value, long picked)
    {
        if (value == _value && picked == _picked)
            return;
        _value = value;
        _picked = picked;
        Choose();
    }

    void Choose()
    {
        SelectedId = -1;
        SelectedIndex = -1;
        if (!_value.IsKeyed)
            return;
        if (
            _byId.TryGetValue(_picked, out var picked)
            && picked is { IsHeader: false, Shown: true }
            && picked.ItemKey == _value
        )
        {
            SelectedId = picked.Id;
            SelectedIndex = _rows.IndexOf(picked);
            return;
        }
        for (var i = 0; i < _rows.Count; i++)
        {
            if (_rows[i] is { IsHeader: false } row && row.ItemKey == _value)
            {
                SelectedId = row.Id;
                SelectedIndex = i;
                return;
            }
        }
    }

    // Everything the app answers is read before any row changes, so a read that throws leaves the rows as they were.
    void Rebuild()
    {
        if (
            _groups is not { } groups
            || _groupKey.IsEmpty
            || _groupItems.IsEmpty
            || _itemKey.IsEmpty
            || _folds is not { } folds
        )
            return;
        _built = false;
        try
        {
            for (var g = 0; g < groups.Count; g++)
            {
                var group = groups.ItemAt(g);
                var key = _groupKey.Read(group);
                var items = _groupItems.Ask(group, null);
                _readGroups.Add(
                    (group, key, !Selections.Holds(folds, key), items, _readItems.Count)
                );
                if (items is null)
                    continue;
                for (var i = 0; i < items.Count; i++)
                {
                    var item = items.ItemAt(i);
                    _readItems.Add((item, _itemKey.Read(item)));
                }
            }
            Commit();
        }
        finally
        {
            _readGroups.Clear();
            _readItems.Clear();
        }
        _built = true;
    }

    void Commit()
    {
        _stamp++;
        _rows.Clear();
        _holding.Clear();
        for (var g = 0; g < _readGroups.Count; g++)
        {
            var (group, key, open, items, first) = _readGroups[g];
            var header = Entry(key, default, header: true, group, default, shown: true);
            header.Open = open;
            header.Index = g;
            _rows.Add(header);
            if (items is null)
                continue;
            if (!_holding.Contains(items))
                _holding.Add(items);
            var end = g + 1 < _readGroups.Count ? _readGroups[g + 1].First : _readItems.Count;
            for (var i = first; i < end; i++)
            {
                var (item, itemKey) = _readItems[i];
                var entry = Entry(key, itemKey, header: false, group, item, shown: open);
                entry.Index = i - first;
                if (open)
                    _rows.Add(entry);
            }
        }
        for (var i = 0; i < _held.Count; i++)
        {
            if (!_holding.Contains(_held[i]))
                _held[i].RemoveListener(this);
        }
        for (var i = 0; i < _holding.Count; i++)
        {
            if (!_held.Contains(_holding[i]))
                _holding[i].AddListener(this);
        }
        (_held, _holding) = (_holding, _held);
        foreach (var entry in _entries.Values)
        {
            if (entry.Seen == _stamp)
                continue;
            entry.Shown = false;
            _unseen = true;
        }
        Choose();
        // The reset drops a scroll the list has yet to make, as a collapsed one's waits until it shows.
        _lostScroll |= _scroll.Cell is { ToIndex: >= 0 };
        _listeners.Raise(this, ItemsChange.Reset);
    }

    public bool TakeLostScroll()
    {
        var lost = _lostScroll;
        _lostScroll = false;
        return lost;
    }

    // Only as the list renders, so items cleared and added back before it does keep their rows.
    void DropUnseen()
    {
        if (!_unseen)
            return;
        _unseen = false;
        Release();
        foreach (var (key, entry) in _entries)
        {
            if (entry.Seen == _stamp)
                continue;
            _entries.Remove(key);
            _byId.Remove(entry.Id);
            if (_view is { } view)
                _dropped.Enqueue((entry, view.UpdateStamp));
        }
    }

    GroupedEntry<TGroup, TItem> Entry(
        UiKey group,
        UiKey key,
        bool header,
        TGroup owner,
        TItem? item,
        bool shown
    )
    {
        if (!_entries.TryGetValue((group, key, header), out var entry))
        {
            entry = Reused() ?? new GroupedEntry<TGroup, TItem>();
            entry.Id = _nextId++;
            entry.IsHeader = header;
            entry.Open = false;
            entry.Released = false;
            entry.GroupKey = group;
            entry.ItemKey = key;
            _entries.Add((group, key, header), entry);
            _byId.Add(entry.Id, entry);
        }
        entry.Group = owner;
        entry.Item = item;
        entry.Seen = _stamp;
        entry.Shown = shown;
        return entry;
    }

    // A row the list has yet to rebind may still render a dropped entry in the update it was dropped in.
    bool Settled(int droppedAt) => _view is { } view && droppedAt + 1 < view.UpdateStamp;

    GroupedEntry<TGroup, TItem>? Reused()
    {
        Release();
        return _free.TryPop(out var entry) ? entry : null;
    }

    void Release()
    {
        while (_dropped.TryPeek(out var dropped) && Settled(dropped.DroppedAt))
        {
            _dropped.Dequeue();
            dropped.Entry.Group = default;
            dropped.Entry.Item = default;
            dropped.Entry.Released = true;
            _free.Push(dropped.Entry);
        }
    }

    void IItemsSourceListener.OnItemsChanged(IItemsSource source, in ItemsChange change)
    {
        if (_groups is null)
            return;
        Rebuild();
        _changes.Value = _changes.Peek + 1;
    }

    public void Unbind()
    {
        _groups?.RemoveListener(this);
        _groups = null;
        for (var i = 0; i < _held.Count; i++)
            _held[i].RemoveListener(this);
        _groupKey = default;
        _groupItems = default;
        _itemKey = default;
        _built = false;
        _unseen = false;
        _lostScroll = false;
        _changes = default;
        _scroll = default;
        _folds = null;
        _foldVersion = 0;
        _view = null;
        _value = default;
        _picked = -1;
        SelectedId = -1;
        SelectedIndex = -1;
        _rows.Clear();
        _rows.TrimExcess();
        _entries.Clear();
        _entries.TrimExcess();
        _byId.Clear();
        _byId.TrimExcess();
        _dropped.Clear();
        _dropped.TrimExcess();
        _free.Clear();
        _free.TrimExcess();
        _held.Clear();
        _held.TrimExcess();
        _holding.Clear();
        _holding.TrimExcess();
        _readGroups.TrimExcess();
        _readItems.TrimExcess();
    }
}
