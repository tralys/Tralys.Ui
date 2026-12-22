using System.ComponentModel;
using System.Runtime.CompilerServices;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

// A list passes its arrows on at its ends, which would move the focus out of a list that is one Tab stop.
[FramePath]
internal static class ListEnds
{
    public static readonly Handler<KeyEvent> UpDown = Keep(vertical: true, horizontal: false);

    public static readonly Handler<KeyEvent> LeftRight = Keep(vertical: false, horizontal: true);

    public static readonly Handler<KeyEvent> Arrows = Keep(vertical: true, horizontal: true);

    static Handler<KeyEvent> Keep(bool vertical, bool horizontal) =>
        Handler<KeyEvent>.Of(
            new Axes(vertical, horizontal),
            static (axes, ref e) =>
            {
                if (
                    (e.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Gui))
                        != 0
                    || !(
                        (axes.Vertical && e.Key is Key.Up or Key.Down)
                        || (axes.Horizontal && e.Key is Key.Left or Key.Right)
                    )
                )
                    return;
                e.Take();
            }
        );

    sealed record Axes(bool Vertical, bool Horizontal);
}

[FramePath]
internal static class ListBarParts
{
    public static readonly ScrollGutter Gutter = GutterFor(ScrollbarVisibility.Auto);

    public static ScrollGutter GutterFor(ScrollbarVisibility vertical) =>
        ScrollAreaBar.Gutter(vertical, ScrollbarVisibility.Hidden);

    public static ScrollGutter SidewaysGutterFor(ScrollbarVisibility horizontal) =>
        ScrollAreaBar.Gutter(ScrollbarVisibility.Hidden, horizontal);

    public static void ListBar(
        this Ui ui,
        ScrollHandle scroll,
        ScrollbarVisibility visibility,
        float top = 0f,
        float bottom = 0f,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    ) =>
        ui.Component<ScrollAreaBar, ScrollAreaBarProps>(
            new ScrollAreaBarProps
            {
                Handle = scroll,
                Vertical = true,
                Visibility = visibility,
                Shown = ui.IsHovered || ui.IsFocusWithin || ui.IsCapturing,
            },
            ScrollAreaBar.Edge(vertical: true, start: top, end: bottom),
            key,
            file,
            line
        );

    public static void SidewaysListBar(
        this Ui ui,
        ScrollHandle scroll,
        ScrollbarVisibility visibility,
        float right = 0f,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    ) =>
        ui.Component<ScrollAreaBar, ScrollAreaBarProps>(
            new ScrollAreaBarProps
            {
                Handle = scroll,
                Vertical = false,
                Visibility = visibility,
                Shown = ui.IsHovered || ui.IsFocusWithin || ui.IsCapturing,
            },
            ScrollAreaBar.Edge(vertical: false, end: right),
            key,
            file,
            line
        );
}

internal interface IRoving
{
    NodeRef Ref { get; }
}

[FramePath]
internal struct RovingList<T>
    where T : class, IRoving
{
    SharedList<T> _items;

    public readonly int Count => _items.Count;

    public readonly T this[int index] => _items[index];

    public void Add(T item) => _items.Add(item);

    public int Remove(T item)
    {
        var at = IndexOf(item);
        if (at >= 0)
            _items.RemoveAt(at);
        return at;
    }

    public readonly int IndexOf(T? item)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (ReferenceEquals(_items[i], item))
                return i;
        }
        return -1;
    }

    public readonly T? Focused()
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (_items[i].Ref.Node is { } node && (node.States & InputStates.Focused) != 0)
                return _items[i];
        }
        return null;
    }

    public static bool Eligible(T item, Node? within) =>
        item.Ref.Node is { Parent: not null } node
        && (node.States & InputStates.Disabled) == 0
        && UiView.Shown(node, within);

    public readonly int Step(int from, int step, bool wraps, Node? within)
    {
        var count = _items.Count;
        var at = from;
        for (var n = 0; n < count; n++, at += step)
        {
            if ((uint)at >= (uint)count)
            {
                if (!wraps)
                    return -1;
                at = (at % count + count) % count;
            }
            if (Eligible(_items[at], within))
                return at;
        }
        return -1;
    }

    public readonly void Order()
    {
        var items = _items.AsSpan();
        for (var i = 0; i < items.Length; i++)
        {
            if (items[i].Ref.Node is not { Parent: not null })
                return;
        }
        for (var i = 1; i < items.Length; i++)
        {
            var row = items[i];
            var j = i - 1;
            while (j >= 0 && TreeOrder.Before(row.Ref.Node, items[j].Ref.Node))
            {
                items[j + 1] = items[j];
                j--;
            }
            items[j + 1] = row;
        }
    }

    public void Release() => _items.Release();
}

