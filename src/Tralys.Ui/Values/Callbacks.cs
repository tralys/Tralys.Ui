using System.Runtime.CompilerServices;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

/// <summary>A static delegate and the state it runs on. Two callbacks are equal when they hold the same delegate and
/// states, so props carrying one compare without re-rendering, and nothing boxes. One made from a
/// <see cref="Command"/> runs only while the command can run, and a component handed it greys while it
/// can't.</summary>
[FramePath]
public readonly struct Callback : IEquatable<Callback>
{
    readonly object? _fn;
    readonly object? _a;
    readonly object? _b;
    readonly long _value;
    readonly int _invoker;

    Callback(object fn, object? a, object? b, long value, int invoker)
    {
        _fn = fn;
        _a = a;
        _b = b;
        _value = value;
        _invoker = invoker;
    }

    public static Callback Of([FramePath] Action fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(fn, null, null, 0, Plain.Id);
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="state"/>: a class, or a value of at most 8 bytes that
    /// holds no references, kept inline.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Callback Of<TState>(TState state, [FramePath] Action<TState> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        CallbackState.Pack(state, out var a, out var value);
        return new(fn, a, null, value, One<TState>.Id);
    }

    /// <summary>Runs <paramref name="fn"/> on two states, each a class or a ui handle.</summary>
    /// <exception cref="ArgumentException">A state is a value that is not a ui handle.</exception>
    public static Callback Of<T1, T2>(T1 a, T2 b, [FramePath] Action<T1, T2> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        CallbackState.Pack(a, b, out var first, out var second, out var value);
        return new(fn, first, second, value, Two<T1, T2>.Id);
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="host"/> while the component it was taken from stays
    /// mounted, and does nothing once the handle is stale.</summary>
    public static Callback Of<TProps>(Host<TProps> host, [FramePath] Action<Host<TProps>> fn)
        where TProps : struct, IEquatable<TProps>
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(fn, host.Owner, null, host.Generation, OfHost<TProps>.Id);
    }

    /// <summary>Runs <paramref name="command"/> while it can run; null makes an empty callback.</summary>
    public static implicit operator Callback(Command? command) =>
        command is null ? default : new(command, null, null, 0, OfCommand.Id);

    internal static Callback Bind<T>(Command<T> command, T parameter)
    {
        CallbackState.Pack(parameter, out var a, out var value);
        return new(command, a, null, value, OfCommandWith<T>.Id);
    }

    public bool IsEmpty => _fn is null;

    /// <summary>Whether <see cref="Invoke"/> runs now: false only while the command it runs can't. Tracked.</summary>
    public bool CanRun =>
        _fn is not { } fn || Invokers<Invoker>.At(_invoker).CanRun(fn, _a, _value);

    internal bool IsGated => _invoker != 0 && Invokers<Invoker>.At(_invoker).IsGated;

    /// <summary>Runs it; one made from a command does nothing while the command can't run. A throw goes to the
    /// context's <see cref="UiContext.OnFault"/> while the framework runs it, and to the caller otherwise.</summary>
    public void Invoke()
    {
        if (_fn is not null)
            UserCode.Run(this, static callback => callback.InvokeUnguarded());
    }

    internal void InvokeUnguarded()
    {
        if (_fn is { } fn)
            Invokers<Invoker>.At(_invoker).Invoke(fn, _a, _b, _value);
    }

    public bool Equals(Callback other) =>
        ReferenceEquals(_fn, other._fn)
        && ReferenceEquals(_a, other._a)
        && ReferenceEquals(_b, other._b)
        && _value == other._value;

    public override bool Equals(object? obj) => obj is Callback other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(RuntimeHelpers.GetHashCode(_fn), RuntimeHelpers.GetHashCode(_a), _value);

    public static bool operator ==(Callback a, Callback b) => a.Equals(b);

    public static bool operator !=(Callback a, Callback b) => !a.Equals(b);

    abstract class Invoker
    {
        public virtual bool IsGated => false;

        public abstract void Invoke(object fn, object? a, object? b, long value);

        public virtual bool CanRun(object fn, object? a, long value) => true;
    }

    sealed class Plain : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new Plain());

        public override void Invoke(object fn, object? a, object? b, long value) =>
            Unsafe.As<Action>(fn)();
    }

    sealed class One<T> : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new One<T>());

        public override void Invoke(object fn, object? a, object? b, long value)
        {
            if (CallbackState.Live<T>(a, value))
                Unsafe.As<Action<T>>(fn)(CallbackState.Unpack<T>(a, value));
        }
    }

    sealed class Two<T1, T2> : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new Two<T1, T2>());

        public override void Invoke(object fn, object? a, object? b, long value)
        {
            if (CallbackState.Live<T1, T2>(a, b, value))
                Unsafe.As<Action<T1, T2>>(fn)(
                    CallbackState.Unpack<T1>(a, (int)value),
                    CallbackState.Unpack<T2>(b, (int)(value >> 32))
                );
        }
    }

    sealed class OfHost<TProps> : Invoker
        where TProps : struct, IEquatable<TProps>
    {
        public static readonly int Id = Invokers<Invoker>.Add(new OfHost<TProps>());

        public override void Invoke(object fn, object? a, object? b, long value)
        {
            var host = new Host<TProps>(Unsafe.As<ComponentHost<TProps>>(a), (int)value);
            if (host.IsMounted)
                Unsafe.As<Action<Host<TProps>>>(fn)(host);
        }
    }

    sealed class OfCommand : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new OfCommand());

        public override bool IsGated => true;

        public override void Invoke(object fn, object? a, object? b, long value) =>
            Unsafe.As<Command>(fn).Run();

        public override bool CanRun(object fn, object? a, long value) =>
            Unsafe.As<Command>(fn).CanRun;
    }

    sealed class OfCommandWith<T> : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new OfCommandWith<T>());

        public override bool IsGated => true;

        public override void Invoke(object fn, object? a, object? b, long value) =>
            Unsafe.As<Command<T>>(fn).Run(CallbackState.Unpack<T>(a, value));

        public override bool CanRun(object fn, object? a, long value) =>
            Unsafe.As<Command<T>>(fn).CanRun(CallbackState.Unpack<T>(a, value));
    }
}

