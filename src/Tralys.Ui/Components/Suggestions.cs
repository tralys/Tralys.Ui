using System.Runtime.ExceptionServices;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui.Components;

/// <summary>Answers a field's text by filling its rows.</summary>
public interface ISuggestionSource
{
    /// <summary>Fills <paramref name="rows"/> for <paramref name="query"/>, now or once an answer lands.</summary>
    [FramePath]
    [UserCode]
    void Suggest(ReadOnlySpan<char> query, SuggestionList rows);

    /// <summary>Drops an answer still on its way.</summary>
    [FramePath]
    [UserCode]
    void Cancel();
}

/// <summary>One row under a field. An answer rewrites it in place rather than replacing it, so showing one allocates
/// nothing.</summary>
public sealed class SuggestionSlot
{
    internal SuggestionSlot() { }

    public string Text { get; private set; } = "";

    /// <summary>The caption above the first row of a group; empty for none.</summary>
    public string Header { get; private set; } = "";

    /// <summary>Quieter text beside the row's own; empty for none.</summary>
    public string Detail { get; private set; } = "";

    /// <summary>What the source attached to the row, for an owner that needs more than its text.</summary>
    public object? Value { get; private set; }

    internal bool StartsGroup { get; private set; }

    [FramePath]
    internal void Show(string text, string header, object? value, string detail, bool startsGroup)
    {
        Text = text;
        Header = header;
        Value = value;
        Detail = detail;
        StartsGroup = startsGroup;
    }
}

/// <summary>Whether an item a group offers matches the field's text.</summary>
public delegate bool SuggestionMatch<in T>(T item, ReadOnlySpan<char> query);

/// <summary>The text, attached value and detail of the row an item shows as.</summary>
public delegate (string Text, object? Value, string Detail) SuggestionRowOf<in T>(T item);

/// <summary>The rows under a field: a fixed set of <see cref="Slots"/> each answer rewrites, so showing one allocates
/// nothing. An answer runs from <see cref="BeginRows"/> through <see cref="AddRow(string, string, object?, string)"/>
/// to <see cref="EndRows"/>, which opens the rows if there are any, lighting the first; <see cref="Move"/> moves the lit
/// row through them. What renders it reads it tracked, so it shows each answer as it lands.</summary>
public sealed class SuggestionList : IObservable
{
    const int MaxPerGroup = 32;

    SuggestionSlot[] _slots;
    ObserverSet _observers;
    int _count;
    int _matches;
    int _selected = -1;
    int _moves;
    bool _open;
    int _more;
    UiContext? _shownIn;
    int _showings;

    public SuggestionList(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _slots = Make(capacity);
    }

    ref ObserverSet IObservable.Observers => ref _observers;

    public IReadOnlyList<SuggestionSlot> Slots => _slots;

    /// <summary>The rows the last answer filled, which stay put while the list is closed.</summary>
    public int Count
    {
        get
        {
            Observation.Read(this, 0);
            return _count;
        }
    }

    /// <summary>Whether a final answer with no rows opens on the empty row instead of closing.</summary>
    public bool OpenWhenEmpty { get; set; }

    public bool IsOpen
    {
        get
        {
            Observation.Read(this, 0);
            return _open;
        }
    }

    /// <summary>Open with no rows, which only a final answer under <see cref="OpenWhenEmpty"/> reaches.</summary>
    public bool IsEmpty => IsOpen && _count == 0;

    /// <summary>Matches past the rows shown.</summary>
    public int MoreCount
    {
        get
        {
            Observation.Read(this, 0);
            return _more;
        }
    }

    /// <summary>The lit row while the list is open.</summary>
    public SuggestionSlot? Selected => IsOpen && _selected >= 0 ? _slots[_selected] : null;

    /// <summary>The context whose frame clock and thread an answer runs on, while rows show the list in a
    /// view.</summary>
    internal UiContext? ShownIn => _shownIn;

    internal void Show(UiContext context)
    {
        _shownIn = context;
        _showings++;
    }

    internal void Hide()
    {
        if (--_showings == 0)
            _shownIn = null;
    }

    /// <summary>Starts an answer; <see cref="AddRow(string, string, object?, string)"/> fills it and
    /// <see cref="EndRows"/> shows it.</summary>
    [FramePath]
    public void BeginRows()
    {
        _count = 0;
        _matches = 0;
    }

    /// <summary>Counts a match, and shows it while a slot is free.</summary>
    [FramePath]
    public void AddRow(string text, string header = "", object? value = null, string detail = "") =>
        Add(text, header, value, detail, startsGroup: header.Length > 0);

