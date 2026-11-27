using System.Runtime.ExceptionServices;

namespace Tralys.Ui.Mvvm;

/// <summary>Where a fault in code the framework calls but doesn't own goes: an app's <c>OnFault</c>, or held until the
/// operation it interrupted finishes.</summary>
internal interface IFaultSink
{
    void Fault(Exception fault);
}

/// <summary>The one way framework code calls code it doesn't own. A call runs inside a <c>try</c> whose filter is
/// <see cref="Claim"/>, so a throw goes to the thread's fault sink and the framework carries on; with no sink, as
/// outside any update, it goes to the caller.</summary>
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

    static void Tick(bool retried)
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
        throw new InjectedFault(call);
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
        catch (Exception fault) when (Claim(fault)) { }
    }

    public static void Run<TState, TArg>(TState state, TArg arg, Action<TState, TArg> fn)
    {
        try
        {
            Count();
            fn(state, arg);
        }
        catch (Exception fault) when (Claim(fault)) { }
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
        catch (Exception fault) when (Claim(fault))
        {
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
        catch (Exception fault) when (Claim(fault))
        {
            return false;
        }
    }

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
internal sealed class InjectedFault(long call)
    : Exception($"A fault injected at call {call} of user code.")
{
    public long Call { get; } = call;
}

// No fault sink claims it, so an app's OnFault can't swallow a check that found the framework wrong.
internal sealed class CheckFailure(string message) : InvalidOperationException(message);

/// <summary>A sink that holds the first fault until <see cref="Rethrow"/>, for an operation with no app to report
/// faults to.</summary>
internal struct HeldFault
{
    ExceptionDispatchInfo? _first;

    public readonly bool IsHeld => _first is not null;

    public void Hold(Exception fault) => _first ??= ExceptionDispatchInfo.Capture(fault);

    public void Rethrow()
    {
        if (_first is not { } first)
            return;
        _first = null;
        first.Throw();
    }
}
