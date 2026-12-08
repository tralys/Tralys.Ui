using Tralys.Ui.Mvvm;

namespace Tralys.Ui.Tests;

/// <summary>A list's items that count who listens to them, passing on its changes, and a reset on demand.</summary>
internal sealed class Counted<T>(ObservableList<T> items) : IItemsSource<T>, IItemsSourceListener
    where T : class
{
    readonly IItemsSource<T> _items = ItemsSource.From(items);
    ItemsSourceListeners _listeners;

    public ObservableList<T> Items { get; } = items;

    public int Listeners { get; private set; }

    public int Count => Items.Count;

    public object? this[int index] => Items[index];

    public T ItemAt(int index) => Items[index];

    public int IndexOf(object? item) => item is T at ? Items.IndexOf(at) : -1;

    public void AddListener(IItemsSourceListener listener)
    {
        if (Listeners++ == 0)
            _items.AddListener(this);
        _listeners.Add(listener);
    }

    public void RemoveListener(IItemsSourceListener listener)
    {
        _listeners.Remove(listener);
        if (--Listeners == 0)
            _items.RemoveListener(this);
    }

    public void Reset() => _listeners.Raise(this, ItemsChange.Reset);

    public void OnItemsChanged(IItemsSource source, in ItemsChange change) =>
        _listeners.Raise(this, change);
}

internal sealed class Deaf : IItemsSourceListener
{
    public void OnItemsChanged(IItemsSource source, in ItemsChange change) { }
}
