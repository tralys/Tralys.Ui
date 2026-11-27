using System.Runtime.CompilerServices;

namespace Tralys.Ui;

/// <summary>Content a component renders where and when it chooses: a static render delegate and the state it runs on,
/// compared as a <see cref="Callback"/> is. One whose state is a handle or pooled object reused since renders
/// nothing.</summary>
[FramePath]
public readonly struct Slot : IEquatable<Slot>
{
    readonly CallbackCore _core;

    Slot(in CallbackCore core) => _core = core;

    public static Slot Of([FramePath] Action<Ui> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        return Of(render, static (ui, run) => run(ui));
    }

    /// <summary>Renders with <paramref name="state"/>: a class, a ui handle, or a value of at most 8 bytes that holds
    /// no references, kept inline.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Slot Of<TState>(TState state, [FramePath] Action<Ui, TState> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        return new(CallbackCore.Of(render, state, One<TState>.Id));
    }

    public bool IsEmpty => _core.IsEmpty;

    /// <summary>Renders the content at the open node.</summary>
    public void Render(Ui ui)
    {
        if (_core.Fn is { } fn)
            Invokers<Invoker>.At(_core.Invoker).Invoke(ui, fn, _core.A, _core.Value);
    }

    public bool Equals(Slot other) => _core.Equals(other._core);

    public override bool Equals(object? obj) => obj is Slot other && Equals(other);

    public override int GetHashCode() => _core.GetHashCode();

    public static bool operator ==(Slot a, Slot b) => a.Equals(b);

    public static bool operator !=(Slot a, Slot b) => !a.Equals(b);

    abstract class Invoker
    {
        public abstract void Invoke(Ui ui, object fn, object? state, long value);
    }

    sealed class One<T> : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new One<T>());

        public override void Invoke(Ui ui, object fn, object? state, long value)
        {
            if (CallbackState.Live<T>(state, value))
                Unsafe.As<Action<Ui, T>>(fn)(ui, CallbackState.Unpack<T>(state, value));
        }
    }
}

/// <summary>A <see cref="Slot"/> rendered once per item, with the item and its index.</summary>
[FramePath]
public readonly struct Slot<TItem> : IEquatable<Slot<TItem>>
{
    readonly CallbackCore _core;

    Slot(in CallbackCore core) => _core = core;

    public static Slot<TItem> Of([FramePath] Action<Ui, TItem, int> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        return Of(render, static (ui, run, item, index) => run(ui, item, index));
    }

    /// <summary>Renders each item with <paramref name="state"/>: a class, a ui handle, or a value of at most 8 bytes
    /// that holds no references, kept inline.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Slot<TItem> Of<TState>(
        TState state,
        [FramePath] Action<Ui, TState, TItem, int> render
    )
    {
        ArgumentNullException.ThrowIfNull(render);
        return new(CallbackCore.Of(render, state, One<TState>.Id));
    }

    public bool IsEmpty => _core.IsEmpty;

    public void Render(Ui ui, TItem item, int index)
    {
        if (_core.Fn is { } fn)
            Invokers<Invoker>.At(_core.Invoker).Invoke(ui, fn, _core.A, _core.Value, item, index);
    }

    public bool Equals(Slot<TItem> other) => _core.Equals(other._core);

    public override bool Equals(object? obj) => obj is Slot<TItem> other && Equals(other);

    public override int GetHashCode() => _core.GetHashCode();

    public static bool operator ==(Slot<TItem> a, Slot<TItem> b) => a.Equals(b);

    public static bool operator !=(Slot<TItem> a, Slot<TItem> b) => !a.Equals(b);

    abstract class Invoker
    {
        public abstract void Invoke(
            Ui ui,
            object fn,
            object? state,
            long value,
            TItem item,
            int index
        );
    }

    sealed class One<T> : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new One<T>());

        public override void Invoke(
            Ui ui,
            object fn,
            object? state,
            long value,
            TItem item,
            int index
        )
        {
            if (CallbackState.Live<T>(state, value))
                Unsafe.As<Action<Ui, T, TItem, int>>(fn)(
                    ui,
                    CallbackState.Unpack<T>(state, value),
                    item,
                    index
                );
        }
    }
}