[FramePath]
internal static class TreeOrder
{
    public static bool Before(Node? a, Node? b)
    {
        if (a is null || b is null)
            return false;
        var depthA = Depth(a);
        var depthB = Depth(b);
        var x = a;
        var y = b;
        for (; depthA > depthB && x.Parent is { } up; depthA--)
            x = up;
        for (; depthB > depthA && y.Parent is { } up; depthB--)
            y = up;
        if (ReferenceEquals(x, y))
            return ReferenceEquals(a, x) && !ReferenceEquals(a, b);
        while (!ReferenceEquals(x.Parent, y.Parent))
        {
            if (x.Parent is null || y.Parent is null)
                return false;
            x = x.Parent;
            y = y.Parent;
        }
        if (x.Parent is not { } parent)
            return false;
        foreach (var child in parent.Children)
        {
            if (ReferenceEquals(child, x))
                return true;
            if (ReferenceEquals(child, y))
                return false;
        }
        return false;
    }

    static int Depth(Node node)
    {
        var depth = 0;
        for (var at = node.Parent; at is not null; at = at.Parent)
            depth++;
        return depth;
    }
}

[FramePath]
internal static class ListPicks
{
    public static bool Picks(in SelectionChange change, UiKey value) =>
        change.Action == SelectionAction.Replace && change.Key != value;
}

[FramePath]
internal readonly record struct RowPaint(Paint Fill, Paint Text)
{
    public static RowPaint Of(
        UiTheme t,
        bool selected,
        bool filled,
        bool pressed,
        bool lit,
        bool disabled
    ) =>
        new(
            selected && filled ? t.Color(ComponentColor.RowBgSelected)
                : pressed ? t.Color(ColorToken.StatePressed)
                : lit ? t.Color(ColorToken.StateHover)
                : default(Paint),
            disabled ? t.Color(ColorToken.FgDisabled)
                : selected ? t.Color(ColorToken.FgAccent)
                : default(Paint)
        );
}

[FramePath]
internal readonly record struct ListBars(float Beside, float Under)
{
    public static ListBars Of(
        ScrollHandle rows,
        ScrollbarVisibility vertical,
        ScrollHandle sideways,
        ScrollbarVisibility horizontal
    ) =>
        new(
            ScrollAreaBar.Shows(rows, vertical, vertical: true) ? ScrollAreaBar.Space : 0f,
            ScrollAreaBar.Shows(sideways, horizontal, vertical: false) ? ScrollAreaBar.Space : 0f
        );
}

[FramePath]
internal struct ItemsSubscription
{
    IItemsSource? _source;

    public readonly IItemsSource? Source => _source;

    public bool Switch(IItemsSource? source, IItemsSourceListener listener)
    {
        if (ReferenceEquals(source, _source))
            return false;
        _source?.RemoveListener(listener);
        _source = source;
        source?.AddListener(listener);
        return true;
    }
}

