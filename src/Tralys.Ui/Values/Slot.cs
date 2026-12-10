using System.Runtime.CompilerServices;

namespace Tralys.Ui;

/// <summary>Content a component renders where and when it chooses: a static render delegate and the state it runs on,
/// compared as a <see cref="Callback"/> is. One whose state is a handle or pooled object reused since renders
/// nothing.</summary>
[FramePath]
[Seam]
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
    public void Render(Ui ui) => _core.Render(ref ui);

    public bool Equals(Slot other) => _core.Equals(other._core);

    public override bool Equals(object? obj) => obj is Slot other && Equals(other);

    public override int GetHashCode() => _core.GetHashCode();

    public static bool operator ==(Slot a, Slot b) => a.Equals(b);

    public static bool operator !=(Slot a, Slot b) => !a.Equals(b);

    sealed class One<T> : CallbackInvoker<Ui>
    {
        public static readonly int Id = Invokers<CallbackInvoker<Ui>>.Add(new One<T>());

        public override void Invoke(object fn, object? state, object? b, long value, ref Ui ui)
        {
            if (CallbackState.Live<T>(state, value))
                Unsafe.As<Action<Ui, T>>(fn)(ui, CallbackState.Unpack<T>(state, value));
        }
    }
}

/// <summary>A <see cref="Slot"/> rendered once per item, with the item and its index.</summary>
[FramePath]
[Seam]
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
        var at = new Rendered(ui, item, index);
        _core.Render(ref at);
    }

    public bool Equals(Slot<TItem> other) => _core.Equals(other._core);

    public override bool Equals(object? obj) => obj is Slot<TItem> other && Equals(other);

    public override int GetHashCode() => _core.GetHashCode();

    public static bool operator ==(Slot<TItem> a, Slot<TItem> b) => a.Equals(b);

    public static bool operator !=(Slot<TItem> a, Slot<TItem> b) => !a.Equals(b);

    readonly ref struct Rendered(Ui ui, TItem item, int index)
    {
        public readonly Ui Ui = ui;
        public readonly TItem Item = item;
        public readonly int Index = index;
    }

    sealed class One<T> : CallbackInvoker<Rendered>
    {
        public static readonly int Id = Invokers<CallbackInvoker<Rendered>>.Add(new One<T>());

        public override void Invoke(
            object fn,
            object? state,
            object? b,
            long value,
            ref Rendered at
        )
        {
            if (CallbackState.Live<T>(state, value))
                Unsafe.As<Action<Ui, T, TItem, int>>(fn)(
                    at.Ui,
                    CallbackState.Unpack<T>(state, value),
                    at.Item,
                    at.Index
                );
        }
    }
}