/// <summary>A <see cref="Callback"/> that takes an argument, such as the value a change reports. One made from a
/// <see cref="Command{T}"/> runs it with the argument only while it can run with it.</summary>
[FramePath]
public readonly struct Callback<TArg> : IEquatable<Callback<TArg>>
{
    readonly object? _fn;
    readonly object? _a;
    readonly object? _b;
    readonly long _value;
    readonly int _invoker;

    Callback(object fn, object? a, object? b, long value, int invoker)
    {
        _fn = fn;
        _a = a;
        _b = b;
        _value = value;
        _invoker = invoker;
    }

    public static Callback<TArg> Of([FramePath] Action<TArg> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(fn, null, null, 0, Plain.Id);
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="state"/>: a class, or a value of at most 8 bytes that
    /// holds no references, kept inline.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Callback<TArg> Of<TState>(TState state, [FramePath] Action<TState, TArg> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        CallbackState.Pack(state, out var a, out var value);
        return new(fn, a, null, value, One<TState>.Id);
    }

    /// <summary>Runs <paramref name="fn"/> on two states, each a class or a ui handle.</summary>
    /// <exception cref="ArgumentException">A state is a value that is not a ui handle.</exception>
    public static Callback<TArg> Of<T1, T2>(T1 a, T2 b, [FramePath] Action<T1, T2, TArg> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        CallbackState.Pack(a, b, out var first, out var second, out var value);
        return new(fn, first, second, value, Two<T1, T2>.Id);
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="host"/> while the component it was taken from stays
    /// mounted, and does nothing once the handle is stale.</summary>
    public static Callback<TArg> Of<TProps>(
        Host<TProps> host,
        [FramePath] Action<Host<TProps>, TArg> fn
    )
        where TProps : struct, IEquatable<TProps>
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(fn, host.Owner, null, host.Generation, OfHost<TProps>.Id);
    }

    /// <summary>Runs <paramref name="command"/> with the argument while it can run with it; null makes an empty
    /// callback.</summary>
    public static implicit operator Callback<TArg>(Command<TArg>? command) =>
        command is null ? default : new(command, null, null, 0, OfCommand.Id);

    public bool IsEmpty => _fn is null;

    /// <summary>Runs it; one made from a command does nothing while the command can't run with
    /// <paramref name="arg"/>. A throw goes to the context's <see cref="UiContext.OnFault"/> while the framework runs
    /// it, and to the caller otherwise.</summary>
    public void Invoke(TArg arg)
    {
        if (_fn is not null)
            UserCode.Run(this, arg, static (callback, arg) => callback.InvokeUnguarded(arg));
    }

    void InvokeUnguarded(TArg arg)
    {
        if (_fn is { } fn)
            Invokers<Invoker>.At(_invoker).Invoke(fn, _a, _b, _value, arg);
    }

    public bool Equals(Callback<TArg> other) =>
        ReferenceEquals(_fn, other._fn)
        && ReferenceEquals(_a, other._a)
        && ReferenceEquals(_b, other._b)
        && _value == other._value;

    public override bool Equals(object? obj) => obj is Callback<TArg> other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(RuntimeHelpers.GetHashCode(_fn), RuntimeHelpers.GetHashCode(_a), _value);

    public static bool operator ==(Callback<TArg> a, Callback<TArg> b) => a.Equals(b);

    public static bool operator !=(Callback<TArg> a, Callback<TArg> b) => !a.Equals(b);

    abstract class Invoker
    {
        public abstract void Invoke(object fn, object? a, object? b, long value, TArg arg);
    }

    sealed class Plain : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new Plain());

        public override void Invoke(object fn, object? a, object? b, long value, TArg arg) =>
            Unsafe.As<Action<TArg>>(fn)(arg);
    }

    sealed class One<T> : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new One<T>());

        public override void Invoke(object fn, object? a, object? b, long value, TArg arg)
        {
            if (CallbackState.Live<T>(a, value))
                Unsafe.As<Action<T, TArg>>(fn)(CallbackState.Unpack<T>(a, value), arg);
        }
    }

    sealed class Two<T1, T2> : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new Two<T1, T2>());

        public override void Invoke(object fn, object? a, object? b, long value, TArg arg)
        {
            if (CallbackState.Live<T1, T2>(a, b, value))
                Unsafe.As<Action<T1, T2, TArg>>(fn)(
                    CallbackState.Unpack<T1>(a, (int)value),
                    CallbackState.Unpack<T2>(b, (int)(value >> 32)),
                    arg
                );
        }
    }

    sealed class OfHost<TProps> : Invoker
        where TProps : struct, IEquatable<TProps>
    {
        public static readonly int Id = Invokers<Invoker>.Add(new OfHost<TProps>());

        public override void Invoke(object fn, object? a, object? b, long value, TArg arg)
        {
            var host = new Host<TProps>(Unsafe.As<ComponentHost<TProps>>(a), (int)value);
            if (host.IsMounted)
                Unsafe.As<Action<Host<TProps>, TArg>>(fn)(host, arg);
        }
    }

    sealed class OfCommand : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new OfCommand());

        public override void Invoke(object fn, object? a, object? b, long value, TArg arg) =>
            Unsafe.As<Command<TArg>>(fn).Run(arg);
    }
}

