using System.Runtime.CompilerServices;

namespace Tralys.Ui;

internal interface INavigableRows<in TItem>
{
    [FramePath]
    bool Navigable(TItem item, int index);
}

[FramePath]
internal struct Typeahead
{
    const int MaxTyped = 32;

    static readonly TimeSpan Pause = TimeSpan.FromSeconds(1);

    Typed _typed;
    int _length;
    TimeSpan _at;

    internal static bool Takes(Key key) =>
        key is (>= Key.A and <= Key.Z) or (>= Key.D0 and <= Key.D9);

    internal bool Type(Key key, TimeSpan now)
    {
        char typed;
        if (key is >= Key.A and <= Key.Z)
            typed = (char)('a' + (key - Key.A));
        else if (key is >= Key.D0 and <= Key.D9)
            typed = (char)('0' + (key - Key.D0));
        else
            return false;
        if (now - _at > Pause)
            _length = 0;
        _at = now;
        if (_length < MaxTyped)
            _typed[_length++] = typed;
        return true;
    }

    // A space is typed only where it goes on spelling an item, as it otherwise presses or ticks the one reached.
    internal int Space<TItem>(
        IItemsSource<TItem> source,
        Query<TItem, TextValue> text,
        int from,
        INavigableRows<TItem> rows,
        TimeSpan now
    )
    {
        if (_length is 0 or MaxTyped || now - _at > Pause)
            return -1;
        _typed[_length++] = ' ';
        var found = Find(source, text, from, rows);
        if (found >= 0)
            _at = now;
        else
            _length--;
        return found;
    }

    internal readonly int Find<TItem>(
        IItemsSource<TItem> source,
        Query<TItem, TextValue> text,
        int from,
        INavigableRows<TItem> rows
    )
    {
        var count = source.Count;
        if (count == 0 || _length == 0)
            return -1;
        ReadOnlySpan<char> prefix = _typed;
        prefix = prefix[.._length];
        var repeated = true;
        for (var i = 1; i < prefix.Length; i++)
            repeated &= prefix[i] == prefix[0];
        if (repeated)
        {
            prefix = prefix[..1];
            from++;
        }
        from = Math.Clamp(from, 0, count);
        for (var n = 0; n < count; n++)
        {
            var i = (from + n) % count;
            var item = source.ItemAt(i);
            if (
                rows.Navigable(item, i)
                && text.Ask(item, default)
                    .Span.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            )
                return i;
        }
        return -1;
    }

    [InlineArray(MaxTyped)]
    struct Typed
    {
        char _first;
    }
}
