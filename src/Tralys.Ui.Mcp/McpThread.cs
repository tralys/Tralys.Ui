using System.Collections.Concurrent;

namespace Tralys.Ui.Mcp;

/// <summary>Runs tool work on the thread a host's views run on: the host calls <see cref="Drain"/> once a frame, and
/// a tool's task completes once its work ran there.</summary>
public sealed class McpThread
{
    readonly ConcurrentQueue<Action> _queue = new();
    readonly List<Action> _everyDrain = [];

    /// <summary>Runs <paramref name="tick"/> after every drain, for tool state that advances between calls. Register
    /// before the host starts draining.</summary>
    public void OnEveryDrain(Action tick) => _everyDrain.Add(tick);

    /// <summary>Runs <paramref name="work"/> at the next drain; the task completes with its result.</summary>
    public Task<T> Run<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Enqueue(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    /// <inheritdoc cref="Run{T}"/>
    public Task Run(Action work) =>
        Run(() =>
        {
            work();
            return true;
        });

    /// <summary>As <see cref="Run{T}"/>, completing once <paramref name="frames"/> more drains have passed, so a
    /// caller's next call sees what this one's work led to.</summary>
    public Task<T> RunThenWait<T>(Func<T> work, int frames)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Enqueue(() =>
        {
            T result;
            try
            {
                result = work();
            }
            catch (Exception e)
            {
                done.SetException(e);
                return;
            }
            Wait(frames, () => done.SetResult(result));
        });
        return done.Task;
    }

    /// <summary>Completes once <paramref name="frames"/> drains have passed.</summary>
    public Task WaitFrames(int frames)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Enqueue(() => Wait(frames - 1, done.SetResult));
        return done.Task;
    }

    void Wait(int frames, Action then)
    {
        if (frames <= 0)
        {
            then();
            return;
        }
        var remaining = frames;
        void Step()
        {
            if (--remaining <= 0)
                then();
            else
                _queue.Enqueue(Step);
        }
        _queue.Enqueue(Step);
    }

    /// <summary>Runs what was queued before the call, so work that queues itself again waits a real frame, then every
    /// <see cref="OnEveryDrain"/> tick.</summary>
    [FramePath]
    public void Drain()
    {
        var budget = _queue.Count;
        while (budget-- > 0 && _queue.TryDequeue(out var item))
            item();
        for (var i = 0; i < _everyDrain.Count; i++)
            _everyDrain[i]();
    }
}
