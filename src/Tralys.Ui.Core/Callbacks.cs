using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Tralys.Ui;

/// <summary>A delegate and the state it runs on. Two callbacks are equal when they hold the same delegate and
/// states, so props carrying one compare without re-rendering, and nothing boxes. One made from a <c>Command</c>
/// runs only while the command can run, and a component handed it greys while it can't.</summary>
[FramePath]
[Seam]
public readonly struct Callback : IEquatable<Callback>
{
    readonly CallbackCore _core;
    readonly object? _b;

    internal Callback(in CallbackCore core, object? b = null)
    {
        _core = core;
        _b = b;
    }

    public static Callback Of([FramePath] Action fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return Of(fn, static run => run());
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="state"/>: a class, a ui handle, or a value of at most 8
    /// bytes that holds no references, kept inline. Once the handle is stale, or the pooled object has been reused,
    /// it does nothing.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Callback Of<TState>(TState state, [FramePath] Action<TState> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, state, One<TState>.Id));
    }

    /// <summary>Runs <paramref name="fn"/> on two states, each a class or a ui handle.</summary>
    /// <exception cref="ArgumentException">A state is a value that is not a ui handle.</exception>
    public static Callback Of<T1, T2>(T1 a, T2 b, [FramePath] Action<T1, T2> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, a, b, Two<T1, T2>.Id, out var second), second);
    }

    public bool IsEmpty => _core.IsEmpty;

    /// <summary>Whether <see cref="Invoke"/> runs now: false only while the command it runs can't. Tracked.</summary>
    public bool CanRun => _core.CanRun<NoArg>();

    internal bool IsGated => _core.IsGated<NoArg>();

    /// <summary>Runs it; one made from a command does nothing while the command can't run. A throw goes to the
    /// context's <c>OnFault</c> while the framework runs it, and to the caller otherwise.</summary>
    public void Invoke()
    {
        var none = default(NoArg);
        _core.Invoke(_b, ref none);
    }

    /// <summary>Runs it as <see cref="Invoke"/> does, but hands a throw back as <paramref name="fault"/> instead of
    /// sending it on, for a caller that keeps its own place for it, such as a task.</summary>
    /// <returns>False when it threw.</returns>
    public bool TryInvoke([NotNullWhen(false)] out Exception? fault)
    {
        var none = default(NoArg);
        return _core.TryInvoke(_b, ref none, out fault);
    }

    public bool Equals(Callback other) =>
        _core.Equals(other._core) && ReferenceEquals(_b, other._b);

    public override bool Equals(object? obj) => obj is Callback other && Equals(other);

    public override int GetHashCode() => _core.Hash(_b);

    public static bool operator ==(Callback a, Callback b) => a.Equals(b);

    public static bool operator !=(Callback a, Callback b) => !a.Equals(b);

    sealed class One<T> : CallbackInvoker<NoArg>
    {
        public static readonly int Id = Invokers<CallbackInvoker<NoArg>>.Add(new One<T>());

        public override void Invoke(object fn, object? a, object? b, long value, ref NoArg arg)
        {
            if (CallbackState.Live<T>(a, value))
                Unsafe.As<Action<T>>(fn)(CallbackState.Unpack<T>(a, value));
        }
    }

    sealed class Two<T1, T2> : CallbackInvoker<NoArg>
    {
        public static readonly int Id = Invokers<CallbackInvoker<NoArg>>.Add(new Two<T1, T2>());

        public override void Invoke(object fn, object? a, object? b, long value, ref NoArg arg)
        {
            if (CallbackState.Live<T1, T2>(a, b, value))
                Unsafe.As<Action<T1, T2>>(fn)(
                    CallbackState.Unpack<T1>(a, (int)value),
                    CallbackState.Unpack<T2>(b, (int)(value >> 32))
                );
        }
    }
}

