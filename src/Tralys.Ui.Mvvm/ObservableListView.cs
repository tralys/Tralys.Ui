namespace Tralys.Ui.Mvvm;

/// <summary>Makes <see cref="ObservableListView{TItem, TRow}"/>s.</summary>
public static class ObservableListView
{
    /// <summary>The rows <paramref name="transform"/> makes of <paramref name="items"/>, kept in step with them; the
    /// source owns the rows, and disposes each as its item leaves. A change to what its filter read is heard on the
    /// thread of <paramref name="dispatcher"/>, posted there from any other.</summary>
    public static ObservableListView<TItem, TRow> ToView<TItem, TRow>(
        this ObservableList<TItem> items,
        Query<TItem, TRow> transform,
        IUiDispatcher? dispatcher = null
    )
        where TRow : class
    {
        if (transform.IsEmpty)
            throw new ArgumentException("A view makes its rows with something.", nameof(transform));
        return new ObservableListView<TItem, TRow>(items, transform, dispatcher);
    }

    /// <summary>The items themselves as rows, to filter in place; the source owns none of them. A change to what its
    /// filter read is heard on the thread of <paramref name="dispatcher"/>, posted there from any other.</summary>
    public static ObservableListView<T, T> ToView<T>(
        this ObservableList<T> items,
        IUiDispatcher? dispatcher = null
    )
        where T : class => new(items, default, dispatcher);
}

