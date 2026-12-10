using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;

namespace Tralys.Ui.Mvvm;

sealed class Watcher<T> : IChangeObserver, IDisposable
{
    static readonly Action<(Watcher<T> Watcher, T Value)> React = static reacting =>
        reacting.Watcher.Reacted(reacting.Value);

    readonly Query<T> _select;
    readonly Callback<T> _react;
    readonly Action<Exception>? _onFault;
    Dependencies _dependencies;
    T? _value;
    bool _hasValue;
    bool _disposed;

    [Trusted]
    public Watcher(
        Query<T> select,
        Callback<T> react,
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
        if (_select.TryAsk(out value, out var fault))
        {
            scope.Dispose();
            return true;
        }
        scope.Complete(keepDropped: true);
        if (fault is not null && !Reported(fault) && !UserCode.Claim(fault))
            ExceptionDispatchInfo.Throw(fault);
        value = default;
        return false;
    }

    void RunReact(T value) => Observation.Untracked((this, value), React);

    void Reacted(T value)
    {
        if (_onFault is null)
            _react.Invoke(value);
        else if (!_react.TryInvoke(value, out var fault))
            Reported(fault);
    }

    bool Reported(Exception fault)
    {
        if (_onFault is not { } onFault)
            return false;
        UserCode.Run((onFault, fault), static f => f.onFault(f.fault));
        return true;
    }
}