/// <summary>A <see cref="Callback"/> that takes an argument, such as the value a change reports. One made from a
/// <c>Command&lt;T&gt;</c> runs it with the argument only while it can run with it.</summary>
[FramePath]
[Seam]
public readonly struct Callback<TArg> : IEquatable<Callback<TArg>>
{
    readonly CallbackCore _core;
    readonly object? _b;

    internal Callback(in CallbackCore core, object? b = null)
    {
        _core = core;
        _b = b;
    }

    public static Callback<TArg> Of([FramePath] Action<TArg> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return Of(fn, static (run, arg) => run(arg));
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="state"/>: a class, a ui handle, or a value of at most 8
    /// bytes that holds no references, kept inline. Once the handle is stale, or the pooled object has been reused,
    /// it does nothing.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Callback<TArg> Of<TState>(TState state, [FramePath] Action<TState, TArg> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, state, One<TState>.Id));
    }

    /// <summary>Runs <paramref name="fn"/> on two states, each a class or a ui handle.</summary>
    /// <exception cref="ArgumentException">A state is a value that is not a ui handle.</exception>
    public static Callback<TArg> Of<T1, T2>(T1 a, T2 b, [FramePath] Action<T1, T2, TArg> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, a, b, Two<T1, T2>.Id, out var second), second);
    }

    public bool IsEmpty => _core.IsEmpty;

    internal object? State => _core.A;

    /// <summary>Runs it; one made from a command does nothing while the command can't run with
    /// <paramref name="arg"/>. A throw goes to the context's <c>OnFault</c> while the framework runs it, and to the
    /// caller otherwise.</summary>
    public void Invoke(TArg arg) => _core.Invoke(_b, ref arg);

    /// <summary>Runs it as <see cref="Invoke"/> does, but hands a throw back as <paramref name="fault"/> instead of
    /// sending it on, for a caller that keeps its own place for it, such as a task.</summary>
    /// <returns>False when it threw.</returns>
    public bool TryInvoke(TArg arg, [NotNullWhen(false)] out Exception? fault) =>
        _core.TryInvoke(_b, ref arg, out fault);

    public bool Equals(Callback<TArg> other) =>
        _core.Equals(other._core) && ReferenceEquals(_b, other._b);

    public override bool Equals(object? obj) => obj is Callback<TArg> other && Equals(other);

    public override int GetHashCode() => _core.Hash(_b);

    public static bool operator ==(Callback<TArg> a, Callback<TArg> b) => a.Equals(b);

    public static bool operator !=(Callback<TArg> a, Callback<TArg> b) => !a.Equals(b);

    sealed class One<T> : CallbackInvoker<TArg>
    {
        public static readonly int Id = Invokers<CallbackInvoker<TArg>>.Add(new One<T>());

        public override void Invoke(object fn, object? a, object? b, long value, ref TArg arg)
        {
            if (CallbackState.Live<T>(a, value))
                Unsafe.As<Action<T, TArg>>(fn)(CallbackState.Unpack<T>(a, value), arg);
        }
    }

    sealed class Two<T1, T2> : CallbackInvoker<TArg>
    {
        public static readonly int Id = Invokers<CallbackInvoker<TArg>>.Add(new Two<T1, T2>());

        public override void Invoke(object fn, object? a, object? b, long value, ref TArg arg)
        {
            if (CallbackState.Live<T1, T2>(a, b, value))
                Unsafe.As<Action<T1, T2, TArg>>(fn)(
                    CallbackState.Unpack<T1>(a, (int)value),
                    CallbackState.Unpack<T2>(b, (int)(value >> 32)),
                    arg
                );
        }
    }
}

[FramePath]
public delegate void RefAction<TEvent>(ref TEvent e)
    where TEvent : allows ref struct;

[FramePath]
public delegate void RefAction<TState, TEvent>(TState state, ref TEvent e)
    where TEvent : allows ref struct;

[FramePath]
public delegate void RefAction<T1, T2, TEvent>(T1 a, T2 b, ref TEvent e)
    where TEvent : allows ref struct;

