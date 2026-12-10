using System.Runtime.CompilerServices;

namespace Tralys.Ui;

/// <summary>An item's identity in a list, and the state it is read with, compared as a <see cref="Callback"/> is: its
/// row keeps its host, state and focus while the key stays. A key has no answer to fall back on, so a throw in it goes
/// to the code that asked, and the list it keys stays whole.</summary>
[FramePath]
[Seam]
public readonly struct KeyOf<TItem> : IEquatable<KeyOf<TItem>>
{
    readonly CallbackCore _core;

    KeyOf(in CallbackCore core) => _core = core;

    public static KeyOf<TItem> Of([FramePath] Func<TItem, UiKey> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return Of(fn, static (key, item) => key(item));
    }

    /// <summary>Keys with <paramref name="fn"/> on <paramref name="state"/>: a class, a ui handle, or a value of at
    /// most 8 bytes that holds no references, kept inline.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static KeyOf<TItem> Of<TState>(TState state, [FramePath] Func<TState, TItem, UiKey> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, state, One<TState>.Id));
    }

    public bool IsEmpty => _core.IsEmpty;

    /// <summary>The key of <paramref name="item"/>, or the default key when it is empty or its state is gone; a throw
    /// goes to the caller.</summary>
    public UiKey Read(TItem item)
    {
        var call = new QueryCall<TItem, UiKey> { Arg = item };
        _core.Read(ref call);
        return call.Result;
    }

    public bool Equals(KeyOf<TItem> other) => _core.Equals(other._core);

    public override bool Equals(object? obj) => obj is KeyOf<TItem> other && Equals(other);

    public override int GetHashCode() => _core.Hash(null);

    public static bool operator ==(KeyOf<TItem> a, KeyOf<TItem> b) => a.Equals(b);

    public static bool operator !=(KeyOf<TItem> a, KeyOf<TItem> b) => !a.Equals(b);

    sealed class One<T> : CallbackInvoker<QueryCall<TItem, UiKey>>
    {
        public static readonly int Id = Invokers<CallbackInvoker<QueryCall<TItem, UiKey>>>.Add(
            new One<T>()
        );

        public override void Invoke(
            object fn,
            object? a,
            object? b,
            long value,
            ref QueryCall<TItem, UiKey> call
        )
        {
            if (CallbackState.Live<T>(a, value))
                call.Result = Unsafe.As<Func<T, TItem, UiKey>>(fn)(
                    CallbackState.Unpack<T>(a, value),
                    call.Arg
                );
        }
    }
}

/// <summary>How two items order, and the state it is read with, compared as a <see cref="Callback"/> is: what a
/// column sorts its rows by. An order has no answer to fall back on, so a throw in it goes to the code that
/// asked.</summary>
[FramePath]
[Seam]
public readonly struct Order<TItem> : IEquatable<Order<TItem>>
{
    readonly CallbackCore _core;

    Order(in CallbackCore core) => _core = core;

    public static Order<TItem> Of([FramePath] Comparison<TItem> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return Of(fn, static (compare, a, b) => compare(a, b));
    }

    /// <summary>Orders with <paramref name="fn"/> on <paramref name="state"/>: a class, a ui handle, or a value of at
    /// most 8 bytes that holds no references, kept inline.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Order<TItem> Of<TState>(
        TState state,
        [FramePath] Func<TState, TItem, TItem, int> fn
    )
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, state, One<TState>.Id));
    }

    public bool IsEmpty => _core.IsEmpty;

    /// <summary>How <paramref name="a"/> orders against <paramref name="b"/>, as a <see cref="Comparison{T}"/> answers;
    /// 0 when it is empty or its state is gone, and a throw goes to the caller.</summary>
    public int Compare(TItem a, TItem b)
    {
        var call = new Pair { A = a, B = b };
        _core.Read(ref call);
        return call.Result;
    }

    public bool Equals(Order<TItem> other) => _core.Equals(other._core);

    public override bool Equals(object? obj) => obj is Order<TItem> other && Equals(other);

    public override int GetHashCode() => _core.Hash(null);

    public static bool operator ==(Order<TItem> a, Order<TItem> b) => a.Equals(b);

    public static bool operator !=(Order<TItem> a, Order<TItem> b) => !a.Equals(b);

    struct Pair
    {
        public TItem A;
        public TItem B;
        public int Result;
    }

    sealed class One<T> : CallbackInvoker<Pair>
    {
        public static readonly int Id = Invokers<CallbackInvoker<Pair>>.Add(new One<T>());

        public override void Invoke(object fn, object? a, object? b, long value, ref Pair call)
        {
            if (CallbackState.Live<T>(a, value))
                call.Result = Unsafe.As<Func<T, TItem, TItem, int>>(fn)(
                    CallbackState.Unpack<T>(a, value),
                    call.A,
                    call.B
                );
        }
    }
}
