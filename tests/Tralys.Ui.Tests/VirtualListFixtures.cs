using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed partial class Line : ObservableObject
{
    public Line()
    {
        Name = "";
        Height = 20;
    }

    public required int Id { get; init; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial float Height { get; set; }

    public static ObservableList<Line> Many(int count, float height = 20)
    {
        var lines = new ObservableList<Line>(count);
        for (var i = 0; i < count; i++)
            lines.Add(
                new Line
                {
                    Id = i,
                    Name = "line " + i,
                    Height = height,
                }
            );
        return lines;
    }

    public static readonly KeyOf<Line> ById = KeyOf<Line>.Of(static line => line.Id);
}

public readonly record struct LineRowProps
{
    public required Line Item { get; init; }
}

/// <summary>A row: its line's name, as tall as its line, keeping a click count of its own.</summary>
public sealed class LineRow : Component<LineRowProps>
{
    protected override void Render(Ui ui, in LineRowProps p)
    {
        var line = p.Item;
        var clicks = ui.State(0);
        using (
            ui.Box(
                height: line.Height,
                onClick: Callback.Of(clicks, static c => c.Value++),
                focusable: false
            )
        )
        {
            ui.Text(line.Name);
            ui.Text(ui.Format($"clicks {clicks.Value}"));
        }
    }
}

public static class LineSlots
{
    public static readonly Slot<Line> Rows = Slot<Line>.Of(
        static (ui, line, _) => ui.LineRow(item: line, id: line.Name)
    );

    public static readonly Slot<Line> Inner = Slot<Line>.Of(
        static (ui, line, _) =>
        {
            using (ui.Box(height: line.Height)) { }
        }
    );

    public static Slot<Line> Seen(HashSet<int> seen) =>
        Slot<Line>.Of(
            seen,
            static (ui, s, line, _) =>
            {
                s.Add(line.Id);
                ui.LineRow(item: line, id: line.Name);
            }
        );
}

internal sealed class ListState(ObservableList<Line> lines)
{
    public readonly IItemsSource<Line> Items = ItemsSource.From(lines);
    public readonly SelectionSet Selection = new();
    public ScrollHandle Scroll;
    public int Reports;

    public Callback<SelectionChange> OnSelectionChange =>
        Callback<SelectionChange>.Of(this, static (s, change) => s.Apply(change));

    public void Apply(in SelectionChange change)
    {
        Reports++;
        Selection.Apply(change, Items, Line.ById);
    }

    public UiDriver Render(SelectionMode mode = default, Size size = default)
    {
        var view = size == default ? new Size(300, 200) : size;
        return UiDriver.Render(
            ui =>
            {
                var scroll = ui.ScrollHandle();
                Scroll = scroll;
                ui.VirtualList(
                    items: Items,
                    itemKey: Line.ById,
                    item: LineSlots.Rows,
                    scroll: scroll,
                    selectionMode: mode,
                    selection: Selection,
                    onSelectionChange: OnSelectionChange,
                    height: view.Height,
                    id: "list"
                );
            },
            view
        );
    }
}

/// <summary>A list of plain rows as tall as their lines, handing out the ref of one line's row.</summary>
internal sealed class RevealState(ObservableList<Line> lines, int revealed)
{
    public readonly IItemsSource<Line> Items = ItemsSource.From(lines);
    readonly int _revealed = revealed;
    public ScrollHandle Scroll;
    public NodeRef Revealed;

    public UiDriver Render() =>
        UiDriver.Render(
            ui =>
            {
                Scroll = ui.ScrollHandle();
                ui.VirtualList(
                    items: Items,
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        this,
                        static (ui, state, line, _) =>
                        {
                            var at = ui.Ref();
                            if (line.Id == state._revealed)
                                state.Revealed = at;
                            using (ui.Box(height: line.Height, nodeRef: at, id: line.Name)) { }
                        }
                    ),
                    scroll: Scroll,
                    height: 200
                );
            },
            new Size(300, 200)
        );
}

/// <summary>A list of a million rows 25 high, the row of <see cref="Marked"/> named "marked".</summary>
internal sealed class MillionRows
{
    public const int Marked = 999_995;
    public readonly IItemsSource<int> Items = ItemsSource.From<int>(
        Enumerable.Range(0, 1_000_000).ToArray()
    );
    public ScrollHandle Scroll;

    static readonly Slot<int> Row = Slot<int>.Of(
        static (ui, i, _) =>
        {
            using (ui.Box(height: 25, id: i == Marked ? "marked" : null)) { }
        }
    );

    public UiDriver Render() =>
        UiDriver.Render(
            ui =>
            {
                Scroll = ui.ScrollHandle();
                ui.VirtualList(
                    items: Items,
                    itemKey: KeyOf<int>.Of(static i => i),
                    item: Row,
                    scroll: Scroll,
                    height: 200
                );
            },
            new Size(300, 200)
        );
}

public readonly record struct CountBoxProps
{
    public required Model Model { get; init; }
}