    [FramePath]
    internal void Add(string text, string header, object? value, string detail, bool startsGroup)
    {
        _matches++;
        if (_count < _slots.Length)
            _slots[_count++].Show(text, header, value, detail, startsGroup);
    }

    /// <summary>Counts matches a writer leaves out of the rows, so <see cref="MoreCount"/> still counts them.</summary>
    [FramePath]
    public void CountMore(int count) => _matches += count;

    internal int Matches => _matches;

    internal int Moves => _moves;

    [FramePath]
    internal void Cut(int count, int matches)
    {
        _count = count;
        _matches = matches;
    }

    /// <summary>One group's matches, matched once each: the first <paramref name="perGroup"/> as rows, the first of
    /// them under the header <paramref name="header"/> gives for the count of them all, the rest only towards
    /// <see cref="MoreCount"/>.</summary>
    public void AddGroup<T>(
        IReadOnlyList<T> items,
        ReadOnlySpan<char> query,
        SuggestionMatch<T> matches,
        SuggestionRowOf<T> rowOf,
        Func<int, string> header,
        int perGroup
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegative(perGroup);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(perGroup, MaxPerGroup);
        Span<int> shown = stackalloc int[perGroup];
        var count = 0;
        for (var i = 0; i < items.Count; i++)
        {
            if (!matches(items[i], query))
                continue;
            if (count < perGroup)
                shown[count] = i;
            count++;
        }
        var rows = Math.Min(count, perGroup);
        for (var i = 0; i < rows; i++)
        {
            var (text, value, detail) = rowOf(items[shown[i]]);
            Add(text, i == 0 ? header(count) : "", value, detail, startsGroup: i == 0);
        }
        CountMore(count - rows);
    }

    /// <param name="final">Whether more rows may yet arrive for this text; only a final answer opens empty.</param>
    [FramePath]
    public void EndRows(bool final)
    {
        _open = _count > 0 || (final && OpenWhenEmpty);
        _more = _matches - _count;
        _selected = _count > 0 ? 0 : -1;
        _moves++;
        Changed();
    }

    /// <summary>Lights the row <paramref name="direction"/> rows on, wrapping round the ends.</summary>
    [FramePath]
    public void Move(int direction)
    {
        if (!_open || _count == 0)
            return;
        _selected = ((_selected + direction) % _count + _count) % _count;
        _moves++;
        Changed();
    }

    [FramePath]
    public void Select(SuggestionSlot slot)
    {
        if (Light(slot))
            _moves++;
    }

    // The pointer lights a row where it is: bringing it into view would move it from under the pointer.
    [FramePath]
    internal bool Light(SuggestionSlot slot)
    {
        var index = Array.IndexOf(_slots, slot);
        if (index < 0 || index >= _count || index == _selected)
            return false;
        _selected = index;
        _moves = 0;
        Changed();
        return true;
    }

    /// <summary>Whether <paramref name="slot"/> is the lit row, which Enter takes.</summary>
    public bool IsLit(SuggestionSlot slot)
    {
        Observation.Read(this, 0);
        return _open && _selected >= 0 && ReferenceEquals(_slots[_selected], slot);
    }

    [FramePath]
    public void Close()
    {
        if (!_open && _selected < 0)
            return;
        _open = false;
        _selected = -1;
        Changed();
    }

    internal void Resize(int capacity)
    {
        if (capacity == _slots.Length)
            return;
        _slots = Make(capacity);
        _count = 0;
        _matches = 0;
        Close();
    }

    static SuggestionSlot[] Make(int capacity)
    {
        var slots = new SuggestionSlot[capacity];
        for (var i = 0; i < capacity; i++)
            slots[i] = new SuggestionSlot();
        return slots;
    }

    void Changed() => _observers.Notify(this, 0);
}

/// <summary>Names the client holds, matched on every keystroke ignoring case: those starting with the text first, then
/// those holding it, each name once.</summary>
public sealed class LocalSuggestions(Callback<List<string>> fillNames) : ISuggestionSource
{
    readonly List<string> _names = [];
    readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);

    [FramePath]
    public void Suggest(ReadOnlySpan<char> query, SuggestionList rows)
    {
        _names.Clear();
        _seen.Clear();
        fillNames.Invoke(_names);
        rows.BeginRows();
        for (var i = 0; i < _names.Count; i++)
        {
            if (
                _names[i].AsSpan().StartsWith(query, StringComparison.OrdinalIgnoreCase)
                && _seen.Add(_names[i])
            )
                rows.AddRow(_names[i]);
        }
        for (var i = 0; i < _names.Count; i++)
        {
            var name = _names[i].AsSpan();
            if (
                !name.StartsWith(query, StringComparison.OrdinalIgnoreCase)
                && name.Contains(query, StringComparison.OrdinalIgnoreCase)
                && _seen.Add(_names[i])
            )
                rows.AddRow(_names[i]);
        }
        rows.EndRows(final: true);
    }

    public void Cancel() { }
}

