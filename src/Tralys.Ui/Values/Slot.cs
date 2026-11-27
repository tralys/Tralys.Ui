using System.Runtime.CompilerServices;

namespace Tralys.Ui;

/// <summary>Content a component renders where and when it chooses: a static render delegate and the state it runs on,
/// compared as a <see cref="Callback"/> is. One whose state is a handle or pooled object reused since renders
/// nothing.</summary>
[FramePath]
public readonly struct Slot : IEquatable<Slot>
{
    readonly object? _fn;
    readonly object? _state;
    readonly long _value;
    readonly Invoker? _invoker;

    Slot(object fn, object? state, long value, Invoker invoker)
    {
        _fn = fn;
        _state = state;
        _value = value;
        _invoker = invoker;
    }

    public static Slot Of([FramePath] Action<Ui> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        return new(render, null, 0, Plain.Instance);
    }

    /// <summary>Renders with <paramref name="state"/>: a class, a ui handle, or a value of at most 8 bytes that holds
    /// no references, kept inline.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Slot Of<TState>(TState state, [FramePath] Action<Ui, TState> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        CallbackState.Pack(state, out var reference, out var value);
        return new(render, reference, value, One<TState>.Instance);
    }

    public bool IsEmpty => _fn is null;

    /// <summary>Renders the content at the open node.</summary>
    public void Render(Ui ui)
    {
        if (_fn is { } fn)
            _invoker?.Invoke(ui, fn, _state, _value);
    }

    public bool Equals(Slot other) =>
        ReferenceEquals(_fn, other._fn)
        && ReferenceEquals(_state, other._state)
        && _value == other._value;

    public override bool Equals(object? obj) => obj is Slot other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(
            RuntimeHelpers.GetHashCode(_fn),
            RuntimeHelpers.GetHashCode(_state),
            _value
        );

    public static bool operator ==(Slot a, Slot b) => a.Equals(b);

    public static bool operator !=(Slot a, Slot b) => !a.Equals(b);

    abstract class Invoker
    {
        public abstract void Invoke(Ui ui, object fn, object? state, long value);
    }

    sealed class Plain : Invoker
    {
        public static readonly Plain Instance = new();

        public override void Invoke(Ui ui, object fn, object? state, long value) =>
            Unsafe.As<Action<Ui>>(fn)(ui);
    }

    sealed class One<T> : Invoker
    {
        public static readonly One<T> Instance = new();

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
    readonly object? _fn;
    readonly object? _state;
    readonly long _value;
    readonly Invoker? _invoker;

    Slot(object fn, object? state, long value, Invoker invoker)
    {
        _fn = fn;
        _state = state;
        _value = value;
        _invoker = invoker;
    }

    public static Slot<TItem> Of([FramePath] Action<Ui, TItem, int> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        return new(render, null, 0, Plain.Instance);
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
        CallbackState.Pack(state, out var reference, out var value);
        return new(render, reference, value, One<TState>.Instance);
    }

    public bool IsEmpty => _fn is null;

    public void Render(Ui ui, TItem item, int index)
    {
        if (_fn is { } fn)
            _invoker?.Invoke(ui, fn, _state, _value, item, index);
    }

    public bool Equals(Slot<TItem> other) =>
        ReferenceEquals(_fn, other._fn)
        && ReferenceEquals(_state, other._state)
        && _value == other._value;

    public override bool Equals(object? obj) => obj is Slot<TItem> other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(
            RuntimeHelpers.GetHashCode(_fn),
            RuntimeHelpers.GetHashCode(_state),
            _value
        );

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

    sealed class Plain : Invoker
    {
        public static readonly Plain Instance = new();

        public override void Invoke(
            Ui ui,
            object fn,
            object? state,
            long value,
            TItem item,
            int index
        ) => Unsafe.As<Action<Ui, TItem, int>>(fn)(ui, item, index);
    }

    sealed class One<T> : Invoker
    {
        public static readonly One<T> Instance = new();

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