public static class CommandExtensions
{
    /// <summary>A callback that runs <paramref name="command"/> with <paramref name="parameter"/> while it can run
    /// with it: a class, or a value of at most 8 bytes that holds no references, kept inline. A null command makes an
    /// empty callback.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is a wider value, or one holding
    /// references.</exception>
    [FramePath]
    public static Callback With<T>(this Command<T>? command, T parameter) =>
        command is null ? default : Callback.Bind(command, parameter);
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
public readonly struct Handler<TEvent> : IEquatable<Handler<TEvent>>
    where TEvent : allows ref struct
{
    readonly object? _fn;
    readonly object? _a;
    readonly object? _b;
    readonly long _value;
    readonly int _invoker;

    Handler(object fn, object? a, object? b, long value, int invoker)
    {
        _fn = fn;
        _a = a;
        _b = b;
        _value = value;
        _invoker = invoker;
    }

    public static Handler<TEvent> Of(RefAction<TEvent> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(fn, null, null, 0, Plain.Id);
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="state"/>: a class, or a value of at most 8 bytes that
    /// holds no references, kept inline.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TState"/> is a wider value, or one holding
    /// references.</exception>
    public static Handler<TEvent> Of<TState>(TState state, RefAction<TState, TEvent> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        CallbackState.Pack(state, out var a, out var value);
        return new(fn, a, null, value, One<TState>.Id);
    }

    /// <summary>Runs <paramref name="fn"/> on two states, each a class or a ui handle.</summary>
    /// <exception cref="ArgumentException">A state is a value that is not a ui handle.</exception>
    public static Handler<TEvent> Of<T1, T2>(T1 a, T2 b, RefAction<T1, T2, TEvent> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        CallbackState.Pack(a, b, out var first, out var second, out var value);
        return new(fn, first, second, value, Two<T1, T2>.Id);
    }

    /// <summary>Runs <paramref name="fn"/> on <paramref name="host"/> while the component it was taken from stays
    /// mounted, and does nothing once the handle is stale.</summary>
    public static Handler<TEvent> Of<TProps>(Host<TProps> host, RefAction<Host<TProps>, TEvent> fn)
        where TProps : struct, IEquatable<TProps>
    {
        ArgumentNullException.ThrowIfNull(fn);
        return new(fn, host.Owner, null, host.Generation, OfHost<TProps>.Id);
    }

    public bool IsEmpty => _fn is null;

    internal void Invoke(ref TEvent e)
    {
        if (_fn is not { } fn)
            return;
        try
        {
            UserCode.Count();
            Invokers<Invoker>.At(_invoker).Invoke(fn, _a, _b, _value, ref e);
        }
        catch (Exception fault) when (UserCode.Claim(fault)) { }
    }

    public bool Equals(Handler<TEvent> other) =>
        ReferenceEquals(_fn, other._fn)
        && ReferenceEquals(_a, other._a)
        && ReferenceEquals(_b, other._b)
        && _value == other._value;

    public override bool Equals(object? obj) => obj is Handler<TEvent> other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(RuntimeHelpers.GetHashCode(_fn), RuntimeHelpers.GetHashCode(_a), _value);

    public static bool operator ==(Handler<TEvent> a, Handler<TEvent> b) => a.Equals(b);

    public static bool operator !=(Handler<TEvent> a, Handler<TEvent> b) => !a.Equals(b);

    abstract class Invoker
    {
        public abstract void Invoke(object fn, object? a, object? b, long value, ref TEvent e);
    }

    sealed class Plain : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new Plain());

        public override void Invoke(object fn, object? a, object? b, long value, ref TEvent e) =>
            Unsafe.As<RefAction<TEvent>>(fn)(ref e);
    }

