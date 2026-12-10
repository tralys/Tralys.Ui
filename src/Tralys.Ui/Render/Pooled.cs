using Tralys.Ui.Rendering;

namespace Tralys.Ui;

[FramePath]
internal sealed class Spares<T>
    where T : Pooled
{
    readonly Stack<T> _items = new();

    public T? TryRent()
    {
        if (_items.Count > 0)
        {
            var item = _items.Pop();
            item.Rented();
            return item;
        }
        PoolMisses.Add(typeof(T));
        return null;
    }

    public void Return(T item)
    {
        item.Spare();
        _items.Push(item);
    }
}

internal static class Pool<T>
    where T : Pooled
{
    [ThreadStatic]
    static Spares<T>? t_spares;

    [FramePath]
    public static T? TryRent() => (t_spares ??= new Spares<T>()).TryRent();

    [FramePath]
    public static void Return(T item) => (t_spares ??= new Spares<T>()).Return(item);
}

internal static class Pool
{
    [FramePath]
    public static T Rent<T>()
        where T : Pooled, new() => Pool<T>.TryRent() ?? new T();
}

[FramePath]
internal sealed class SpareStack<T>
    where T : class, new()
{
    readonly Stack<T> _items = new();

    public T Rent()
    {
        if (_items.TryPop(out var item))
            return item;
        PoolMisses.Add(typeof(T));
        return new T();
    }

    public void Return(T item) => _items.Push(item);
}

internal static class CommandBuffers
{
    [ThreadStatic]
    static SpareStack<RenderCommandBuffer>? t_spares;

    [FramePath]
    public static RenderCommandBuffer Rent() => (t_spares ??= new()).Rent();

    [FramePath]
    public static void Return(RenderCommandBuffer buffer) => (t_spares ??= new()).Return(buffer);
}
