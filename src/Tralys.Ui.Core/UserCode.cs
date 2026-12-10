using System.ComponentModel;
using System.Runtime.ExceptionServices;

namespace Tralys.Ui;

/// <summary>Where a fault in code the framework calls but doesn't own goes: an app's <c>OnFault</c>, or held until the
/// operation it interrupted finishes.</summary>
internal interface IFaultSink
{
    void Fault(Exception fault);
}

/// <summary>The one way framework code calls code it doesn't own. A call runs inside a <c>try</c> whose <c>catch</c>
/// hands the fault to <see cref="Claim"/>, so a throw goes to the thread's fault sink and the framework carries on;
/// with no sink, as outside any update, it goes to the caller. The claim runs in the catch body, never an exception
/// filter, so the sink sees user code only after its <c>finally</c> blocks ran.</summary>
[FramePath]
internal static class UserCode
{
    [ThreadStatic]
    static IFaultSink? t_sink;

    [ThreadStatic]
    static long t_calls;

    [ThreadStatic]
    static long t_faultAt;

    [ThreadStatic]
    static long t_faultEvery;

    [ThreadStatic]
    static long t_retried;

    [ThreadStatic]
    static bool t_retriedOnly;

    /// <summary>Makes <paramref name="sink"/> the thread's fault sink until the scope ends.</summary>
    public static Entered Enter(IFaultSink sink)
    {
        var previous = t_sink;
        t_sink = sink;
        return new Entered(previous);
    }

    /// <summary>Counts one call of user code, and throws an <see cref="InjectedFault"/> at each call
    /// <see cref="Inject"/> named. Called first inside the <c>try</c> that claims the call's faults.</summary>
    public static void Count() => Tick(retried: false);

    // Only for a call made again once everything renders and lays out again: a render, effect, Mounted, layout or draw.
    public static void CountRetried() => Tick(retried: true);

    // A fault injected here throws out through the render that called back, as one it threw midway would.
    public static void CountReentry() => Tick(retried: true);

    // No seam claims a trusted read's fault, so one injected there is marked for a sweep to tell from a missed claim.
    public static void CountTrusted() => Tick(retried: false, trusted: true);

    static void Tick(bool retried, bool trusted = false)
    {
        t_calls++;
        if (retried)
            t_retried++;
        var call =
            !t_retriedOnly ? t_calls
            : retried ? t_retried
            : 0;
        if (call == 0 || call != t_faultAt)
            return;
        t_faultAt = t_faultEvery > 0 ? t_faultAt + t_faultEvery : 0;
        throw new InjectedFault(call, trusted);
    }

    /// <summary>Hands <paramref name="fault"/> to the thread's sink and claims it, or leaves it to the caller when
    /// there is none.</summary>
    public static bool Claim(Exception fault)
    {
        if (fault is CheckFailure || t_sink is not { } sink)
            return false;
        sink.Fault(fault);
        return true;
    }

    /// <summary>Reports a fault the framework found in what user code gave it, such as a list with no bound, to the
    /// thread's sink, or throws it when there is none.</summary>
    public static void Fault(Exception fault)
    {
        if (!Claim(fault))
            throw fault;
    }

    public static void Run<TState>(TState state, Action<TState> fn)
    {
        try
        {
            Count();
            fn(state);
        }
        catch (Exception fault)
        {
            if (!Claim(fault))
                throw;
        }
    }

    public static void Run<TState, TArg>(TState state, TArg arg, Action<TState, TArg> fn)
        where TArg : allows ref struct
    {
        try
        {
            Count();
            fn(state, arg);
        }
        catch (Exception fault)
        {
            if (!Claim(fault))
                throw;
        }
    }

    public static TResult Run<TState, TResult>(
        TState state,
        Func<TState, TResult> fn,
        TResult fallback
    )
    {
        try
        {
            Count();
            return fn(state);
        }
        catch (Exception fault)
        {
            if (!Claim(fault))
                throw;
            return fallback;
        }
    }

    public static TResult Run<TState, TArg, TResult>(
        TState state,
        TArg arg,
        Func<TState, TArg, TResult> fn,
        TResult fallback
    )
    {
        try
        {
            Count();
            return fn(state, arg);
        }
        catch (Exception fault)
        {
            if (!Claim(fault))
                throw;
            return fallback;
        }
    }

    public static bool RunRetried<TState>(TState state, Action<TState> fn)
    {
        try
        {
            CountRetried();
            fn(state);
            return true;
        }
        catch (Exception fault)
        {
            if (!Claim(fault))
                throw;
            return false;
        }
    }

    public static bool RunRetried<TState, TArg>(TState state, TArg arg, Action<TState, TArg> fn)
        where TArg : allows ref struct
    {
        try
        {
            CountRetried();
            fn(state, arg);
            return true;
        }
        catch (Exception fault)
        {
            if (!Claim(fault))
                throw;
            return false;
        }
    }

