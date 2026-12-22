using System.Runtime.CompilerServices;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

/// <summary>Which way a table's rows are ordered by its sort key.</summary>
public enum SortDirection : byte
{
    None,
    Ascending,
    Descending,
}

/// <summary>What a table is sorted by: the <see cref="TableColumn{TItem}.SortKey"/> of one of its columns, and which
/// way.</summary>
public readonly record struct TableSort(UiKey Key, SortDirection Direction);

/// <summary>One column of a <see cref="Table{TItem}"/>: its header, its width, and what each row shows in it.</summary>
public sealed class TableColumn<TItem>
{
    public TextValue Header { get; init; }

    /// <summary>What the header shows in place of <see cref="Header"/>.</summary>
    public Slot HeaderContent { get; init; }

    /// <summary>What an info icon beside the header explains; with none, the header shows no icon.</summary>
    public TextValue Info { get; init; }

    /// <summary>What a click on the header sorts by; unkeyed, the header doesn't sort.</summary>
    public UiKey SortKey { get; init; }

    /// <summary>The width every row gives the column; null fits it to the widest header or cell shown so far, which it
    /// never narrows from, and a <see cref="Fill"/> column to its header.</summary>
    public float? Width { get; init; }

    /// <summary>Whether the column grows, sharing equally with the table's other fill columns the width the rest leave
    /// in the rows' viewport, never narrower than its own.</summary>
    public bool Fill { get; init; }

    /// <summary>The text each row shows in the column while it has no <see cref="Cell"/>; also what a
    /// <see cref="DataTable{TItem}"/> searches, and sorts by without <see cref="Compare"/>. A row it throws for has
    /// none.</summary>
    public Query<TItem, TextValue> Text { get; init; }

    /// <summary>What each row shows in the column.</summary>
    public Slot<TItem> Cell { get; init; }

    /// <summary>How a <see cref="DataTable{TItem}"/> holding its rows orders them by the column; by
    /// <see cref="Text"/>, ignoring case, without it.</summary>
    public Order<TItem> Compare { get; init; }
}

/// <summary>How one row of a <see cref="Table{TItem}"/> draws where it differs from the rest.</summary>
public readonly record struct TableRowLook
{
    /// <summary>A fill under the row while it is neither selected nor lit, such as a group row's band.</summary>
    public Paint Background { get; init; }

    /// <summary>The row's opacity, its cells' controls included, which stay enabled, as a row that is off but
    /// editable dims; 1 when null.</summary>
    public float? Opacity { get; init; }
}

public readonly record struct TableProps<TItem>
{
    public IItemsSource<TItem>? Items { get; init; }

    public KeyOf<TItem> ItemKey { get; init; }

    public TableColumn<TItem>[]? Columns { get; init; }

    /// <summary>The selected row's key, shown selected while <see cref="Selectable"/>.</summary>
    public UiKey Value { get; init; }

    public Callback<UiKey> OnValueChange { get; init; }

    /// <summary>Whether a press or an arrow selects a row; off, rows only light under the pointer.</summary>
    public bool Selectable { get; init; }

    /// <summary>Enter on the focused row, or a double click on one, as a list's item activation.</summary>
    public Callback<UiKey> OnRowActivate { get; init; }

    public TableSort Sort { get; init; }

    /// <summary>A click on a header with a sort key reports its sort here: descending first, then ascending, then
    /// none. With none, headers don't sort.</summary>
    public Callback<TableSort> OnSortChange { get; init; }

    /// <summary>Whether a gripper at each header's right edge drags its column wider or narrower.</summary>
    public bool Resizable { get; init; }

    /// <summary>Whether a header dragged along the header row moves its column there; true by default.</summary>
    public bool? Reorderable { get; init; }

    /// <summary>Whether columns wider than the table scroll sideways, the header row with the rows; true by default.
    /// Off, they're clipped.</summary>
    public bool? ScrollsSideways { get; init; }

    /// <summary>When the bar down the rows' right edge, under the header row, shows; while it does, the rows stop short
    /// of it.</summary>
    public ScrollbarVisibility VerticalScrollbar { get; init; }

    /// <summary>When the bar along the table's bottom edge shows, while <see cref="ScrollsSideways"/> columns wider than
    /// the table scroll; while it does, the rows stop short of it.</summary>
    public ScrollbarVisibility HorizontalScrollbar { get; init; }

    /// <summary>The rows' size; <see cref="ComponentSize.Sm"/> by default.</summary>
    public ComponentSize? Size { get; init; }

    /// <summary>What the table shows over its rows while it has none.</summary>
    public TextValue EmptyText { get; init; }

    /// <summary>What a row <see cref="IsFullRow"/> accepts shows across every column, in place of its cells.</summary>
    public Slot<TItem> FullRow { get; init; }

    /// <summary>Rows it accepts show <see cref="FullRow"/>; one it throws for shows its cells.</summary>
    public Query<TItem, bool> IsFullRow { get; init; }

    /// <summary>The inset of what a full row shows; the cells' own, 6 each side, by default.</summary>
    public Thickness? FullRowInset { get; init; }

    /// <summary>Rows it accepts are disabled: greyed out, and never selected or focused. One it throws for is
    /// disabled.</summary>
    public Query<TItem, bool> IsRowDisabled { get; init; }

    /// <summary>How each row draws where it differs from the rest: a band under it, a dimmed opacity. One it throws
    /// for draws as the rest.</summary>
    public Query<TItem, TableRowLook> RowLook { get; init; }

    /// <summary>The rows' scroll position; the table's own while it is none.</summary>
    public ScrollHandle Scroll { get; init; }

    /// <summary>Builds every row, however many the viewport shows, as a short table sized to its rows does.</summary>
    public bool RealizeAll { get; init; }

    public Length Width { get; init; }

    public Length Height { get; init; }

    public bool Disabled { get; init; }
}

