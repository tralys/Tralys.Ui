using System.Runtime.CompilerServices;

namespace Tralys.Ui.Mvvm;

/// <summary>A verb a view model offers: what it runs, and whether it can run now. A control handed one greys while it
/// can't, and a run it refuses does nothing. An asynchronous one refuses until its handler completes, and settles on
/// the synchronization context it ran on, so a throw in its handler, before or after an await, goes to the UI
/// context's <c>OnFault</c> as a synchronous one's does.</summary>
public sealed class Command
{
    readonly Callback _run;
    readonly AsyncCallback _runAsync;
    readonly Query<bool> _canRun;
    readonly InFlight? _inFlight;

    /// <param name="run">What it runs.</param>
    /// <param name="canRun">Whether it can run now; always, when empty, and never while it throws. A render asking
    /// follows what it reads.</param>
    /// <exception cref="ArgumentException"><paramref name="run"/> is empty.</exception>
    public Command(Callback run, Query<bool> canRun = default)
    {
        if (run.IsEmpty)
            throw new ArgumentException("A command runs something.", nameof(run));
        _run = run;
        _canRun = canRun;
    }

    /// <param name="run">What it runs; it can't run again until the task completes.</param>
    /// <param name="canRun">Whether it can run now; always, when empty, and never while it throws. A render asking
    /// follows what it reads.</param>
    /// <exception cref="ArgumentException"><paramref name="run"/> is empty.</exception>
    public Command(AsyncCallback run, Query<bool> canRun = default)
    {
        if (run.IsEmpty)
            throw new ArgumentException("A command runs something.", nameof(run));
        _runAsync = run;
        _canRun = canRun;
        _inFlight = new InFlight();
    }

    /// <summary>Whether <see cref="Run"/> runs now: no earlier run is in flight, and its check says yes.
    /// Tracked.</summary>
    public bool CanRun => !IsRunning && (_canRun.IsEmpty || _canRun.Ask(false));

    /// <summary>Whether an asynchronous run is still in flight. Tracked.</summary>
    public bool IsRunning => _inFlight?.IsRunning ?? false;

    /// <summary>Runs it, unless it can't run now.</summary>
    public void Run()
    {
        if (!CanRun)
            return;
        if (_inFlight is { } inFlight)
            inFlight.Start(_runAsync);
        else
            _run.Invoke();
    }

    /// <summary>Runs <paramref name="command"/> while it can run; null makes an empty callback.</summary>
    public static implicit operator Callback(Command? command) =>
        command is null ? default : new(new CallbackCore(command, null, 0, Gate.Id));

    sealed class Gate : CallbackInvoker<NoArg>
    {
        public static readonly int Id = Invokers<CallbackInvoker<NoArg>>.Add(new Gate());

        public override bool IsGated => true;

        public override void Invoke(object fn, object? a, object? b, long value, ref NoArg arg) =>
            Unsafe.As<Command>(fn).Run();

        public override bool CanRun(object fn, object? a, long value) =>
            Unsafe.As<Command>(fn).CanRun;
    }
}

/// <summary>A <see cref="Command"/> whose run takes a <typeparamref name="T"/>, such as the row it acts on.</summary>
public sealed class Command<T>
{
    readonly Callback<T> _run;
    readonly AsyncCallback<T> _runAsync;
    readonly Query<T, bool> _canRun;
    readonly InFlight? _inFlight;

    /// <param name="run">What it runs.</param>
    /// <param name="canRun">Whether it can run now with a parameter; always, when empty, and never while it throws. A
    /// render asking follows what it reads.</param>
    /// <exception cref="ArgumentException"><paramref name="run"/> is empty.</exception>
    public Command(Callback<T> run, Query<T, bool> canRun = default)
    {
        if (run.IsEmpty)
            throw new ArgumentException("A command runs something.", nameof(run));
        _run = run;
        _canRun = canRun;
    }

    /// <param name="run">What it runs; it can't run again, with any parameter, until the task completes.</param>
    /// <param name="canRun">Whether it can run now with a parameter; always, when empty, and never while it throws. A
    /// render asking follows what it reads.</param>
    /// <exception cref="ArgumentException"><paramref name="run"/> is empty.</exception>
    public Command(AsyncCallback<T> run, Query<T, bool> canRun = default)
    {
        if (run.IsEmpty)
            throw new ArgumentException("A command runs something.", nameof(run));
        _runAsync = run;
        _canRun = canRun;
        _inFlight = new InFlight();
    }

    /// <summary>Whether <see cref="Run"/> runs now with <paramref name="parameter"/>: no earlier run is in flight,
    /// and its check says yes. Tracked.</summary>
    public bool CanRun(T parameter) =>
        !IsRunning && (_canRun.IsEmpty || _canRun.Ask(parameter, false));

    /// <summary>Whether an asynchronous run is still in flight. Tracked.</summary>
    public bool IsRunning => _inFlight?.IsRunning ?? false;

    /// <summary>Runs it with <paramref name="parameter"/>, unless it can't run now.</summary>
    public void Run(T parameter)
    {
        if (!CanRun(parameter))
            return;
        if (_inFlight is { } inFlight)
            inFlight.Start(_runAsync, parameter);
        else
            _run.Invoke(parameter);
    }

    /// <summary>Runs <paramref name="command"/> with the argument while it can run with it; null makes an empty
    /// callback.</summary>
    public static implicit operator Callback<T>(Command<T>? command) =>
        command is null ? default : new(new CallbackCore(command, null, 0, Gate.Id));

    internal Callback With(T parameter) => new(CallbackCore.Of(this, parameter, Bound.Id));

    sealed class Gate : CallbackInvoker<T>
    {
        public static readonly int Id = Invokers<CallbackInvoker<T>>.Add(new Gate());

        public override void Invoke(object fn, object? a, object? b, long value, ref T arg) =>
            Unsafe.As<Command<T>>(fn).Run(arg);
    }

    sealed class Bound : CallbackInvoker<NoArg>
    {
        public static readonly int Id = Invokers<CallbackInvoker<NoArg>>.Add(new Bound());

        public override bool IsGated => true;

        public override void Invoke(object fn, object? a, object? b, long value, ref NoArg arg)
        {
            if (CallbackState.Live<T>(a, value))
                Unsafe.As<Command<T>>(fn).Run(CallbackState.Unpack<T>(a, value));
        }

        public override bool CanRun(object fn, object? a, long value) =>
            CallbackState.Live<T>(a, value)
            && Unsafe.As<Command<T>>(fn).CanRun(CallbackState.Unpack<T>(a, value));
    }
}