/// <summary>A static handler of an event passed by reference, and the state it runs on; compared as a
/// <see cref="Callback"/> is.</summary>
[FramePath]
[Seam]
public readonly struct Handler<TEvent> : IEquatable<Handler<TEvent>>
    where TEvent : allows ref struct
{
    readonly CallbackCore _core;
    readonly object? _b;

    Handler(in CallbackCore core, object? b = null)
    {
        _core = core;
        _b = b;
    }

    public static Handler<TEvent> Of(RefAction<TEvent> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return Of(fn, static (run, ref e) => run(ref e));
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="state"/>: a class, a ui handle, or a value of at most 8
    /// bytes that holds no references, kept inline. Once the handle is stale, or the pooled object has been reused,
    /// it does nothing.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Handler<TEvent> Of<TState>(TState state, RefAction<TState, TEvent> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, state, One<TState>.Id));
    }

    /// <summary>Runs <paramref name="fn"/> on two states, each a class or a ui handle.</summary>
    /// <exception cref="ArgumentException">A state is a value that is not a ui handle.</exception>
    public static Handler<TEvent> Of<T1, T2>(T1 a, T2 b, RefAction<T1, T2, TEvent> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, a, b, Two<T1, T2>.Id, out var second), second);
    }

    public bool IsEmpty => _core.IsEmpty;

    internal void Invoke(ref TEvent e) => _core.Invoke(_b, ref e);

    internal void Tell(ref TEvent e, ref HeldFault held) => _core.Tell(_b, ref e, ref held);

    public bool Equals(Handler<TEvent> other) =>
        _core.Equals(other._core) && ReferenceEquals(_b, other._b);

    public override bool Equals(object? obj) => obj is Handler<TEvent> other && Equals(other);

    public override int GetHashCode() => _core.Hash(_b);

    public static bool operator ==(Handler<TEvent> a, Handler<TEvent> b) => a.Equals(b);

    public static bool operator !=(Handler<TEvent> a, Handler<TEvent> b) => !a.Equals(b);

    sealed class One<T> : CallbackInvoker<TEvent>
    {
        public static readonly int Id = Invokers<CallbackInvoker<TEvent>>.Add(new One<T>());

        public override void Invoke(object fn, object? a, object? b, long value, ref TEvent e)
        {
            if (CallbackState.Live<T>(a, value))
                Unsafe.As<RefAction<T, TEvent>>(fn)(CallbackState.Unpack<T>(a, value), ref e);
        }
    }

    sealed class Two<T1, T2> : CallbackInvoker<TEvent>
    {
        public static readonly int Id = Invokers<CallbackInvoker<TEvent>>.Add(new Two<T1, T2>());

        public override void Invoke(object fn, object? a, object? b, long value, ref TEvent e)
        {
            if (CallbackState.Live<T1, T2>(a, b, value))
                Unsafe.As<RefAction<T1, T2, TEvent>>(fn)(
                    CallbackState.Unpack<T1>(a, (int)value),
                    CallbackState.Unpack<T2>(b, (int)(value >> 32)),
                    ref e
                );
        }
    }
}

/// <summary>An asynchronous delegate and the state it runs on, compared as a <see cref="Callback"/> is.</summary>
[Seam]
public readonly struct AsyncCallback : IEquatable<AsyncCallback>
{
    readonly CallbackCore _core;

    AsyncCallback(in CallbackCore core) => _core = core;

    public static AsyncCallback Of(Func<ValueTask> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return Of(fn, static run => run());
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="state"/>: a class, a ui handle, or a value of at most 8
    /// bytes that holds no references, kept inline. Once the handle is stale, or the pooled object has been reused,
    /// it does nothing.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static AsyncCallback Of<TState>(TState state, Func<TState, ValueTask> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, state, One<TState>.Id));
    }

    public bool IsEmpty => _core.IsEmpty;

    /// <summary>Starts it. A throw, before its first await as after one, faults the task it returns rather than
    /// reaching the caller; an empty one, or one whose state has moved on, returns a completed task.</summary>
    public ValueTask Start()
    {
        var call = default(AsyncCall<NoArg>);
        return _core.TryInvoke(null, ref call, out var fault)
            ? call.Task
            : ValueTask.FromException(fault);
    }

    public bool Equals(AsyncCallback other) => _core.Equals(other._core);

    public override bool Equals(object? obj) => obj is AsyncCallback other && Equals(other);

    public override int GetHashCode() => _core.Hash(null);

    public static bool operator ==(AsyncCallback a, AsyncCallback b) => a.Equals(b);

    public static bool operator !=(AsyncCallback a, AsyncCallback b) => !a.Equals(b);

    sealed class One<T> : CallbackInvoker<AsyncCall<NoArg>>
    {
        public static readonly int Id = Invokers<CallbackInvoker<AsyncCall<NoArg>>>.Add(
            new One<T>()
        );

        public override void Invoke(
            object fn,
            object? a,
            object? b,
            long value,
            ref AsyncCall<NoArg> call
        )
        {
            if (CallbackState.Live<T>(a, value))
                call.Task = Unsafe.As<Func<T, ValueTask>>(fn)(CallbackState.Unpack<T>(a, value));
        }
    }
}

