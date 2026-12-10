using System.Collections.Concurrent;
using ModelContextProtocol;

namespace Tralys.Ui.Mcp;

/// <summary>Runs tool work on the thread a host's views run on: the host calls <see cref="Drain"/> once a frame, and
/// a tool's task completes once its work ran there.</summary>
public sealed class McpThread
{
    readonly ConcurrentQueue<IWork> _queue = new();
    readonly List<Callback> _everyDrain = [];
    volatile bool _closed;

    /// <summary>Runs <paramref name="tick"/> after every drain, for tool state that advances between calls. Register
    /// before the host starts draining.</summary>
    public void OnEveryDrain(Callback tick) => _everyDrain.Add(tick);

    /// <summary>Runs <paramref name="work"/> at the next drain; the task completes with its result, or faults with what
    /// it threw.</summary>
    public Task<T> Run<T>(Func<T> work) => RunThenWait(work, 0);

    /// <summary>Runs <paramref name="work"/> at the next drain; the task completes once it ran, or faults with what
    /// it threw.</summary>
    public Task Run(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var ran = new Ran(work);
        Enqueue(ran);
        return ran.Done.Task;
    }

    /// <summary>As <see cref="Run{T}"/>, completing once <paramref name="frames"/> more drains have passed, so a
    /// caller's next call sees what this one's work led to.</summary>
    public Task<T> RunThenWait<T>(Func<T> work, int frames)
    {
        ArgumentNullException.ThrowIfNull(work);
        var asked = new Asked<T>(work, frames);
        Enqueue(asked);
        return asked.Done.Task;
    }

    /// <summary>Completes once <paramref name="frames"/> drains have passed.</summary>
    public Task WaitFrames(int frames)
    {
        var waited = new Waited(frames);
        Enqueue(waited);
        return waited.Done.Task;
    }

    void Enqueue(IWork work)
    {
        _queue.Enqueue(work);
        if (_closed)
            FailQueued();
    }

    internal void Close()
    {
        _closed = true;
        FailQueued();
    }

    void FailQueued()
    {
        while (_queue.TryDequeue(out var work))
            work.Fail(new McpException("the app is shutting down"));
    }

    /// <summary>Runs what was queued before the call, so work that queues itself again waits a real frame, then every
    /// <see cref="OnEveryDrain"/> tick.</summary>
    [FramePath]
    public void Drain()
    {
        var budget = _queue.Count;
        while (budget-- > 0 && _queue.TryDequeue(out var work))
            work.Run(this);
        for (var i = 0; i < _everyDrain.Count; i++)
            _everyDrain[i].Invoke();
    }

    interface IWork
    {
        void Run(McpThread thread);

        void Fail(Exception fault);
    }

    [Seam]
    sealed class Ran(Action work) : IWork
    {
        public readonly TaskCompletionSource Done = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        public void Run(McpThread thread)
        {
            try
            {
                UserCode.Count();
                work();
            }
            catch (Exception fault)
            {
                Done.TrySetException(fault);
                return;
            }
            Done.TrySetResult();
        }

        public void Fail(Exception fault) => Done.TrySetException(fault);
    }

    // Tool work runs once per call, so it stays off the frame path; its fault is its task's.
    [Seam]
    sealed class Asked<T>(Func<T> work, int frames) : IWork
    {
        public readonly TaskCompletionSource<T> Done = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        public void Run(McpThread thread)
        {
            T answer;
            try
            {
                UserCode.Count();
                answer = work();
            }
            catch (Exception fault)
            {
                Done.TrySetException(fault);
                return;
            }
            if (frames <= 0)
                Done.TrySetResult(answer);
            else
                thread.Enqueue(new Answered<T>(Done, answer, frames));
        }

        public void Fail(Exception fault) => Done.TrySetException(fault);
    }

    sealed class Answered<T>(TaskCompletionSource<T> done, T answer, int frames) : IWork
    {
        int _left = frames;

        public void Run(McpThread thread)
        {
            if (--_left <= 0)
                done.TrySetResult(answer);
            else
                thread.Enqueue(this);
        }

        public void Fail(Exception fault) => done.TrySetException(fault);
    }

    sealed class Waited(int frames) : IWork
    {
        public readonly TaskCompletionSource Done = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        int _left = frames;

        public void Run(McpThread thread)
        {
            if (--_left <= 0)
                Done.TrySetResult();
            else
                thread.Enqueue(this);
        }

        public void Fail(Exception fault) => Done.TrySetException(fault);
    }
}