public readonly record struct TableHeaderRowProps<TItem>
{
    public TableColumn<TItem>[]? Columns { get; init; }

    public TableSort Sort { get; init; }
}

public readonly record struct TableRowProps<TItem>
{
    public required TItem Item { get; init; }

    public int Index { get; init; }

    public TableColumn<TItem>[]? Columns { get; init; }

    /// <summary>The row's size; <see cref="ComponentSize.Sm"/> by default.</summary>
    public ComponentSize? Size { get; init; }

    public Slot<TItem> FullRow { get; init; }

    public Query<TItem, bool> IsFullRow { get; init; }

    public Thickness? FullRowInset { get; init; }

    /// <summary>How the row draws where it differs from the rest.</summary>
    public TableRowLook Look { get; init; }

    public bool Disabled { get; init; }
}

internal readonly record struct TableContext(
    TableLayout? Layout,
    int Version,
    float Gutter,
    bool Sorts,
    bool Resizable
);

/// <summary>A <see cref="Table{TItem}"/>'s context key and parts.</summary>
public static partial class Table
{
    internal static readonly ContextKey<TableContext> Context = new("Table", default);

    internal static readonly Thickness CellPadding = new(6f, 0f, 6f, 0f);

    /// <summary>Space past the last column, so the header row's rule runs beside the rows' last cell.</summary>
    internal const float RowEnd = 2f;

    /// <summary>A table's header row: a header per column, in the table's column order, at the columns' widths. Inside
    /// a <see cref="Table{TItem}"/> it sorts, resizes and reorders as the table allows; on its own it shows the
    /// columns' headers at their own widths.</summary>
    public sealed partial class HeaderRow<TItem> : Component<TableHeaderRowProps<TItem>>
    {
        protected override void Render(Ui ui, in TableHeaderRowProps<TItem> p)
        {
            var columns = p.Columns ?? [];
            var c = ui.Use(Context);
            var layout = c.Layout;
            var t = ui.Theme;
            var line = layout?.Data.Drop.Value ?? default;
            var disabled = ui.IsDisabled;
            using (
                ui.Box(
                    padding: new Thickness(0f, 0f, RowEnd + c.Gutter, 0f),
                    border: new Border(
                        new Thickness(0f, 0f, 0f, 1f),
                        t.Color(disabled ? ColorToken.BorderDisabled : ColorToken.Border)
                    ),
                    color: t.Color(disabled ? ColorToken.FgDisabled : ColorToken.FgMuted),
                    fontSize: t.FontSize(TextVariant.Caption),
                    fontWeight: t.Weight(WeightToken.Interface),
                    onDrag: layout?.HeaderDrag ?? default,
                    onWheel: layout?.HeaderWheel ?? default,
                    nodeRef: layout?.Data.HeaderRow ?? default
                )
            )
            {
                var count = columns.Length;
                for (var shown = 0; shown < count; shown++)
                {
                    var at = layout?.ColumnAt(shown) ?? shown;
                    var column = columns[at];
                    var size = TableLayout.SizeOf(layout, at, column.Width, column.Fill);
                    ui.TableHeaderCell(
                        index: at,
                        header: column.Header,
                        headerContent: column.HeaderContent,
                        info: column.Info,
                        sortKey: column.SortKey,
                        sorts: c.Sorts && column.SortKey.IsKeyed,
                        sorted: column.SortKey.IsKeyed && p.Sort.Key == column.SortKey
                            ? p.Sort.Direction
                            : SortDirection.None,
                        resizable: c.Resizable,
                        width: size.Width,
                        minWidth: size.MinWidth,
                        measures: size.Measures,
                        basis: size.Basis,
                        grow: size.Grow,
                        shrink: 0f,
                        zIndex: count - shown,
                        key: layout?.IdOf(at) ?? at
                    );
                }
                if (line.Shown)
                    ui.Canvas(
                        state: new ReorderLineLook(line, t.Color(ColorToken.BorderAccent)),
                        draw: ReorderLineLook.Draw,
                        position: Position.Absolute,
                        left: 0f,
                        top: 0f,
                        right: 0f,
                        bottom: 0f,
                        pointerEvents: PointerEvents.None
                    );
            }
        }
    }

