using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Tralys.Ui.Rendering;

namespace Tralys.Ui;

/// <summary>An object the framework pools and reuses. Each time its pool takes it back, or its owner retires it, it
/// takes a new generation, so a handle, callback or posted tick taken of it before then does nothing.</summary>
public abstract class Pooled
{
    int _generation;

    private protected Pooled() { }

    internal int Generation => _generation;

    /// <summary>Whether it waits in its pool, as nothing the view holds ever is.</summary>
    internal bool IsSpare { get; private set; }

    internal void Expire() => _generation++;

    internal void Spare()
    {
        if (IsSpare)
            throw ReturnedTwice(GetType());
        IsSpare = true;
        Expire();
    }

    static InvalidOperationException ReturnedTwice(Type type) =>
        new($"A pooled {type.Name} went back to its pool twice, so two owners would rent it.");

    internal void Rented() => IsSpare = false;
}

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
        PoolMisses.Add();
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

/// <summary>A pooled object held past the frame it was found in: it reads as none once the object takes a new
/// generation, rather than following it into its next use.</summary>
[FramePath]
internal readonly struct Held<T> : IEquatable<Held<T>>
    where T : Pooled
{
    readonly T? _item;
    readonly int _generation;

    public Held(T? item)
        : this(item, item?.Generation ?? 0) { }

    /// <summary>Rebuilds a held object from the parts a callback's state packed.</summary>
    public Held(T? item, int generation)
    {
        _item = item;
        _generation = generation;
    }

    /// <summary>The object while it is still the generation this was taken of.</summary>
    public T? Item => _item is not null && _item.Generation == _generation ? _item : null;

    /// <summary>The object as taken, whatever its generation now, for packing into a callback's state.</summary>
    public T? Taken => _item;

    public int Generation => _generation;

    /// <summary>Whether this was taken of nothing, as against of an object since reused.</summary>
    public bool IsEmpty => _item is null;

    public bool TryGet([NotNullWhen(true)] out T? item)
    {
        item = Item;
        return item is not null;
    }

    public bool Is([NotNullWhen(true)] T? item) =>
        item is not null && ReferenceEquals(_item, item) && item.Generation == _generation;

    public bool Equals(Held<T> other) =>
        ReferenceEquals(_item, other._item) && _generation == other._generation;

    public override bool Equals(object? obj) => obj is Held<T> other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(RuntimeHelpers.GetHashCode(_item), _generation);
}

internal static class CommandBuffers
{
    [ThreadStatic]
    static Stack<RenderCommandBuffer>? t_spares;

    [FramePath]
    public static RenderCommandBuffer Rent()
    {
        if (t_spares is { Count: > 0 } spares)
            return spares.Pop();
        PoolMisses.Add();
        return new RenderCommandBuffer();
    }

    [FramePath]
    public static void Return(RenderCommandBuffer buffer) =>
        (t_spares ??= new Stack<RenderCommandBuffer>()).Push(buffer);
}

/// <summary>A public handle over one <see cref="Held{T}"/> of a pooled cell, which a callback's state packs as the cell
/// and its generation.</summary>
internal interface IHandle;