/// <summary>An <see cref="AsyncCallback"/> that takes an argument, such as the row it acts on.</summary>
[Seam]
public readonly struct AsyncCallback<TArg> : IEquatable<AsyncCallback<TArg>>
{
    readonly CallbackCore _core;

    AsyncCallback(in CallbackCore core) => _core = core;

    public static AsyncCallback<TArg> Of(Func<TArg, ValueTask> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return Of(fn, static (run, arg) => run(arg));
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="state"/>: a class, a ui handle, or a value of at most 8
    /// bytes that holds no references, kept inline. Once the handle is stale, or the pooled object has been reused,
    /// it does nothing.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static AsyncCallback<TArg> Of<TState>(TState state, Func<TState, TArg, ValueTask> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, state, One<TState>.Id));
    }

    public bool IsEmpty => _core.IsEmpty;

    /// <summary>Starts it with <paramref name="arg"/>. A throw, before its first await as after one, faults the task
    /// it returns rather than reaching the caller; an empty one, or one whose state has moved on, returns a
    /// completed task.</summary>
    public ValueTask Start(TArg arg)
    {
        var call = new AsyncCall<TArg> { Arg = arg };
        return _core.TryInvoke(null, ref call, out var fault)
            ? call.Task
            : ValueTask.FromException(fault);
    }

    public bool Equals(AsyncCallback<TArg> other) => _core.Equals(other._core);

    public override bool Equals(object? obj) => obj is AsyncCallback<TArg> other && Equals(other);

    public override int GetHashCode() => _core.Hash(null);

    public static bool operator ==(AsyncCallback<TArg> a, AsyncCallback<TArg> b) => a.Equals(b);

    public static bool operator !=(AsyncCallback<TArg> a, AsyncCallback<TArg> b) => !a.Equals(b);

    sealed class One<T> : CallbackInvoker<AsyncCall<TArg>>
    {
        public static readonly int Id = Invokers<CallbackInvoker<AsyncCall<TArg>>>.Add(
            new One<T>()
        );

        public override void Invoke(
            object fn,
            object? a,
            object? b,
            long value,
            ref AsyncCall<TArg> call
        )
        {
            if (CallbackState.Live<T>(a, value))
                call.Task = Unsafe.As<Func<T, TArg, ValueTask>>(fn)(
                    CallbackState.Unpack<T>(a, value),
                    call.Arg
                );
        }
    }
}

