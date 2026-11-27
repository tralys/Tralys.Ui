namespace Tralys.Ui;

/// <summary>A value worked out from its key, kept until the key changes. Under a context's checks, every hit works it
/// out again and throws if the kept value differs, which catches a key that leaves out something the work reads.</summary>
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
    public TValue Get<TState>(
        in TKey key,
        TState state,
        Func<TKey, TState, TValue> work,
        bool checks
    )
    {
        if (_kept && _key.Equals(key))
        {
            if (checks && !work(key, state).Equals(_value))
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
    public static CheckFailure Stale(Type value) =>
        new(
            $"A kept {value.Name} differs from one worked out again for the same key, so the key leaves out something the work reads."
        );

    public static CheckFailure StaleMeasure(NodeKind kind) =>
        new(
            $"A {kind} node's kept measure differs from one worked out again for the same room, so a change it reads left the measure kept."
        );
}