    /// <summary>A table's row: a cell per column, in the table's column order, at the columns' widths, each centred
    /// down the row, lit under the pointer and marked while selected. Inside a <see cref="Table{TItem}"/> it shares the
    /// table's column widths; on its own it lays its cells out at the columns' own.</summary>
    public sealed partial class Row<TItem> : Component<TableRowProps<TItem>>
    {
        protected override void Render(Ui ui, in TableRowProps<TItem> p)
        {
            var columns = p.Columns ?? [];
            var c = ui.Use(Context);
            var layout = c.Layout;
            var t = ui.Theme;
            var m = t.Metrics(p.Size ?? ComponentSize.Sm);
            var paint = RowPaint.Of(
                t,
                ui.IsSelected,
                filled: true,
                pressed: false,
                lit: ui.IsHovered,
                disabled: ui.IsDisabled
            );
            var lit = ui.Animate(paint.Fill.Color);
            var full = p.IsFullRow.Ask(p.Item, false);
            using (
                ui.Box(
                    minHeight: m.Height,
                    padding: new Thickness(0f, m.PadY, full ? 0f : RowEnd, m.PadY),
                    radius: t.Radius(RadiusToken.Md),
                    background: lit.A > 0 || !p.Look.Background.IsVisible ? lit : p.Look.Background,
                    opacity: p.Look.Opacity,
                    color: paint.Text,
                    fontSize: m.FontSize,
                    fontWeight: t.Weight(WeightToken.Interface)
                )
            )
            {
                if (full)
                    using (
                        ui.Box(
                            direction: Direction.Column,
                            justify: Justify.Center,
                            grow: 1f,
                            padding: p.FullRowInset ?? CellPadding
                        )
                    )
                        p.FullRow.Render(ui, p.Item, p.Index);
                else
                    Cells(ui, columns, layout, p.Item, p.Index);
            }
        }

        [FramePath]
        static void Cells(
            Ui ui,
            TableColumn<TItem>[] columns,
            TableLayout? layout,
            TItem item,
            int index,
            UiKey key = default,
            [CallerFilePath] string file = "",
            [CallerLineNumber] int line = 0
        )
        {
            using var _ = ui.Fragment(key: key, file: file, line: line);
            var count = columns.Length;
            for (var shown = 0; shown < count; shown++)
            {
                var at = layout?.ColumnAt(shown) ?? shown;
                var column = columns[at];
                var id = layout?.IdOf(at) ?? at;
                var size = TableLayout.SizeOf(layout, at, column.Width, column.Fill);
                var measure =
                    layout is not null && size.Measures && !column.Fill ? ui.Ref(key: id) : default;
                using (
                    ui.Box(
                        direction: Direction.Column,
                        justify: Justify.Center,
                        padding: CellPadding,
                        overflow: Overflow.Clip,
                        width: size.Width,
                        minWidth: size.MinWidth,
                        basis: size.Basis,
                        grow: size.Grow,
                        shrink: 0f,
                        key: id
                    )
                )
                {
                    if (!measure.IsNone)
                        using (
                            ui.Box(
                                direction: Direction.Column,
                                alignSelf: AlignSelf.Start,
                                nodeRef: measure
                            )
                        )
                            Content(ui, column, item, index);
                    else
                        Content(ui, column, item, index);
                }
                if (layout is not null && !measure.IsNone)
                    ui.Effect(
                        layout,
                        new Grown(at, measure.Size.Width + CellPadding.Left + CellPadding.Right),
                        static (l, g, _) => l.Grow(g.Column, g.Width),
                        key: id
                    );
            }
        }