/// <summary>A box as tall as its model's count.</summary>
public sealed class CountBox : Component<CountBoxProps>
{
    protected override void Render(Ui ui, in CountBoxProps p)
    {
        using (ui.Box(height: p.Model.Count)) { }
    }
}

internal sealed class Bounce
{
    public readonly List<(int Id, bool On)> Hovers = [];
    readonly Model _back = new();
    public ScrollHandle Scroll;

    public void ScrollAwayAndBackInOneUpdate(int index)
    {
        _back.Count = 1;
        Scroll.ScrollToIndex(index);
    }

    public UiDriver Render(ObservableList<Line> lines) =>
        UiDriver.Render(
            ui =>
            {
                Scroll = ui.ScrollHandle();
                ui.Effect(
                    this,
                    _back.Count,
                    static (bounce, count, _) =>
                    {
                        if (count != 1)
                            return;
                        bounce._back.Count = 2;
                        bounce.Scroll.ScrollToIndex(0);
                    }
                );
                ui.VirtualList(
                    items: ItemsSource.From(lines),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        Hovers,
                        static (ui, hovers, line, _) =>
                        {
                            using (
                                ui.Box(
                                    height: 20,
                                    onHoverChange: Callback<bool>.Of(
                                        hovers,
                                        line,
                                        static (hovers, line, on) => hovers.Add((line.Id, on))
                                    ),
                                    id: line.Name
                                )
                            ) { }
                        }
                    ),
                    scroll: Scroll,
                    height: 200
                );
            },
            new Size(300, 200)
        );
}

internal sealed class RowEdits
{
    public readonly List<int> Commits = [];
    readonly ObservableText[] _texts;
    readonly ObservableList<Line> _lines;
    readonly Line _added;
    readonly Model _step = new();
    public ScrollHandle Scroll;

    public RowEdits(int count)
    {
        _lines = Line.Many(count);
        _added = new Line { Id = count, Name = "line " + count };
        _texts = new ObservableText[count + 1];
        for (var i = 0; i < _texts.Length; i++)
            _texts[i] = new ObservableText("text " + i);
    }

    public void RemoveFirstAndAddOneInOneUpdate()
    {
        _step.Count = 1;
        _lines.RemoveAt(0);
    }

    public ObservableText TextOf(int id) => _texts[id];

    public UiDriver Render() =>
        UiDriver.Render(
            ui =>
            {
                Scroll = ui.ScrollHandle();
                ui.Effect(
                    this,
                    _step.Count,
                    static (edits, step, _) =>
                    {
                        if (step != 1)
                            return;
                        edits._step.Count = 2;
                        edits._lines.Add(edits._added);
                    }
                );
                ui.VirtualList(
                    items: ItemsSource.From(_lines),
                    itemKey: Line.ById,
                    item: Slot<Line>.Of(
                        this,
                        static (ui, edits, line, _) =>
                            ui.EditableText(
                                text: edits.TextOf(line.Id),
                                onCommit: Callback.Of(
                                    edits.Commits,
                                    line,
                                    static (commits, line) => commits.Add(line.Id)
                                ),
                                id: line.Name,
                                width: 100,
                                height: 20
                            )
                    ),
                    scroll: Scroll,
                    height: 200
                );
            },
            new Size(300, 200)
        );
}

internal sealed class Everything : ISelection
{
    public static readonly Everything Selected = new();

    public bool Contains(UiKey key) => true;

    public int Version => 0;
}

internal sealed class Pick(int id)
{
    public int Id { get; } = id;

    public string Name { get; } = "pick " + id;

    public static readonly KeyOf<Pick> ById = KeyOf<Pick>.Of(static pick => pick.Id);
}

internal sealed class PickSource : IFilteredRows
{
    readonly List<Pick> _rows = [];

    public PickSource(int count)
    {
        for (var i = 0; i < count; i++)
            _rows.Add(new Pick(i));
    }

    public IReadOnlyList<object> Rows => _rows;

    public int ShownCount => (_rows.Count + 1) / 2;

    public bool IsShown(int index) => _rows[index].Id % 2 == 0;

    public event RowsChangedHandler? Changed
    {
        add { }
        remove { }
    }
}

public readonly record struct SourceCountProps
{
    public required IItemsSource Source { get; init; }
}

/// <summary>Writes how many items its source holds as it renders.</summary>
public sealed class SourceCount : Component<SourceCountProps>
{
    protected override void Render(Ui ui, in SourceCountProps p) =>
        ui.Text(ui.Format($"{p.Source.Count}"));
}

public readonly record struct RowWalkProps
{
    public required RowList<string> Rows { get; init; }
}

/// <summary>Writes how many rows it walks through as it renders, reading nothing else of them.</summary>
public sealed class RowWalk : Component<RowWalkProps>
{
    protected override void Render(Ui ui, in RowWalkProps p)
    {
        var walked = 0;
        foreach (var _ in p.Rows)
            walked++;
        ui.Text(ui.Format($"{walked}"));
    }
}