/// <summary>The text a source asks the client's own rows for, and the list they go in, between its own begin and
/// end.</summary>
public readonly ref struct SuggestionQuery(ReadOnlySpan<char> text, SuggestionList rows)
{
    public ReadOnlySpan<char> Text { get; } = text;

    public SuggestionList Rows { get; } = rows;
}

/// <summary>A server's reply to a <see cref="RemoteSuggestions{TReply}"/> fetch, and the rows to write it into.</summary>
public readonly struct SuggestionReply<TReply>(TReply reply, SuggestionList rows)
{
    public TReply Reply { get; } = reply;

    public SuggestionList Rows { get; } = rows;
}

/// <summary>Names the server holds, asked once typing pauses, after any the client holds, which show on every
/// keystroke. Until the answer lands, the server's rows shown narrow to those still holding the text, and an answer to
/// text since changed is dropped. The pause runs on the frame clock of the context the rows show in; rows shown in no
/// view ask at once.</summary>
/// <remarks>The fetch may answer on any thread: an answer from another lands at the context's next update, on its
/// thread, as everything that touches the rows does. An answer that fails throws from the context's next update,
/// unless the text changed or the rows were dismissed since it was asked, as such an answer is dropped. Rows shown in
/// no view have no context to land on: they take the answer, or its failure, where the fetch finishes.</remarks>
public sealed class RemoteSuggestions<TReply> : ISuggestionSource, IDisposable
{
    static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    readonly Query<string, ValueTask<TReply>> _fetch;
    readonly Query<SuggestionReply<TReply>, bool> _write;
    readonly Handler<SuggestionQuery> _local;
    Held[] _held = [];
    int _serverStart;
    char[] _query = new char[32];
    int _queryLength;
    string _asked = "";
    int _generation;
    SuggestionList? _rows;
    UiContext? _ticking;
    TimeSpan _due;
    bool _waiting;
    bool _disposed;

    /// <param name="fetch">Asks the server for the text; called once per pause, not per keystroke. One that throws
    /// asks nothing.</param>
    /// <param name="write">Adds the reply's rows between the list's own begin and end; false refuses the reply, so
    /// the list never opens empty on it. A throw refuses it too, and drops the rows it added.</param>
    /// <param name="local">Adds the rows the client holds, ahead of the server's.</param>
    /// <exception cref="ArgumentException"><paramref name="fetch"/> or <paramref name="write"/> is empty.</exception>
    public RemoteSuggestions(
        Query<string, ValueTask<TReply>> fetch,
        Query<SuggestionReply<TReply>, bool> write,
        Handler<SuggestionQuery> local = default
    )
    {
        if (fetch.IsEmpty)
            throw new ArgumentException("Remote suggestions fetch with something.", nameof(fetch));
        if (write.IsEmpty)
            throw new ArgumentException("Remote suggestions write with something.", nameof(write));
        _fetch = fetch;
        _write = write;
        _local = local;
    }