/// <summary>A delegate an app answers a question with and the state it runs on, compared as a
/// <see cref="Callback"/> is. Tralys asks it only with an answer to fall back on, so a throw in it can't leave the
/// framework halfway through what it asked for.</summary>
[FramePath]
[Seam]
public readonly struct Query<TArg, TResult> : IEquatable<Query<TArg, TResult>>
{
    readonly CallbackCore _core;

    Query(in CallbackCore core) => _core = core;

    public static Query<TArg, TResult> Of([FramePath] Func<TArg, TResult> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return Of(fn, static (ask, arg) => ask(arg));
    }

    /// <summary>Answers with <paramref name="fn"/> on <paramref name="state"/>: a class, a ui handle, or a value of at
    /// most 8 bytes that holds no references, kept inline.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Query<TArg, TResult> Of<TState>(
        TState state,
        [FramePath] Func<TState, TArg, TResult> fn
    )
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, state, One<TState>.Id));
    }

    public bool IsEmpty => _core.IsEmpty;

    /// <summary>Its answer for <paramref name="arg"/>, or <paramref name="fallback"/> when it is empty, its state is a
    /// handle gone stale or a pooled object reused since, or it throws. A throw goes to <c>OnFault</c>, or, outside
    /// any update, to the caller.</summary>
    public TResult Ask(TArg arg, TResult fallback)
    {
        var call = new QueryCall<TArg, TResult> { Arg = arg, Result = fallback };
        if (_core.TryInvoke(null, ref call, out var fault))
            return call.Result;
        if (!UserCode.Claim(fault))
            ExceptionDispatchInfo.Throw(fault);
        return fallback;
    }

    internal bool TryAsk(TArg arg, [MaybeNullWhen(false)] out TResult result, out Exception? fault)
    {
        var call = new QueryCall<TArg, TResult> { Arg = arg };
        var answered = _core.TryInvoke(null, ref call, out fault) && call.Answered;
        result = call.Result;
        return answered;
    }

    public bool Equals(Query<TArg, TResult> other) => _core.Equals(other._core);

    public override bool Equals(object? obj) => obj is Query<TArg, TResult> other && Equals(other);

    public override int GetHashCode() => _core.Hash(null);

    public static bool operator ==(Query<TArg, TResult> a, Query<TArg, TResult> b) => a.Equals(b);

    public static bool operator !=(Query<TArg, TResult> a, Query<TArg, TResult> b) => !a.Equals(b);

    sealed class One<T> : CallbackInvoker<QueryCall<TArg, TResult>>
    {
        public static readonly int Id = Invokers<CallbackInvoker<QueryCall<TArg, TResult>>>.Add(
            new One<T>()
        );

        public override void Invoke(
            object fn,
            object? a,
            object? b,
            long value,
            ref QueryCall<TArg, TResult> call
        )
        {
            if (!CallbackState.Live<T>(a, value))
                return;
            call.Result = Unsafe.As<Func<T, TArg, TResult>>(fn)(
                CallbackState.Unpack<T>(a, value),
                call.Arg
            );
            call.Answered = true;
        }
    }
}

/// <summary>A <see cref="Query{TArg, TResult}"/> that takes no argument, such as whether a command can run
/// now.</summary>
[FramePath]
[Seam]
public readonly struct Query<TResult> : IEquatable<Query<TResult>>
{
    readonly CallbackCore _core;

    Query(in CallbackCore core) => _core = core;

    public static Query<TResult> Of([FramePath] Func<TResult> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return Of(fn, static ask => ask());
    }

    /// <summary>Answers with <paramref name="fn"/> on <paramref name="state"/>: a class, a ui handle, or a value of at
    /// most 8 bytes that holds no references, kept inline.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Query<TResult> Of<TState>(TState state, [FramePath] Func<TState, TResult> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(CallbackCore.Of(fn, state, One<TState>.Id));
    }

    public bool IsEmpty => _core.IsEmpty;

    /// <summary>Its answer, or <paramref name="fallback"/> when it is empty, its state is a handle gone stale or a
    /// pooled object reused since, or it throws. A throw goes to <c>OnFault</c>, or, outside any update, to the
    /// caller.</summary>
    public TResult Ask(TResult fallback)
    {
        var call = new QueryCall<NoArg, TResult> { Result = fallback };
        if (_core.TryInvoke(null, ref call, out var fault))
            return call.Result;
        if (!UserCode.Claim(fault))
            ExceptionDispatchInfo.Throw(fault);
        return fallback;
    }

    internal bool TryAsk([MaybeNullWhen(false)] out TResult result, out Exception? fault)
    {
        var call = new QueryCall<NoArg, TResult>();
        var answered = _core.TryInvoke(null, ref call, out fault) && call.Answered;
        result = call.Result;
        return answered;
    }

    public bool Equals(Query<TResult> other) => _core.Equals(other._core);

    public override bool Equals(object? obj) => obj is Query<TResult> other && Equals(other);

    public override int GetHashCode() => _core.Hash(null);

    public static bool operator ==(Query<TResult> a, Query<TResult> b) => a.Equals(b);

    public static bool operator !=(Query<TResult> a, Query<TResult> b) => !a.Equals(b);

    sealed class One<T> : CallbackInvoker<QueryCall<NoArg, TResult>>
    {
        public static readonly int Id = Invokers<CallbackInvoker<QueryCall<NoArg, TResult>>>.Add(
            new One<T>()
        );

        public override void Invoke(
            object fn,
            object? a,
            object? b,
            long value,
            ref QueryCall<NoArg, TResult> call
        )
        {
            if (!CallbackState.Live<T>(a, value))
                return;
            call.Result = Unsafe.As<Func<T, TResult>>(fn)(CallbackState.Unpack<T>(a, value));
            call.Answered = true;
        }
    }
}