    public static void Tell<THandler, TSender, TArgs>(
        ref HeldFault held,
        THandler handler,
        TSender sender,
        TArgs args,
        Action<THandler, TSender, TArgs> tell
    )
        where TArgs : allows ref struct
    {
        try
        {
            Count();
            tell(handler, sender, args);
        }
        catch (Exception fault)
        {
            if (!Claim(fault))
                held.Hold(fault);
        }
    }

    public static void Raise<THandler, TSender, TArgs>(
        ref HeldFault held,
        THandler? handlers,
        TSender sender,
        TArgs args,
        Action<THandler, TSender, TArgs> tell
    )
        where THandler : Delegate
        where TArgs : allows ref struct
    {
        foreach (var handler in Delegate.EnumerateInvocationList(handlers))
            Tell(ref held, handler, sender, args, tell);
    }

    public static void Raise<THandler, TSender, TArgs>(
        THandler? handlers,
        TSender sender,
        TArgs args,
        Action<THandler, TSender, TArgs> tell
    )
        where THandler : Delegate
        where TArgs : allows ref struct
    {
        var held = default(HeldFault);
        Raise(ref held, handlers, sender, args, tell);
        held.Rethrow();
    }

    public static void Raise(ref HeldFault held, Action? handlers) =>
        Raise(ref held, handlers, 0, 0, static (handler, _, _) => handler());

    public static void Raise(Action? handlers)
    {
        var held = default(HeldFault);
        Raise(ref held, handlers);
        held.Rethrow();
    }

    public static void Raise(EventHandler? handlers, object sender) =>
        Raise(
            handlers,
            sender,
            EventArgs.Empty,
            static (handler, sender, args) => handler(sender, args)
        );

    public static void Raise<TArgs>(EventHandler<TArgs>? handlers, object sender, TArgs args) =>
        Raise(handlers, sender, args, static (handler, sender, args) => handler(sender, args));

    public static void Raise(
        PropertyChangedEventHandler? handlers,
        object sender,
        PropertyChangedEventArgs args
    ) => Raise(handlers, sender, args, static (handler, sender, args) => handler(sender, args));

    /// <summary>From now on this thread, throws an <see cref="InjectedFault"/> in place of call
    /// <paramref name="first"/> of user code, counting from 1, and of every <paramref name="every"/>th call after it
    /// when that is above 0, counting only retried calls when <paramref name="retriedOnly"/>; a
    /// <paramref name="first"/> of 0 turns injection off.</summary>
    public static void Inject(long first, long every, bool retriedOnly = false)
    {
        t_calls = t_retried = 0;
        t_faultAt = first;
        t_faultEvery = every;
        t_retriedOnly = retriedOnly;
    }

    /// <summary>How many calls of user code this thread has counted since the last <see cref="Inject"/>.</summary>
    public static long Calls => t_calls;

    public static long RetriedCalls => t_retried;

    public readonly ref struct Entered
    {
        readonly IFaultSink? _previous;

        internal Entered(IFaultSink? previous) => _previous = previous;

        public void Dispose() => t_sink = _previous;
    }
}

/// <summary>The fault <see cref="UserCode.Inject"/> throws in place of a call of user code.</summary>
internal sealed class InjectedFault(long call, bool trusted = false)
    : Exception(
        $"A fault injected at call {call} of user code{(trusted ? ", a trusted read" : "")}."
    )
{
    public long Call { get; } = call;

    public bool Trusted { get; } = trusted;
}

// No fault sink claims it, so an app's OnFault can't swallow a check that found the framework wrong.
internal sealed class CheckFailure(string message) : InvalidOperationException(message);

/// <summary>A sink that holds the first fault until <see cref="Rethrow"/>, for an operation with no app to report
/// faults to.</summary>
[Seam]
internal struct HeldFault
{
    ExceptionDispatchInfo? _first;

    public readonly bool IsHeld => _first is not null;

    public void Hold(Exception fault) => _first ??= ExceptionDispatchInfo.Capture(fault);

    public void Raise<THandler, TSender, TArgs>(
        THandler? handlers,
        TSender sender,
        TArgs args,
        Action<THandler, TSender, TArgs> tell
    )
        where THandler : Delegate
        where TArgs : allows ref struct
    {
        foreach (var handler in Delegate.EnumerateInvocationList(handlers))
        {
            try
            {
                tell(handler, sender, args);
            }
            catch (Exception fault)
            {
                Hold(fault);
            }
        }
    }

    public void Raise(Action? handlers) =>
        Raise(handlers, 0, 0, static (handler, _, _) => handler());

    public void Rethrow()
    {
        if (_first is not { } first)
            return;
        _first = null;
        first.Throw();
    }
}
