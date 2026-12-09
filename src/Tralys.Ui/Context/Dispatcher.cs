using System.Collections.Concurrent;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

/// <summary>The thread a <see cref="UiContext"/> runs on, and the work posted to it, run in post order at its next
/// update. While a call into the context runs, such as an update, input or posted work, the thread's
/// <see cref="SynchronizationContext"/> posts here, so code after an await in a handler, effect or render resumes on
/// the context's thread at a later update.</summary>
[FramePath]
public sealed class Dispatcher : IUiDispatcher
{
    readonly int _thread = Environment.CurrentManagedThreadId;
    readonly Dictionary<Type, PostQueue> _queues = [];
    readonly Queue<PostQueue> _order = new();
    readonly ConcurrentQueue<CrossPost> _inbox = new();
    readonly Posting _posting;
    ValueList<TimedPost> _timed;
    TimeSpan _nextDue = TimeSpan.MaxValue;

    internal Dispatcher() => _posting = new Posting(this);

    internal SynchronizationContext Synchronization => _posting;

    internal TimeSpan NextDue => _nextDue;

    internal bool HasWork(TimeSpan now) => _order.Count > 0 || !_inbox.IsEmpty || _nextDue <= now;

    internal void SettleRuns() => _posting.SettleRuns();

    /// <summary>Whether the calling thread is the context's.</summary>
    public bool CheckAccess() => Environment.CurrentManagedThreadId == _thread;

    /// <exception cref="InvalidOperationException">The calling thread is not the context's.</exception>
    public void VerifyAccess()
    {
        if (!CheckAccess())
            throw new InvalidOperationException(
                "This UI context belongs to another thread; post to it with Dispatcher.Post."
            );
    }

    /// <summary>Runs <paramref name="action"/> at the context's next update.</summary>
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Post(action, static run => run());
    }

    /// <summary>Runs <paramref name="callback"/> at the context's next update; one made over a handle or model that has
    /// moved on by then does nothing. From the context's thread it allocates nothing.</summary>
    public void Post(Callback callback) => Post(callback, static run => run.InvokeUnguarded());

    /// <summary>Runs <paramref name="callback"/> at the context's first update once its <see cref="UiContext.Now"/>
    /// has reached <paramref name="due"/>, in post order among the posts due then; one made over a handle or model
    /// that has moved on by then does nothing. Until then it asks for no frame, and a view's
    /// <see cref="UiView.NeedsFrame"/> turns true as it comes due. It allocates nothing once the waiting posts have
    /// fit.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the context's.</exception>
    public void PostAt(TimeSpan due, Callback callback)
    {
        VerifyAccess();
        _timed.Add(new TimedPost(due, callback));
        if (due < _nextDue)
            _nextDue = due;
    }

    /// <summary>Runs <paramref name="action"/> with <paramref name="state"/> at the context's next update. From the
    /// context's thread it allocates nothing once its state type has been seen; from another, it allocates there.</summary>
    public void Post<TState>(TState state, Action<TState> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Enqueue(new Posted<TState>(state, action));
    }

    void Enqueue<TPost>(TPost post)
        where TPost : struct, IPost
    {
        if (!CheckAccess())
        {
            _inbox.Enqueue(new CrossPost<TPost>(post));
            return;
        }

        if (!_queues.TryGetValue(typeof(TPost), out var queue))
            _queues.Add(typeof(TPost), queue = new PostQueue<TPost>());
        ((PostQueue<TPost>)queue).Items.Enqueue(post);
        _order.Enqueue(queue);
    }

    [FramePath]
    internal void Drain(TimeSpan now)
    {
        var count = _order.Count;
        for (var i = 0; i < count; i++)
        {
            _order.Dequeue().RunNext();
        }

        var cross = _inbox.Count;
        for (var i = 0; i < cross && _inbox.TryDequeue(out var post); i++)
            post.Run();

        if (_nextDue <= now)
            DrainDue(now);
    }

    void DrainDue(TimeSpan now)
    {
        var count = _timed.Count;
        for (var i = 0; i < count; )
        {
            if (_timed[i].Due > now)
            {
                i++;
                continue;
            }
            var callback = _timed[i].Callback;
            _timed.RemoveAt(i);
            count--;
            UserCode.Run(callback, static run => run.InvokeUnguarded());
        }
        var next = TimeSpan.MaxValue;
        for (var i = 0; i < _timed.Count; i++)
            if (_timed[i].Due < next)
                next = _timed[i].Due;
        _nextDue = next;
    }

    readonly record struct TimedPost(TimeSpan Due, Callback Callback);

    interface IPost
    {
        void Run();
    }

    readonly struct Posted<TState>(TState state, Action<TState> action) : IPost
    {
        public void Run() => UserCode.Run(state, action);
    }

    abstract class PostQueue
    {
        public abstract void RunNext();
    }

    sealed class PostQueue<TPost> : PostQueue
        where TPost : struct, IPost
    {
        public readonly Queue<TPost> Items = new();

        public override void RunNext() => Items.Dequeue().Run();
    }

    abstract class CrossPost
    {
        public abstract void Run();
    }

    sealed class CrossPost<TPost>(TPost post) : CrossPost
        where TPost : struct, IPost
    {
        public override void Run() => post.Run();
    }

    sealed class Posting(Dispatcher dispatcher) : SynchronizationContext, ISettlesRuns
    {
        readonly List<InFlight> _watched = [];

        public void Watch(InFlight run) => _watched.Add(run);

        public void SettleRuns()
        {
            for (var i = _watched.Count - 1; i >= 0; i--)
            {
                if (_watched[i].SettleIfDone())
                    _watched.RemoveAt(i);
            }
        }

        public override void Post(SendOrPostCallback d, object? state)
        {
            ArgumentNullException.ThrowIfNull(d);
            dispatcher.Enqueue(new Continuation(d, state));
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
            ArgumentNullException.ThrowIfNull(d);
            if (!dispatcher.CheckAccess())
                throw new NotSupportedException(
                    "A UI context runs work from another thread only as it is posted; post it with Dispatcher.Post."
                );
            d(state);
        }

        public override SynchronizationContext CreateCopy() => this;

        readonly struct Continuation(SendOrPostCallback callback, object? state) : IPost
        {
            public void Run() => UserCode.Run(callback, state, static (run, on) => run(on));
        }
    }
}

[FramePath]
internal struct DueTick
{
    TimeSpan _at;
    bool _posted;

    public static TimeSpan After(TimeSpan from, double seconds)
    {
        var ticks = seconds * TimeSpan.TicksPerSecond;
        // Strictly below the room left as a double, the truncated ticks never pass it.
        return ticks < TimeSpan.MaxValue.Ticks - from.Ticks
            ? from + new TimeSpan((long)ticks)
            : TimeSpan.MaxValue;
    }

    public void Post(UiContext context, TimeSpan at, in Callback tick)
    {
        if (_posted && _at <= at)
            return;
        _posted = true;
        _at = at;
        context.Dispatcher.PostAt(at, tick);
    }

    public bool Take(UiContext context)
    {
        if (!_posted || context.Now < _at)
            return false;
        _posted = false;
        return true;
    }
}