internal readonly struct NoArg;

internal struct AsyncCall<TArg>
{
    public TArg Arg;
    public ValueTask Task;
}

internal struct QueryCall<TArg, TResult>
{
    public TArg Arg;
    public TResult Result;
    public bool Answered;
}

[FramePath]
internal abstract class CallbackInvoker<TArg>
    where TArg : allows ref struct
{
    public virtual bool IsGated => false;

    public abstract void Invoke(object fn, object? a, object? b, long value, ref TArg arg);

    public virtual bool CanRun(object fn, object? a, long value) => true;
}

// Its delegate stays private, so every run but Render's is counted and has its fault claimed or handed back.
[FramePath]
internal readonly struct CallbackCore : IEquatable<CallbackCore>
{
    readonly object? _fn;
    public readonly object? A;
    public readonly long Value;
    public readonly int Invoker;

    public CallbackCore(object fn, object? a, long value, int invoker)
    {
        _fn = fn;
        A = a;
        Value = value;
        Invoker = invoker;
    }

    public static CallbackCore Of<TState>(object fn, TState state, int invoker)
    {
        CallbackState.Pack(state, out var a, out var value);
        return new(fn, a, value, invoker);
    }

    public static CallbackCore Of<T1, T2>(object fn, T1 a, T2 b, int invoker, out object? second)
    {
        CallbackState.Pack(a, b, out var first, out second, out var value);
        return new(fn, first, value, invoker);
    }

    public bool IsEmpty => _fn is null;

    public void Invoke<TArg>(object? b, ref TArg arg)
        where TArg : allows ref struct
    {
        if (!TryInvoke(b, ref arg, out var fault) && !UserCode.Claim(fault))
            ExceptionDispatchInfo.Throw(fault);
    }

    public void Tell<TArg>(object? b, ref TArg arg, ref HeldFault held)
        where TArg : allows ref struct
    {
        if (!TryInvoke(b, ref arg, out var fault) && !UserCode.Claim(fault))
            held.Hold(fault);
    }

    public bool TryInvoke<TArg>(object? b, ref TArg arg, [NotNullWhen(false)] out Exception? fault)
        where TArg : allows ref struct
    {
        fault = null;
        if (_fn is not { } fn)
            return true;
        try
        {
            UserCode.Count();
            Invokers<CallbackInvoker<TArg>>.At(Invoker).Invoke(fn, A, b, Value, ref arg);
            return true;
        }
        catch (Exception thrown)
        {
            fault = thrown;
            return false;
        }
    }

    // A trusted read, with no answer to fall back on: counted, so fault injection reaches it, and thrown to the reader.
    public void Read<TArg>(ref TArg arg)
        where TArg : allows ref struct
    {
        if (_fn is not { } fn)
            return;
        UserCode.CountTrusted();
        Invokers<CallbackInvoker<TArg>>.At(Invoker).Invoke(fn, A, null, Value, ref arg);
    }

    // Only from render code, whose own seam claims what this throws.
    public void Render<TArg>(ref TArg arg)
        where TArg : allows ref struct
    {
        if (_fn is { } fn)
            Invokers<CallbackInvoker<TArg>>.At(Invoker).Invoke(fn, A, null, Value, ref arg);
    }

    public bool CanRun<TArg>()
        where TArg : allows ref struct =>
        _fn is not { } fn || Invokers<CallbackInvoker<TArg>>.At(Invoker).CanRun(fn, A, Value);

    public bool IsGated<TArg>()
        where TArg : allows ref struct =>
        Invoker != 0 && Invokers<CallbackInvoker<TArg>>.At(Invoker).IsGated;

    public bool Equals(CallbackCore other) =>
        SameFn(_fn, other._fn) && ReferenceEquals(A, other.A) && Value == other.Value;

    public override bool Equals(object? obj) => obj is CallbackCore other && Equals(other);

    public override int GetHashCode() => Hash(null);

    public int Hash(object? b) =>
        HashCode.Combine(
            _fn is Delegate fn ? fn.GetHashCode() : RuntimeHelpers.GetHashCode(_fn),
            RuntimeHelpers.GetHashCode(A),
            RuntimeHelpers.GetHashCode(b),
            Value
        );

    // Threads first running one static lambda at once can each get a delegate of their own from its cache.
    static bool SameFn(object? a, object? b) =>
        ReferenceEquals(a, b) || a is Delegate fa && b is Delegate fb && fa.Equals(fb);
}

