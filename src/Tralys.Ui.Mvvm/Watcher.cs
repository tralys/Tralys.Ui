using System.Diagnostics.CodeAnalysis;

namespace Tralys.Ui.Mvvm;

sealed class Watcher<T> : IChangeObserver, IDisposable
{
    static readonly Action<(Watcher<T> Watcher, T Value)> React = static reacting =>
        reacting.Watcher.Reacted(reacting.Value);

    readonly Func<T> _select;
    readonly Action<T> _react;
    readonly Action<Exception>? _onFault;
    Dependencies _dependencies;
    T? _value;
    bool _hasValue;
    bool _disposed;

    public Watcher(
        Func<T> select,
        Action<T> react,
        IUiDispatcher? dispatcher,
        bool now,
        Action<Exception>? onFault
    )
    {
        _select = select;
        _react = react;
        _onFault = onFault;
        _dependencies = new Dependencies(dispatcher);
        try
        {
            if (!TrySelect(out var first))
                return;
            _value = first;
            _hasValue = true;
            if (now)
                RunReact(first);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    ref Dependencies IChangeObserver.Dependencies => ref _dependencies;

    void IChangeObserver.OnChanged(object source, int property)
    {
        if (_disposed)
            return;

        if (
            !TrySelect(out var next)
            || (_hasValue && EqualityComparer<T>.Default.Equals(_value, next))
        )
            return;

        _value = next;
        _hasValue = true;
        RunReact(next);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _dependencies.Clear();
    }

    bool TrySelect([MaybeNullWhen(false)] out T value)
    {
        var scope = Observation.Track(this);
        try
        {
            UserCode.Count();
            value = _select();
        }
        catch (Exception e)
        {
            scope.Complete(keepDropped: true);
            if (!Reported(e) && !UserCode.Claim(e))
                throw;
            value = default;
            return false;
        }
        scope.Dispose();
        return true;
    }

    void RunReact(T value) => Observation.Untracked((this, value), React);

    void Reacted(T value)
    {
        try
        {
            UserCode.Count();
            _react(value);
        }
        catch (Exception e)
        {
            if (!Reported(e) && !UserCode.Claim(e))
                throw;
        }
    }

    bool Reported(Exception fault)
    {
        if (_onFault is not { } onFault)
            return false;
        UserCode.Run((onFault, fault), static f => f.onFault(f.fault));
        return true;
    }
}