[FramePath]
internal static class ItemKeys
{
    public static int IndexOfKey<TItem>(
        this IItemsSource<TItem> source,
        UiKey key,
        KeyOf<TItem> itemKey,
        int hint = -1
    )
    {
        if (!key.IsKeyed)
            return -1;
        var count = source.Count;
        if (hint >= 0 && hint < count && Is(source.ItemAt(hint), key, itemKey))
            return hint;
        for (var i = 0; i < count; i++)
        {
            if (Is(source.ItemAt(i), key, itemKey))
                return i;
        }
        return -1;
    }

    static bool Is<TItem>(TItem item, UiKey key, KeyOf<TItem> itemKey) =>
        item is not null && itemKey.Read(item) == key;
}

/// <summary>The items of a source whose text contains a query, ignoring case, in the source's order; every item for an
/// empty one. A null item is never shown. It tells its listeners a reset whenever it matches again, and a render that read
/// <see cref="ShownCount"/> or <see cref="Query"/> renders again.</summary>
[FramePath]
internal sealed class TextMatches<TItem> : IItemsSource<TItem>, IItemsSourceListener, IObservable
{
    IItemsSource<TItem>? _source;
    Query<TItem, TextValue> _text;
    char[]? _query;
    int _queryLength;
    int[]? _map;
    int _count;
    ItemsSourceListeners _listeners;
    ObserverSet _observers;

    public ref ObserverSet Observers => ref _observers;

    public int Count => _count;

    public int ShownCount
    {
        get
        {
            Observation.Read(this, 0);
            return _count;
        }
    }

    public ReadOnlySpan<char> Query
    {
        get
        {
            Observation.Read(this, 0);
            return _query.AsSpan(0, _queryLength);
        }
    }

    public object? this[int index] =>
        _source is { } source && _map is { } map
            ? source[map[index]]
            : throw new ArgumentOutOfRangeException(nameof(index));

    public TItem ItemAt(int index) =>
        _source is { } source && _map is { } map
            ? source.ItemAt(map[index])
            : throw new ArgumentOutOfRangeException(nameof(index));

    public int IndexOf(object? item)
    {
        if (_source is not { } source || _map is not { } map)
            return -1;
        var at = source.IndexOf(item);
        if (at < 0)
            return -1;
        var shown = Array.BinarySearch(map, 0, _count, at);
        return shown >= 0 ? shown : -1;
    }

    public void Bind(IItemsSource<TItem> source, Query<TItem, TextValue> text)
    {
        if (ReferenceEquals(source, _source) && text == _text)
            return;
        if (!ReferenceEquals(source, _source))
        {
            _source?.RemoveListener(this);
            source.AddListener(this);
            _source = source;
        }
        _text = text;
        Refilter();
    }

    public void Match(ReadOnlySpan<char> query)
    {
        if (query.SequenceEqual(_query.AsSpan(0, _queryLength)))
            return;
        SharedArrays<char>.Grow(ref _query, query.Length, 0);
        query.CopyTo(_query);
        _queryLength = query.Length;
        Refilter();
    }

    // The count follows what was written, so a text that throws leaves the matches found before it.
    void Refilter()
    {
        var source = _source;
        var text = _text;
        var count = source?.Count ?? 0;
        SharedArrays<int>.Grow(ref _map, count, 0);
        var shown = 0;
        var query = _query.AsSpan(0, _queryLength);
        try
        {
            for (var i = 0; i < count && source is not null; i++)
            {
                var item = source.ItemAt(i);
                if (
                    item is not null
                    && (
                        query.IsEmpty
                        || !text.IsEmpty
                            && text.Ask(item, default)
                                .Span.Contains(query, StringComparison.OrdinalIgnoreCase)
                    )
                )
                    _map[shown++] = i;
            }
        }
        finally
        {
            _count = shown;
            try
            {
                _listeners.Raise(this, ItemsChange.Reset);
            }
            finally
            {
                _observers.Notify(this, 0);
            }
        }
    }

    public void AddListener(IItemsSourceListener listener) => _listeners.Add(listener);

    public void RemoveListener(IItemsSourceListener listener) => _listeners.Remove(listener);

    void IItemsSourceListener.OnItemsChanged(IItemsSource source, in ItemsChange change) =>
        Refilter();