    [FramePath]
    public void Suggest(ReadOnlySpan<char> query, SuggestionList rows)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _rows = rows;
        _generation++;
        Narrow(query, rows);
        if (query.Length > _query.Length)
            _query = new char[query.Length * 2];
        query.CopyTo(_query);
        _queryLength = query.Length;
        if (rows.ShownIn is not { } clock)
        {
            _waiting = false;
            Ask();
            return;
        }
        _due = clock.Now + Pause;
        _waiting = true;
        Wait(clock);
    }

    [FramePath]
    public void Cancel()
    {
        _generation++;
        _waiting = false;
    }

    public void Dispose()
    {
        _disposed = true;
        Cancel();
    }

    [FramePath]
    void Wait(UiContext clock)
    {
        if (_ticking == clock)
            return;
        _ticking = clock;
        clock.Dispatcher.Post(
            Callback.Of(this, clock, static (source, clock) => source.Tick(clock))
        );
    }

    [FramePath]
    void Tick(UiContext clock)
    {
        if (_ticking != clock)
            return;
        _ticking = null;
        if (!_waiting)
            return;
        if (_rows?.ShownIn is { } shown && shown.Now < _due)
        {
            Wait(shown);
            return;
        }
        _waiting = false;
        Ask();
    }

    [FramePath]
    void Narrow(ReadOnlySpan<char> query, SuggestionList rows)
    {
        if (_held.Length < rows.Slots.Count)
            _held = new Held[rows.Slots.Count];
        var held = 0;
        var header = "";
        var starts = false;
        var shown = rows.IsOpen ? rows.Count : 0;
        for (var i = _serverStart; i < shown; i++)
        {
            var slot = rows.Slots[i];
            if (slot.StartsGroup)
            {
                header = slot.Header;
                starts = true;
            }
            if (!slot.Text.AsSpan().Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            _held[held++] = new Held(slot.Text, header, slot.Value, slot.Detail, starts);
            header = "";
            starts = false;
        }
        rows.BeginRows();
        WriteLocal(query, rows);
        for (var i = 0; i < held; i++)
        {
            ref readonly var row = ref _held[i];
            rows.Add(row.Text, row.Header, row.Value, row.Detail, row.StartsGroup);
        }
        Array.Clear(_held, 0, held);
        rows.EndRows(final: false);
    }

    [FramePath]
    void WriteLocal(ReadOnlySpan<char> query, SuggestionList rows)
    {
        var asked = new SuggestionQuery(query, rows);
        _local.Invoke(ref asked);
        _serverStart = rows.Count;
    }

    void Ask()
    {
        var query = _query.AsSpan(0, _queryLength);
        if (!query.SequenceEqual(_asked))
            _asked = new string(query);
        var generation = _generation;
        if (!_fetch.TryAsk(_asked, out var reply, out var fault))
        {
            if (fault is not null && !UserCode.Claim(fault))
                ExceptionDispatchInfo.Throw(fault);
            return;
        }
        if (reply.IsCompleted)
            Answer(reply.Result, generation);
        else
            _ = Await(reply, generation);
    }

    async Task Await(ValueTask<TReply> reply, int generation)
    {
        TReply answer;
        try
        {
            answer = await reply;
        }
        catch (Exception e) when (Elsewhere() is { } clock)
        {
            clock.Dispatcher.Post(
                Callback.Of(
                    new Failed(this, ExceptionDispatchInfo.Capture(e), generation),
                    static failed => failed.Land()
                )
            );
            return;
        }
        catch (Exception e)
        {
            Fault(e, generation);
            return;
        }
        if (Elsewhere() is { } context)
        {
            context.Dispatcher.Post(
                Callback.Of(
                    new Answered(this, answer, generation),
                    static answered => answered.Land()
                )
            );
            return;
        }
        try
        {
            Answer(answer, generation);
        }
        catch (Exception e)
        {
            Fault(e, generation);
        }
    }

    UiContext? Elsewhere() =>
        _rows?.ShownIn is { } clock && !clock.Dispatcher.CheckAccess() ? clock : null;

    void Fail(ExceptionDispatchInfo error, int generation)
    {
        if (generation == _generation)
            error.Throw();
    }

    void Fault(Exception fault, int generation)
    {
        if (generation == _generation && !(_rows?.ShownIn is not null && UserCode.Claim(fault)))
            Rethrow(Task.FromException(fault));
    }

    // Nothing awaits the fetch: its fault goes where an async void's does.
    static async void Rethrow(Task faulted) => await faulted;

    void Answer(TReply reply, int generation)
    {
        if (generation != _generation || _rows is not { } rows)
            return;
        // A lit row other than the first is one the user picked; a default pick follows the answer's first row.
        string? litText = null;
        object? litValue = null;
        if (rows.Selected is { } lit && lit != rows.Slots[0])
        {
            litText = lit.Text;
            litValue = lit.Value;
        }
        rows.BeginRows();
        WriteLocal(_asked, rows);
        var local = rows.Matches;
        if (!_write.TryAsk(new SuggestionReply<TReply>(reply, rows), out var final, out var fault))
            rows.Cut(_serverStart, local);
        rows.EndRows(final);
        if (litText is not null)
            Relight(rows, litText, litValue);
        if (fault is not null && !UserCode.Claim(fault))
            ExceptionDispatchInfo.Throw(fault);
    }

    static void Relight(SuggestionList rows, string text, object? value)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var slot = rows.Slots[i];
            if (slot.Text == text && Equals(slot.Value, value))
            {
                rows.Select(slot);
                return;
            }
        }
    }

    readonly record struct Held(
        string Text,
        string Header,
        object? Value,
        string Detail,
        bool StartsGroup
    );

    sealed class Answered(RemoteSuggestions<TReply> source, TReply reply, int generation)
    {
        public void Land() => source.Answer(reply, generation);
    }

    sealed class Failed(
        RemoteSuggestions<TReply> source,
        ExceptionDispatchInfo error,
        int generation
    )
    {
        public void Land() => source.Fail(error, generation);
    }
}