[FramePath]
static class CallbackState
{
    const string Shapes =
        "A callback's state is a class, a ui handle, or a value of at most 8 bytes that holds no references.";

    public static void Pack<T>(T state, out object? reference, out long value)
    {
        if (Shape<T>.IsHandle)
        {
            ref var held = ref Unsafe.As<T, Held<Pooled>>(ref state);
            reference = held.Taken;
            value = held.Generation;
            return;
        }
        if (!typeof(T).IsValueType)
        {
            reference = Unsafe.As<T, object?>(ref state);
            value = reference is Pooled pooled ? pooled.Generation : 0;
            return;
        }
        if (!Shape<T>.IsInline)
            throw new ArgumentException(Shapes, nameof(state));
        reference = null;
        value = 0;
        Unsafe.WriteUnaligned(ref Unsafe.As<long, byte>(ref value), state);
    }

    public static void Pack<T1, T2>(
        T1 a,
        T2 b,
        out object? first,
        out object? second,
        out long value
    )
    {
        if (typeof(T1).IsValueType && !Shape<T1>.IsHandle)
            throw new ArgumentException(Shapes, nameof(a));
        if (typeof(T2).IsValueType && !Shape<T2>.IsHandle)
            throw new ArgumentException(Shapes, nameof(b));
        Pack(a, out first, out var low);
        Pack(b, out second, out var high);
        value = (uint)low | (high << 32);
    }

    /// <summary>Whether a state packed as <paramref name="reference"/> and <paramref name="value"/> is still the
    /// generation it was packed at: a handle or a pooled object reused since is not, nor is a handle of none, nor one
    /// over a node or host that has unmounted.</summary>
    public static bool Live<T>(object? reference, long value)
    {
        if (Shape<T>.IsHandle)
            return reference is Pooled cell && cell.Generation == (int)value && cell.HandleLive;
        return typeof(T).IsValueType
            || reference is not Pooled pooled
            || pooled.Generation == (int)value;
    }

    public static bool Live<T1, T2>(object? first, object? second, long value) =>
        Live<T1>(first, (int)value) && Live<T2>(second, (int)(value >> 32));

    public static T Unpack<T>(object? reference, long value)
    {
        if (Shape<T>.IsHandle)
        {
            var held = new Held<Pooled>(Unsafe.As<Pooled>(reference), (int)value);
            return Unsafe.As<Held<Pooled>, T>(ref held);
        }
        return typeof(T).IsValueType
            ? Unsafe.ReadUnaligned<T>(ref Unsafe.As<long, byte>(ref value))
            : Unsafe.As<object?, T>(ref reference);
    }

    static class Shape<T>
    {
        public static readonly bool IsHandle = HandleOf();

        public static readonly bool IsInline =
            typeof(T).IsValueType
            && !RuntimeHelpers.IsReferenceOrContainsReferences<T>()
            && Unsafe.SizeOf<T>() <= sizeof(long);

        static bool HandleOf()
        {
            if (!typeof(IHandle).IsAssignableFrom(typeof(T)))
                return false;
            if (Unsafe.SizeOf<T>() != Unsafe.SizeOf<Held<Pooled>>())
                throw new InvalidOperationException(
                    "A ui handle holds one Held<T> and nothing else."
                );
            return true;
        }
    }
}