/// <summary>The rows of an <see cref="ObservableList{T}"/>, kept in step with its items, which a filter shows or hides
/// in place. The filter's reads are tracked: a change to what it read of one item checks that item's row again, and
/// every row whose filter read that item, and any other checks every row, so a filter reading a query re-runs as the
/// query changes. Each change names only the rows it touched, and reading which rows it shows is tracked too.</summary>
public sealed class ObservableListView<TItem, TRow>
    : IFilteredRows,
        IListMirror<TItem>,
        IChangeObserver,
        IObservable,
        IDisposable
    where TRow : class
{
    const int Claimed = -2;

    static readonly IEqualityComparer<object> SameItem = typeof(TItem).IsValueType
        ? EqualityComparer<object>.Default
        : ReferenceEqualityComparer.Instance;

    static readonly bool ItemsObservable =
        !typeof(TItem).IsValueType
        && (!typeof(TItem).IsSealed || typeof(IObservable).IsAssignableFrom(typeof(TItem)));

    readonly ObservableList<TItem> _items;
    readonly Query<TItem, TRow> _transform;
    readonly ObservableList<TRow> _rows;
    readonly RowsView _rowsView;
    readonly IDisposable _subscription;
    bool[] _shown = [];
    bool[] _matches = [];
    int _shownCount;
    TRow[] _made = [];
    Query<TItem, bool> _filter;
    Dependencies _dependencies;
    ObserverSet _observers;
    Dictionary<object, int>? _indexes;
    bool _indexesStale = true;
    Reading[] _readings = [];
    int _readingCount;
    HashSet<object?>? _rechecking;
    Dictionary<object, int>? _departedRows;
    int[] _sameDeparted = [];
    int[] _kept = [];
    bool _readsItems;
    int _departed;
    bool _disposed;

    internal ObservableListView(
        ObservableList<TItem> items,
        Query<TItem, TRow> transform,
        IUiDispatcher? dispatcher
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = items;
        _transform = transform;
        _dependencies = new Dependencies(dispatcher);
        _rows = transform.IsEmpty
            ? (ObservableList<TRow>)(object)items
            : new ObservableList<TRow>();
        _rowsView = new RowsView(_rows);
        _subscription = items.Mirror(this);
        var held = default(HeldFault);
        Rebuild([], ref held);
        held.Rethrow();
    }

    /// <summary>Every row, shown or hidden, in the order of their items; none once disposed.</summary>
    public IReadOnlyList<TRow> Rows => _disposed ? [] : _rows;

    IReadOnlyList<object> IFilteredRows.Rows => _rowsView;

    public int ShownCount
    {
        get
        {
            Observation.Read(this, 0);
            return _shownCount;
        }
    }

    public event RowsChangedHandler? Changed;

    ref Dependencies IChangeObserver.Dependencies => ref _dependencies;

    ref ObserverSet IObservable.Observers => ref _observers;

    public bool IsShown(int index)
    {
        Observation.Read(this, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(
            (uint)index,
            (uint)Rows.Count,
            nameof(index)
        );
        return _shown[index];
    }

    /// <summary>Whether <paramref name="row"/> is among the rows and the filter shows it.</summary>
    public bool IsShown(TRow row)
    {
        Observation.Read(this, 0);
        if (_disposed)
            return false;
        var rows = _rows.Items;
        for (var i = 0; i < rows.Length; i++)
        {
            if (ReferenceEquals(rows[i], row))
                return _shown[i];
        }
        return false;
    }

    /// <summary>Shows only the rows whose item <paramref name="filter"/> accepts, every row when it is empty. A
    /// <paramref name="filter"/> that throws with no <c>OnFault</c> to take it leaves the last one in place.</summary>
    public ObservableListView<TItem, TRow> Filter(Query<TItem, bool> filter)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        MatchAll(filter);
        _filter = filter;
        ShowMatched();
        return this;
    }

    /// <summary>Checks every row against the filter again, for a filter that reads what is not tracked.</summary>
    public void Refresh()
    {
        if (_disposed)
            return;
        MatchAll(_filter);
        ShowMatched();
    }

    void MatchAll(Query<TItem, bool> filter)
    {
        var items = _items.Items;
        Grow(ref _matches, items.Length);
        var readings = _readingCount;
        var scope = Observation.Track(this);
        try
        {
            for (var i = 0; i < items.Length; i++)
                _matches[i] = Matches(filter, items[i]);
        }
        catch
        {
            scope.Complete(keepDropped: true);
            throw;
        }
        scope.Dispose();
        DropReadingsBefore(readings);
    }

    void ShowMatched()
    {
        var count = _items.Items.Length;
        var flipped = false;
        for (var i = 0; i < count; i++)
            flipped |= SetShown(i, _matches[i]);
        _departed = 0;

        if (flipped)
            Raise(RowChange.Matched(0, count));
    }

    /// <summary>Checks the row at <paramref name="index"/> against the filter again, for a filter that reads what is
    /// not tracked.</summary>
    public void Refresh(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(
            (uint)index,
            (uint)_items.Items.Length,
            nameof(index)
        );
        if (!_disposed && SetShown(index, MatchTracked(_items.Items[index])))
            Raise(RowChange.Matched(index, 1));
    }

    void IChangeObserver.OnChanged(object source, int property)
    {
        if (_disposed || _filter.IsEmpty)
            return;

        // The filter read the items' shape, which only the structural change that follows brings up to date.
        if (ReferenceEquals(source, _items))
        {
            _readsItems = true;
            return;
        }

        var index = IndexOfItem(source);
        if (index < 0)
        {
            Refresh();
            return;
        }

        if (IsReadByOtherRows(source))
            RefreshReaders(source);
        else
            Refresh(index);
    }

    bool IsReadByOtherRows(object item)
    {
        for (var i = 0; i < _readingCount; i++)
        {
            if (ReferenceEquals(_readings[i].Source, item))
                return true;
        }
        return false;
    }

    void RefreshReaders(object item)
    {
        var rechecking = Rechecking;
        rechecking.Add(item);
        var readings = _readingCount;
        for (var i = 0; i < readings; i++)
        {
            var reading = _readings[i];
            if (!ReferenceEquals(reading.Source, item))
                continue;
            if (IndexOfItem(reading.Reader) < 0)
            {
                rechecking.Clear();
                Refresh();
                return;
            }
            rechecking.Add(reading.Reader);
        }

        var items = _items.Items;
        Grow(ref _matches, items.Length);
        var scope = Observation.Track(this);
        try
        {
            foreach (var reader in rechecking)
            {
                var row = IndexOfItem(reader);
                _matches[row] = Matches(_filter, items[row]);
            }
        }
        catch
        {
            scope.Complete(keepDropped: true);
            rechecking.Clear();
            throw;
        }
        scope.Complete(keepDropped: true);

        var first = items.Length;
        var last = -1;
        foreach (var reader in rechecking)
        {
            var row = IndexOfItem(reader);
            if (!SetShown(row, _matches[row]))
                continue;
            first = Math.Min(first, row);
            last = Math.Max(last, row);
        }
        DropReadingsBefore(readings, rechecking);
        rechecking.Clear();

        if (last >= 0)
            Raise(RowChange.Matched(first, last - first + 1));
    }

    /// <summary>Stops following the items and empties the view, telling its readers once, before the rows it made
    /// are disposed: the items may change after, and a reader still holding the view must not see them.</summary>
    public void Dispose()
    {
        var held = default(HeldFault);
        Dispose(ref held);
        held.Rethrow();
    }

    void Dispose(ref HeldFault held)
    {
        if (_disposed)
            return;
        _disposed = true;
        _subscription.Dispose();
        _dependencies.Clear();
        DropReadingsBefore(_readingCount);
        _rowsView.Detach();
        _shown = [];
        _shownCount = 0;
        Raise(RowChange.Reset, ref held);
        Changed = null;
        if (!_transform.IsEmpty)
            DisposeRows(_rows.Items, ref held);
    }

    void IListMirror<TItem>.Mirror(ObservableList<TItem> _, in ListChange<TItem> change)
    {
        if (_disposed)
            return;

        _indexesStale = true;
        var held = default(HeldFault);
        RowChange rows;
        switch (change.Kind)
        {
            case ListChangeKind.Add:
                Inserted(change.NewIndex, change.NewItems, ref held);
                rows = RowChange.Added(change.NewIndex, change.Count);
                break;
            case ListChangeKind.Remove:
                Removed(change.OldIndex, change.Count, ref held);
                rows = RowChange.Removed(change.OldIndex, change.Count);
                break;
            case ListChangeKind.Replace:
                Replaced(change.NewIndex, change.NewItems, ref held);
                rows = RowChange.Replaced(change.NewIndex, change.Count);
                break;
            case ListChangeKind.Move:
                Moved(change.OldIndex, change.NewIndex, ref held);
                rows = RowChange.Moved(change.OldIndex, change.NewIndex, 1);
                break;
            default:
                Rebuild(change.OldItems, ref held);
                rows = RowChange.Reset;
                break;
        }

        Raise(rows, ref held);
        // A full pass drops the links to departed items, so it runs once a quarter of the rows have left.
        if (_readsItems || (!_filter.IsEmpty && _departed > Math.Max(16, _items.Items.Length / 4)))
        {
            _readsItems = false;
            try
            {
                Refresh();
            }
            catch (Exception fault)
            {
                held.Hold(fault);
            }
        }
        held.Rethrow();
    }

    void Inserted(int index, ReadOnlySpan<TItem> items, ref HeldFault held)
    {
        var count = items.Length;
        var size = _rows.Items.Length + (_transform.IsEmpty ? 0 : count);
        Grow(ref _shown, size);
        Array.Copy(_shown, index, _shown, index + count, size - count - index);
        MatchRange(index, items, ref held);

        if (_transform.IsEmpty || !MakeRows(items, ref held))
            return;
        try
        {
            _rows.InsertRange(index, _made.AsSpan(0, count));
        }
        catch (Exception fault)
        {
            held.Hold(fault);
        }
        Array.Clear(_made, 0, count);
    }

    void Removed(int index, int count, ref HeldFault held)
    {
        _departed += count;
        for (var i = index; i < index + count; i++)
        {
            if (_shown[i])
                _shownCount--;
        }
        var size = _rows.Items.Length - (_transform.IsEmpty ? 0 : count);
        Array.Copy(_shown, index + count, _shown, index, size - index);

        if (_transform.IsEmpty)
            return;
        Grow(ref _made, count);
        _rows.Items.Slice(index, count).CopyTo(_made);
        try
        {
            _rows.RemoveRange(index, count);
        }
        catch (Exception fault)
        {
            held.Hold(fault);
        }
        DisposeRows(_made.AsSpan(0, count), ref held);
        Array.Clear(_made, 0, count);
    }

    void Replaced(int index, ReadOnlySpan<TItem> items, ref HeldFault held)
    {
        var count = items.Length;
        _departed += count;
        for (var i = index; i < index + count; i++)
        {
            if (_shown[i])
                _shownCount--;
            _shown[i] = false;
        }
        MatchRange(index, items, ref held);

        if (_transform.IsEmpty || !MakeRows(items, ref held))
            return;
        for (var i = 0; i < count; i++)
        {
            var old = _rows[index + i];
            try
            {
                _rows[index + i] = _made[i];
            }
            catch (Exception fault)
            {
                held.Hold(fault);
            }
            _made[i] = old;
        }
        DisposeRows(_made.AsSpan(0, count), ref held);
        Array.Clear(_made, 0, count);
    }

    void Moved(int from, int to, ref HeldFault held)
    {
        var shown = _shown[from];
        if (from < to)
            Array.Copy(_shown, from + 1, _shown, from, to - from);
        else
            Array.Copy(_shown, to, _shown, to + 1, from - to);
        _shown[to] = shown;

        if (_transform.IsEmpty)
            return;
        try
        {
            _rows.Move(from, to);
        }
        catch (Exception fault)
        {
            held.Hold(fault);
        }
    }

    void Rebuild(ReadOnlySpan<TItem> departed, ref HeldFault held)
    {
        var items = _items.Items;
        _shown = new bool[items.Length];
        _shownCount = 0;
        _dependencies.Clear();
        DropReadingsBefore(_readingCount);
        _readsItems = false;
        _departed = 0;
        MatchRange(0, items, ref held);

        if (_transform.IsEmpty)
            return;
        var rows = _rows.Items;
        KeepRows(departed, items);
        if (!MakeRows(items, ref held, _kept.AsSpan(0, items.Length)))
            return;

        var leaving = items.Length;
        Grow(ref _made, leaving + rows.Length);
        for (var i = 0; i < items.Length; i++)
        {
            if (_kept[i] >= 0)
                _made[i] = rows[_kept[i]];
        }
        for (var i = 0; i < rows.Length; i++)
        {
            if (_sameDeparted[i] != Claimed)
                _made[leaving++] = rows[i];
        }
        try
        {
            _rows.ReplaceAll(_made.AsSpan(0, items.Length));
        }
        catch (Exception fault)
        {
            held.Hold(fault);
        }
        DisposeRows(_made.AsSpan(items.Length, leaving - items.Length), ref held);
        Array.Clear(_made, 0, leaving);
    }

    void KeepRows(ReadOnlySpan<TItem> departed, ReadOnlySpan<TItem> items)
    {
        var rows = _departedRows ??= new Dictionary<object, int>(SameItem);
        Grow(ref _sameDeparted, departed.Length);
        for (var i = departed.Length - 1; i >= 0; i--)
        {
            _sameDeparted[i] = -1;
            if (departed[i] is not { } item)
                continue;
            if (rows.TryGetValue(item, out var next))
                _sameDeparted[i] = next;
            rows[item] = i;
        }

        Grow(ref _kept, items.Length);
        for (var i = 0; i < items.Length; i++)
        {
            _kept[i] = -1;
            if (items[i] is not { } item || !rows.TryGetValue(item, out var row) || row < 0)
                continue;
            _kept[i] = row;
            rows[item] = _sameDeparted[row];
            _sameDeparted[row] = Claimed;
        }
        rows.Clear();
    }

    void MatchRange(int index, ReadOnlySpan<TItem> items, ref HeldFault held)
    {
        if (_filter.IsEmpty)
        {
            for (var i = 0; i < items.Length; i++)
                _shown[index + i] = true;
            _shownCount += items.Length;
            return;
        }

        var scope = Observation.Track(this);
        try
        {
            for (var i = 0; i < items.Length; i++)
            {
                var shown = Matches(items[i], ref held);
                _shown[index + i] = shown;
                if (shown)
                    _shownCount++;
            }
        }
        finally
        {
            scope.Complete(keepDropped: true);
        }
    }

    bool MatchTracked(TItem item)
    {
        var readings = _readingCount;
        var scope = Observation.Track(this);
        bool matched;
        try
        {
            matched = Matches(_filter, item);
        }
        finally
        {
            scope.Complete(keepDropped: true);
        }

        if (readings > 0)
        {
            var rechecking = Rechecking;
            rechecking.Add(item);
            DropReadingsBefore(readings, rechecking);
            rechecking.Clear();
        }
        return matched;
    }

    bool Matches(TItem item, ref HeldFault held)
    {
        try
        {
            return Matches(_filter, item);
        }
        catch (Exception fault)
        {
            held.Hold(fault);
            return false;
        }
    }

    bool Matches(Query<TItem, bool> filter, TItem item)
    {
        if (filter.IsEmpty)
            return true;
        var from = ItemsObservable ? _dependencies.Split() : -1;
        try
        {
            return filter.Ask(item, false);
        }
        finally
        {
            if (from >= 0)
                NoteReadings(item, from);
        }
    }

    void NoteReadings(TItem item, int from)
    {
        foreach (var entry in _dependencies.Recorded(from))
        {
            if (entry.Source is not TItem || ReferenceEquals(entry.Source, item))
                continue;
            Grow(ref _readings, _readingCount + 1);
            _readings[_readingCount++] = new Reading(entry.Source, item);
        }
    }

    void DropReadingsBefore(int before, HashSet<object?>? readers = null)
    {
        var kept = 0;
        for (var i = 0; i < _readingCount; i++)
        {
            var reading = _readings[i];
            if (i < before && (readers is null || readers.Contains(reading.Reader)))
                continue;
            _readings[kept++] = reading;
        }
        Array.Clear(_readings, kept, _readingCount - kept);
        _readingCount = kept;
    }

    HashSet<object?> Rechecking => _rechecking ??= new(ReferenceEqualityComparer.Instance);

    // A transform that throws leaves its item with no row, so the view stops following its list rather than show rows
    // out of step with the items.
    bool MakeRows(ReadOnlySpan<TItem> items, ref HeldFault held, ReadOnlySpan<int> kept = default)
    {
        Grow(ref _made, items.Length);
        for (var made = 0; made < items.Length; made++)
        {
            if (!kept.IsEmpty && kept[made] >= 0)
                continue;
            if (!_transform.TryAsk(items[made], out var row, out var fault) || row is null)
                fault ??= new InvalidOperationException(
                    "A view's transform made no row for an item, or its state is gone."
                );
            else
            {
                _made[made] = row;
                continue;
            }
            DisposeRows(_made.AsSpan(0, made), ref held);
            Array.Clear(_made, 0, made);
            Dispose(ref held);
            if (!UserCode.Claim(fault))
                held.Hold(fault);
            return false;
        }
        return true;
    }

    bool SetShown(int index, bool shown)
    {
        if (_shown[index] == shown)
            return false;
        _shown[index] = shown;
        _shownCount += shown ? 1 : -1;
        return true;
    }

    // Built again only after the items change, so a run of item changes looks each one up at once.
    int IndexOfItem(object? source)
    {
        if (source is not TItem)
            return -1;

        var indexes = _indexes ??= new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        if (_indexesStale)
        {
            indexes.Clear();
            var items = _items.Items;
            for (var i = 0; i < items.Length; i++)
            {
                if (items[i] is { } item && !indexes.TryAdd(item, i))
                    indexes[item] = -1;
            }
            _indexesStale = false;
        }
        return indexes.TryGetValue(source, out var index) ? index : -1;
    }

    static void DisposeRows(ReadOnlySpan<TRow> rows, ref HeldFault held)
    {
        for (var i = 0; i < rows.Length; i++)
            if (rows[i] is IDisposable disposable)
                UserCode.Tell(ref held, disposable, 0, 0, static (d, _, _) => d.Dispose());
    }

    void Raise(in RowChange change)
    {
        var held = default(HeldFault);
        Raise(change, ref held);
        held.Rethrow();
    }

    void Raise(in RowChange change, ref HeldFault held)
    {
        _observers.Notify(this, 0, ref held);
        UserCode.Raise(
            ref held,
            Changed,
            this,
            change,
            static (handler, rows, change) => handler(rows, in change)
        );
    }

    readonly record struct Reading(object Source, object? Reader);

    sealed class RowsView(ObservableList<TRow> rows) : IReadOnlyList<object>
    {
        IReadOnlyList<TRow> _rows = rows;

        public object this[int index] => _rows[index];

        public int Count => _rows.Count;

        public void Detach() => _rows = [];

        public IEnumerator<object> GetEnumerator()
        {
            foreach (var row in _rows)
                yield return row;
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    static void Grow<T>(ref T[] array, int needed)
    {
        if (array.Length >= needed)
            return;
        var grown = new T[Math.Max(needed, array.Length * 2)];
        Array.Copy(array, grown, array.Length);
        array = grown;
    }
}