    public void Release()
    {
        _source?.RemoveListener(this);
        _source = null;
        _text = default;
        _count = 0;
        _queryLength = 0;
        SharedArrays<char>.Release(ref _query);
        SharedArrays<int>.Release(ref _map);
    }
}

/// <summary>The keys a list shows selected: one key, or none.</summary>
[FramePath]
internal sealed class KeySelection : ISelection
{
    internal UiKey Key;

    public int Version => 0;

    public bool Contains(UiKey key) => Key.IsKeyed && key == Key;
}

/// <summary>Two <see cref="KeySelection"/>s taken in turn, so a list handed the other one re-reads which rows are
/// selected whenever the key changes.</summary>
[FramePath]
internal sealed class ShownKey
{
    readonly KeySelection _one = new();
    readonly KeySelection _other = new();
    KeySelection _shown;

    public ShownKey() => _shown = _one;

    public ISelection Of(UiKey key)
    {
        if (_shown.Key != key)
        {
            _shown = ReferenceEquals(_shown, _one) ? _other : _one;
            _shown.Key = key;
        }
        return _shown;
    }
}

/// <summary>An app's selection seen through a view of its own, so a list never takes it for a set it may skip a
/// repeated pick on, and a new view whenever the app hands over another selection.</summary>
[FramePath]
internal sealed class ShownSelection
{
    readonly View _one = new();
    readonly View _other = new();
    View _shown;

    public ShownSelection() => _shown = _one;

    public void Clear()
    {
        _one.Inner = null;
        _other.Inner = null;
    }

    public ISelection Of(ISelection? selection)
    {
        if (!ReferenceEquals(_shown.Inner, selection))
        {
            _shown = ReferenceEquals(_shown, _one) ? _other : _one;
            _shown.Inner = selection;
        }
        return _shown;
    }

    sealed class View : ISelection
    {
        internal ISelection? Inner;

        public int Version => Inner?.Version ?? 0;

        public bool Contains(UiKey key) => Inner is { } inner && Selections.Holds(inner, key);
    }
}

/// <summary>A set of keys a component keeps for itself; every read is tracked, and a change notifies.</summary>
[FramePath]
internal sealed class KeySet : ObservableObject, ISelection
{
    static readonly PropertyChangedEventArgs VersionChanged = PropertyChangedArgs.For(
        nameof(Version)
    );

    readonly HashSet<UiKey> _keys = [];
    int _version;

    public int Version
    {
        get
        {
            Observation.Read(this, 0);
            return _version;
        }
    }

    public int Count
    {
        get
        {
            Observation.Read(this, 0);
            return _keys.Count;
        }
    }

    public bool Contains(UiKey key)
    {
        Observation.Read(this, 0);
        return _keys.Contains(key);
    }

    public void Toggle(UiKey key)
    {
        if (!key.IsKeyed)
            return;
        if (!_keys.Remove(key))
            _keys.Add(key);
        Changed();
    }

    public void Set(UiKey key, bool on)
    {
        if (key.IsKeyed && (on ? _keys.Add(key) : _keys.Remove(key)))
            Changed();
    }

    public void Clear()
    {
        if (_keys.Count == 0)
            return;
        _keys.Clear();
        Changed();
    }

    public void Release()
    {
        Clear();
        _keys.TrimExcess();
    }

    public bool SetEquals(KeySet other)
    {
        Observation.Read(this, 0);
        Observation.Read(other, 0);
        if (_keys.Count != other._keys.Count)
            return false;
        foreach (var key in other._keys)
        {
            if (!_keys.Contains(key))
                return false;
        }
        return true;
    }

    public void CopyFrom(KeySet other)
    {
        if (SetEquals(other))
            return;
        _keys.Clear();
        foreach (var key in other._keys)
            _keys.Add(key);
        Changed();
    }

    void Changed()
    {
        _version++;
        NotifyObservers(0);
        OnPropertyChanged(VersionChanged);
    }
}