        [FramePath]
        static void Content(
            Ui ui,
            TableColumn<TItem> column,
            TItem item,
            int index,
            UiKey key = default,
            [CallerFilePath] string file = "",
            [CallerLineNumber] int line = 0
        )
        {
            using var _ = ui.Fragment(key: key, file: file, line: line);
            if (!column.Cell.IsEmpty)
                column.Cell.Render(ui, item, index);
            else if (column.Text is { IsEmpty: false } text)
                ui.Text(text.Ask(item, default));
        }
    }
}

internal readonly record struct Grown(int Column, float Width);

internal readonly record struct TableRowShape<TItem>(
    TableColumn<TItem>[]? Columns,
    ComponentSize? Size,
    Slot<TItem> FullRow,
    Query<TItem, bool> IsFullRow,
    Thickness? FullRowInset,
    Query<TItem, bool> IsRowDisabled,
    Query<TItem, TableRowLook> RowLook
);

/// <summary>A scrolling table of <see cref="TableProps{TItem}.Items"/>, a row each, under a header row of its
/// <see cref="TableProps{TItem}.Columns"/>. Given a height, or grown by its caller from <c>basis: 0</c>, it builds only
/// the rows in view, reused as it scrolls; under <see cref="TableProps{TItem}.RealizeAll"/> it can go without, standing
/// as tall as all its rows.</summary>
/// <remarks>Rows light under the pointer; while <see cref="TableProps{TItem}.Selectable"/>, a press or an arrow reports
/// the row's key through <see cref="TableProps{TItem}.OnValueChange"/>, and the row whose key is
/// <see cref="TableProps{TItem}.Value"/> shows selected. A click on a header with a sort key reports the next sort
/// through <see cref="TableProps{TItem}.OnSortChange"/>, and the header of the column
/// <see cref="TableProps{TItem}.Sort"/> names shows its direction. A header dragged along the header row moves its
/// column there, and with <see cref="TableProps{TItem}.Resizable"/> a gripper at its right edge drags its width; both
/// are the table's own. Columns wider than the table scroll sideways with the header row, and a wheel turn or a finger
/// on the header row scrolls the rows.</remarks>
public sealed partial class Table<TItem> : Component<TableProps<TItem>>
{
    protected override void Render(Ui ui, in TableProps<TItem> p)
    {
        var items = p.Items ?? throw Missing(nameof(p.Items));
        var itemKey = p.ItemKey.IsEmpty ? throw Missing(nameof(p.ItemKey)) : p.ItemKey;
        var columns = p.Columns ?? throw Missing(nameof(p.Columns));
        var t = ui.Theme;
        var model = ui.Model<TableModel<TItem>>();
        var layout = ui.Model<TableLayout>();
        ref var d = ref model.Data;
        d.Host = ui.Self(p);
        d.Emptied = ui.State(0);
        model.Listen(items);
        var own = ui.ScrollHandle();
        var rows = p.Scroll.IsNone ? own : p.Scroll;
        var sideways = ui.ScrollHandle();
        var scrollsSideways = p.ScrollsSideways ?? true;
        var version = ui.State(0);
        var headerRow = ui.Ref();
        layout.Bind(
            version,
            ui.State<ReorderLine>(default),
            rows,
            sideways,
            headerRow,
            model.SortClicked,
            reorderable: p.Reorderable ?? true,
            resizable: p.Resizable,
            scrollsSideways: scrollsSideways
        );
        layout.Sync(columns);
        var sidewaysBar = scrollsSideways ? p.HorizontalScrollbar : ScrollbarVisibility.Disabled;
        var bars = ListBars.Of(rows, p.VerticalScrollbar, sideways, sidewaysBar);
        ui.Provide(
            Table.Context,
            new TableContext(
                layout,
                version.Value,
                bars.Beside,
                Sorts: !p.OnSortChange.IsEmpty,
                Resizable: p.Resizable
            )
        );
        ui.Provide(
            TableModel<TItem>.Rows,
            new TableRowShape<TItem>(
                p.Columns,
                p.Size,
                p.FullRow,
                p.IsFullRow,
                p.FullRowInset,
                p.IsRowDisabled,
                p.RowLook
            )
        );
        var m = t.Metrics(p.Size ?? ComponentSize.Sm);
        var across = scrollsSideways ? Length.Auto : Length.Full;
        using (
            ui.Box(
                direction: Direction.Column,
                width: p.Width,
                height: p.Height,
                onKeyDown: ListEnds.UpDown
            )
        )
        {
            using (
                ui.Box(
                    direction: Direction.Column,
                    grow: 1f,
                    overflow: Overflow.ScrollX,
                    scroll: sideways,
                    gutter: ListBarParts.SidewaysGutterFor(sidewaysBar),
                    panning: Panning.HorizontalOnly
                )
            )
            {
                using (
                    ui.Box(
                        direction: Direction.Column,
                        overflow: scrollsSideways ? Overflow.Visible : Overflow.Clip,
                        width: across,
                        minWidth: Length.Full
                    )
                )
                    ui.TableHeaderRow(columns: columns, sort: p.Sort);
                ui.VirtualList(
                    items: items,
                    itemKey: itemKey,
                    item: model.Row,
                    rowHeight: m.Height,
                    realizeAll: p.RealizeAll,
                    scroll: rows,
                    selectionMode: p.Selectable ? SelectionMode.Single : SelectionMode.None,
                    selection: model.Selection.Of(p.Selectable ? p.Value : default),
                    onSelectionChange: model.Selected,
                    onAction: p.OnRowActivate,
                    itemDisabled: p.IsRowDisabled,
                    gutter: ListBarParts.GutterFor(p.VerticalScrollbar),
                    grow: 1f,
                    width: across,
                    minWidth: Length.Full
                );
            }
            ui.ListBar(
                scroll: rows,
                visibility: p.VerticalScrollbar,
                top: headerRow.Size.Height,
                bottom: bars.Under
            );
            ui.SidewaysListBar(scroll: sideways, visibility: sidewaysBar, right: bars.Beside);
            if (items.Count == 0 && !p.EmptyText.IsNull)
                using (
                    ui.Box(
                        align: Align.Center,
                        justify: Justify.Center,
                        pointerEvents: PointerEvents.None,
                        position: Position.Absolute,
                        left: 0f,
                        top: 0f,
                        right: 0f,
                        bottom: 0f
                    )
                )
                    ui.EmptyState(text: p.EmptyText);
        }
    }