    sealed class One<T> : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new One<T>());

        public override void Invoke(object fn, object? a, object? b, long value, ref TEvent e)
        {
            if (CallbackState.Live<T>(a, value))
                Unsafe.As<RefAction<T, TEvent>>(fn)(CallbackState.Unpack<T>(a, value), ref e);
        }
    }

    sealed class Two<T1, T2> : Invoker
    {
        public static readonly int Id = Invokers<Invoker>.Add(new Two<T1, T2>());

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

    sealed class OfHost<TProps> : Invoker
        where TProps : struct, IEquatable<TProps>
    {
        public static readonly int Id = Invokers<Invoker>.Add(new OfHost<TProps>());

        public override void Invoke(object fn, object? a, object? b, long value, ref TEvent e)
        {
            var host = new Host<TProps>(Unsafe.As<ComponentHost<TProps>>(a), (int)value);
            if (host.IsMounted)
                Unsafe.As<RefAction<Host<TProps>, TEvent>>(fn)(host, ref e);
        }
    }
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
    /// generation it was packed at: a handle or a pooled object reused since is not, nor is a handle of none.</summary>
    public static bool Live<T>(object? reference, long value)
    {
        if (Shape<T>.IsHandle)
            return reference is Pooled cell && cell.Generation == (int)value;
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
