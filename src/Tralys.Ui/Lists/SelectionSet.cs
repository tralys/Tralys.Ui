using System.ComponentModel;

namespace Tralys.Ui.Mvvm;

/// <summary>The keys a list shows selected, changed only by applying the changes the list asks for. Every member reads
/// <see cref="Version"/>, so each read is tracked.</summary>
[FramePath]
public sealed class SelectionSet : ObservableObject, ISelection
{
    static readonly PropertyChangedEventArgs VersionChanged = PropertyChangedArgs.For(
        nameof(Version)
    );

    readonly HashSet<UiKey> _keys = [];
    int _version;

    /// <summary>Changes whenever the keys do.</summary>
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

    /// <summary>The one key, when there is exactly one; else null.</summary>
    public UiKey? Single
    {
        get
        {
            Observation.Read(this, 0);
            if (_keys.Count != 1)
                return null;
            foreach (var key in _keys)
                return key;
            return null;
        }
    }

    public bool Contains(UiKey key)
    {
        Observation.Read(this, 0);
        return _keys.Contains(key);
    }

    public KeyEnumerator GetEnumerator()
    {
        Observation.Read(this, 0);
        return new KeyEnumerator(_keys.GetEnumerator());
    }

    /// <summary>Applies <paramref name="change"/>, reading the keys of <paramref name="items"/> for a range or all,
    /// which leave out those the list that asked holds disabled.</summary>
    public void Apply<TItem>(in SelectionChange change, IItemsSource<TItem> items, KeyOf<TItem> key)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (key.IsEmpty)
            throw new ArgumentException("A selection keys its items with something.", nameof(key));
        var changed = false;
        var enabled = change.Enabled as IEnabledItems<TItem>;
        switch (change.Action)
        {
            case SelectionAction.Replace:
                changed = Replace(change.Key);
                break;
            case SelectionAction.Toggle when change.Key.IsKeyed:
                if (!_keys.Remove(change.Key))
                    _keys.Add(change.Key);
                changed = true;
                break;
            case SelectionAction.Range:
                changed = Range(change.Anchor, change.Key, items, key, enabled);
                break;
            case SelectionAction.All:
                changed = Add(items, key, enabled, 0, items.Count);
                break;
            case SelectionAction.Clear:
                changed = _keys.Count > 0;
                _keys.Clear();
                break;
        }
        if (!changed)
            return;
        _version++;
        NotifyObservers(0);
        OnPropertyChanged(VersionChanged);
    }

    bool Replace(UiKey key)
    {
        if (_keys.Count == 1 && _keys.Contains(key))
            return false;
        var changed = _keys.Count > 0;
        _keys.Clear();
        if (key.IsKeyed)
            changed |= _keys.Add(key);
        return changed;
    }

    bool Range<TItem>(
        UiKey anchor,
        UiKey to,
        IItemsSource<TItem> items,
        KeyOf<TItem> key,
        IEnabledItems<TItem>? enabled
    )
    {
        var from = -1;
        var end = -1;
        var count = items.Count;
        for (var i = 0; i < count && (from < 0 || end < 0); i++)
        {
            var at = key.Read(items.ItemAt(i));
            if (at == anchor)
                from = i;
            if (at == to)
                end = i;
        }
        if (from < 0 || end < 0)
            return Replace(to);
        if (from > end)
            (from, end) = (end, from);
        Add(items, key, enabled, from, end - from + 1, clear: true);
        return true;
    }

    // Every key is read before the set changes, so a read that throws leaves it as it was.
    bool Add<TItem>(
        IItemsSource<TItem> items,
        KeyOf<TItem> key,
        IEnabledItems<TItem>? enabled,
        int from,
        int count,
        bool clear = false
    )
    {
        var keys = SharedArrays<UiKey>.Rent(count);
        try
        {
            var read = 0;
            for (var i = 0; i < count; i++)
            {
                var item = items.ItemAt(from + i);
                if (enabled is null || enabled.Enabled(item))
                    keys[read++] = key.Read(item);
            }
            if (clear)
                _keys.Clear();
            var changed = false;
            for (var i = 0; i < read; i++)
                changed |= _keys.Add(keys[i]);
            return changed;
        }
        finally
        {
            SharedArrays<UiKey>.Return(keys);
        }
    }

    /// <summary>Walks the keys without allocating.</summary>
    public struct KeyEnumerator
    {
        HashSet<UiKey>.Enumerator _keys;

        internal KeyEnumerator(HashSet<UiKey>.Enumerator keys) => _keys = keys;

        public readonly UiKey Current => _keys.Current;

        public bool MoveNext() => _keys.MoveNext();
    }
}