    static ArgumentException Missing(string prop) => new($"A table needs its {prop}.", prop);
}

[FramePath]
internal sealed class TableModel<TItem> : UiModel<TableModel<TItem>.Values>, IItemsSourceListener
{
    internal static readonly ContextKey<TableRowShape<TItem>> Rows = new("Table.Rows", default);

    internal readonly ShownKey Selection = new();

    internal Slot<TItem> Row =>
        Slot<TItem>.Of(
            this,
            static (ui, _, item, index) =>
            {
                var shape = ui.Use(Rows);
                ui.TableRow(
                    item: item,
                    index: index,
                    columns: shape.Columns,
                    size: shape.Size,
                    fullRow: shape.FullRow,
                    isFullRow: shape.IsFullRow,
                    fullRowInset: shape.FullRowInset,
                    look: shape.RowLook.Ask(item, default),
                    disabled: shape.IsRowDisabled.Disables(item)
                );
            }
        );

    internal Callback<SelectionChange> Selected =>
        Callback<SelectionChange>.Of(this, static (m, change) => m.Select(change));

    internal Callback<UiKey> SortClicked =>
        Callback<UiKey>.Of(this, static (m, key) => m.SortBy(key));

    internal void Listen(IItemsSource<TItem> items)
    {
        ref var d = ref Data;
        if (d.Items.Switch(items, this))
            d.Empty = items.Count == 0;
    }

    void IItemsSourceListener.OnItemsChanged(IItemsSource source, in ItemsChange change)
    {
        ref var d = ref Data;
        if (!ReferenceEquals(source, d.Items.Source) || (source.Count == 0) == d.Empty)
            return;
        d.Empty = !d.Empty;
        d.Emptied.Value = d.Emptied.Peek + 1;
    }

    void Select(in SelectionChange change)
    {
        ref readonly var p = ref Data.Host.Props;
        if (ListPicks.Picks(change, p.Value))
            p.OnValueChange.Invoke(change.Key);
    }

    void SortBy(UiKey key)
    {
        ref readonly var p = ref Data.Host.Props;
        var direction = p.Sort.Key == key ? p.Sort.Direction : SortDirection.None;
        direction = direction switch
        {
            SortDirection.None => SortDirection.Descending,
            SortDirection.Descending => SortDirection.Ascending,
            _ => SortDirection.None,
        };
        p.OnSortChange.Invoke(new TableSort(key, direction));
    }

    internal override void LetGo() => Data.Items.Switch(null, this);

    internal struct Values
    {
        public Host<TableProps<TItem>> Host;
        public State<int> Emptied;
        public ItemsSubscription Items;
        public bool Empty;
    }
}
