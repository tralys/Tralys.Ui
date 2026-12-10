using System.Runtime.ExceptionServices;

namespace Tralys.Ui.Mvvm;

internal interface ISettlesRuns
{
    void Watch(InFlight run);
}

// An async method would box its state machine on every run in a Debug build, and on every suspension in any.
sealed class InFlight : IObservable
{
    static readonly SendOrPostCallback SettlePosted = static state =>
        (state as InFlight)?.SettleIfDone();

    readonly Action _completed;
    ObserverSet _observers;
    ValueTask _pending;
    SynchronizationContext? _started;
    int _waiting;
    volatile bool _running;

    public InFlight() => _completed = Completed;

    public ref ObserverSet Observers => ref _observers;

    public bool IsRunning
    {
        get
        {
            Observation.Read(this, 0);
            return _running;
        }
    }

    public void Start(AsyncCallback run)
    {
        Set(true);
        Await(run.Start());
    }

    public void Start<T>(AsyncCallback<T> run, T parameter)
    {
        Set(true);
        Await(run.Start(parameter));
    }

    internal bool SettleIfDone()
    {
        if (Volatile.Read(ref _waiting) == 0)
            return true;
        var running = _pending;
        if (!running.IsCompleted)
            return false;
        if (Interlocked.CompareExchange(ref _waiting, 0, 1) == 1)
            Settle(running);
        return true;
    }

    // A completion awaited without capturing the context never runs inline under it, so the context asks too.
    void Await(ValueTask running)
    {
        if (running.IsCompleted)
        {
            Settle(running);
            return;
        }

        _pending = running;
        _started = SynchronizationContext.Current;
        Volatile.Write(ref _waiting, 1);
        (_started as ISettlesRuns)?.Watch(this);
        running.ConfigureAwait(false).GetAwaiter().UnsafeOnCompleted(_completed);
    }

    // Settled on the context it started in, where a UI context's update has its fault sink.
    void Completed()
    {
        var started = _started;
        if (started is null || started == SynchronizationContext.Current)
            SettleIfDone();
        else
            started.Post(SettlePosted, this);
    }

    void Settle(ValueTask running)
    {
        ExceptionDispatchInfo? fault = null;
        try
        {
            running.GetAwaiter().GetResult();
        }
        catch (Exception e)
        {
            fault = ExceptionDispatchInfo.Capture(e);
        }
        Set(false);
        if (fault is not null && !UserCode.Claim(fault.SourceException))
            fault.Throw();
    }

    void Set(bool running)
    {
        _running = running;
        _observers.Notify(this, 0);
    }
}
