using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

/// <summary>A value worked out from its key, kept until the key changes. Under a context whose checks include
/// <see cref="Checks.Memos"/>, every hit works it out again and throws if the kept value differs, which catches a key
/// that leaves out something the work reads.</summary>
[FramePath]
internal struct Memo<TKey, TValue>
    where TKey : IEquatable<TKey>
    where TValue : IEquatable<TValue>
{
    TKey _key;
    TValue _value;
    bool _kept;

    /// <summary>The value for <paramref name="key"/>; <paramref name="work"/> is static and reads only the key and
    /// what the key stands for in <paramref name="state"/>.</summary>
    public TValue Get<TState>(in TKey key, TState state, Func<TKey, TState, TValue> work)
    {
        if (_kept && _key.Equals(key))
        {
            if (Memos.Verifies && !work(key, state).Equals(_value))
                throw Memos.Stale(typeof(TValue));
            return _value;
        }
        _value = work(key, state);
        _key = key;
        _kept = true;
        return _value;
    }

    public void Clear() => _kept = false;
}

internal static class Memos
{
    [ThreadStatic]
    static bool t_verifies;

    /// <summary>Whether every memo hit on this thread works its value out again to check it; each outermost call
    /// into a context sets it from the context's checks.</summary>
    public static bool Verifies
    {
        get => t_verifies;
        set => t_verifies = value;
    }

    [ColdPath]
    public static CheckFailure Stale(Type value) =>
        new(
            $"A kept {value.Name} differs from one worked out again for the same key, so the key leaves out something the work reads."
        );
}
