using System.Numerics;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

internal readonly record struct TableHeaderCellProps
{
    public int Index { get; init; }

    public TextValue Header { get; init; }

    public Slot HeaderContent { get; init; }

    public TextValue Info { get; init; }

    public UiKey SortKey { get; init; }

    public bool Sorts { get; init; }

    public SortDirection Sorted { get; init; }

    public bool Resizable { get; init; }

    public Length Width { get; init; }

    public Length MinWidth { get; init; }

    /// <summary>Whether the column fits its widest header or cell, which the header then measures.</summary>
    public bool Measures { get; init; }
}

/// <summary>One column's header: its text, its sort direction while the table sorts by it, its info icon, and the
/// gripper that resizes it. Lit under the pointer while a click on it sorts.</summary>
internal sealed class TableHeaderCell : Component<TableHeaderCellProps>
{
    static readonly Thickness Padding = new(6f, 8f, 6f, 7f);
    const float SortIconSize = 10f;

    protected override void Render(Ui ui, in TableHeaderCellProps p)
    {
        var layout = ui.Use(Table.Context).Layout;
        var t = ui.Theme;
        var cell = ui.Ref();
        layout?.Register(p.Index, cell);
        var content = layout is not null && p.Measures ? ui.Ref() : default;
        var lit =
            !p.Sorts || ui.IsDisabled ? default
            : ui.IsPressed ? t.Color(ColorToken.StatePressed)
            : ui.IsHovered ? t.Color(ColorToken.StateHover)
            : default;
        using (
            ui.Box(
                width: p.Width,
                minWidth: p.MinWidth.IsAuto ? 0f : p.MinWidth,
                background: ui.Animate(lit),
                cursor: p.Sorts ? Cursors.Hand : null,
                onClick: p.Sorts
                    ? Callback.Of(
                        ui.Self(p),
                        static h => h.Use(Table.Context).Layout?.Data.OnSort.Invoke(h.Props.SortKey)
                    )
                    : default,
                focusable: false,
                nodeRef: cell
            )
        )
        {
            using (ui.Box(grow: 1f, overflow: Overflow.Clip))
            using (
                ui.Box(align: Align.Center, gap: 4f, padding: Padding, shrink: 0f, nodeRef: content)
            )
            {
                if (!p.Header.IsNull)
                    ui.Text(p.Header);
                else
                    p.HeaderContent.Render(ui);
                ui.Icon(
                    glyph: IconGlyph.Of(
                        p.Sorted == SortDirection.Ascending ? IconRole.ArrowUp : IconRole.ArrowDown
                    ),
                    size: SortIconSize,
                    color: t.Color(ColorToken.FgAccent),
                    shrink: 0f,
                    collapsed: p.Sorted == SortDirection.None
                );
                if (!p.Info.Span.IsEmpty)
                    using (ui.Tooltip(text: p.Info, shrink: 0f))
                        ui.Icon(variant: IconVariant.Info);
            }
            if (p.Resizable)
                ui.TableGripper(
                    index: p.Index,
                    position: Position.Absolute,
                    top: 0f,
                    right: -TableGripper.Width / 2f,
                    bottom: 0f
                );
        }
        if (layout is not null && !content.IsNone)
            ui.Effect(
                layout,
                new Grown(p.Index, content.Size.Width),
                static (l, g, _) => l.Grow(g.Column, g.Width)
            );
    }
}

internal readonly record struct TableGripperProps
{
    public int Index { get; init; }
}

/// <summary>The grip at a header's right edge, reaching half its width over the next header: dragged sideways it sets
/// its column's width, and its line shows while it's hovered or dragged.</summary>
internal sealed class TableGripper : Component<TableGripperProps>
{
    internal const float Width = 8f;
    const float LineWidth = 2f;

    // Pressable, so a click on the grip is its own and never sorts the header under it.
    static readonly Callback Swallow = Callback.Of(static () => { });

    protected override void Render(Ui ui, in TableGripperProps p)
    {
        var t = ui.Theme;
        using (
            ui.Box(
                justify: Justify.Center,
                width: Width,
                cursor: ui.IsDisabled ? null : Cursors.SizeWe,
                onClick: Swallow,
                focusable: false,
                onDrag: Handler<DragEvent>.Of(
                    ui.Self(p),
                    static (h, ref e) => h.Use(Table.Context).Layout?.Resize(h.Props.Index, ref e)
                )
            )
        )
        using (
            ui.Box(
                width: LineWidth,
                background: t.Color(ColorToken.BorderHover),
                hidden: !(ui.IsHovered || ui.IsCapturing)
            )
        ) { }
    }
}

internal readonly record struct CellSize(
    Length Width,
    Length MinWidth,
    Length Basis,
    float Grow,
    bool Measures
);

/// <summary>A table's column layout, shared by its header row and its rows: the order the columns show in, the widths
/// their cells were measured at and the widths their grippers dragged, and the drags on the header row.</summary>
[FramePath]
internal sealed class TableLayout : UiModel<TableLayout.Values>
{
    const float Notch = 48f;

    const float Narrowest = 2f * TableGripper.Width;

    Column[] _columns = [];
    int[] _order = [];
    int _ids;
    HeaderDragMode _mode;
    int _moving = -1;
    int _drop = -1;
    int _resizing = -1;
    float _resizeFrom;
    float _resizeBefore;

    enum HeaderDragMode : byte
    {
        None,
        Move,
        Pan,
    }

    internal Handler<DragEvent> HeaderDrag =>
        Handler<DragEvent>.Of(this, static (l, ref e) => l.DragHeader(ref e));

    internal Handler<WheelEvent> HeaderWheel =>
        Handler<WheelEvent>.Of(this, static (l, ref e) => l.Wheel(ref e));

    internal void Bind(
        State<int> version,
        State<ReorderLine> drop,
        ScrollHandle rows,
        ScrollHandle sideways,
        NodeRef headerRow,
        Callback<UiKey> onSort,
        bool reorderable,
        bool resizable,
        bool scrollsSideways
    )
    {
        ref var d = ref Data;
        d.Version = version;
        d.Drop = drop;
        d.Rows = rows;
        d.Sideways = sideways;
        d.HeaderRow = headerRow;
        d.OnSort = onSort;
        d.Reorderable = reorderable;
        d.Resizable = resizable;
        d.ScrollsSideways = scrollsSideways;
    }

    /// <summary>The column shown at <paramref name="shown"/>.</summary>
    internal int ColumnAt(int shown) => (uint)shown < (uint)Data.Count ? _order[shown] : shown;

    internal int IdOf(int column) => (uint)column < (uint)Data.Count ? _columns[column].Id : column;

    internal static CellSize SizeOf(TableLayout? layout, int column, float? width, bool fill)
    {
        if (layout is not null && (uint)column < (uint)layout.Data.Count)
        {
            var dragged = layout._columns[column].Dragged;
            if (!float.IsNaN(dragged))
                return new CellSize(dragged, default, default, 0f, false);
        }
        if (width is { } own)
            return fill
                ? new CellSize(default, default, own, 1f, false)
                : new CellSize(own, default, default, 0f, false);
        var measured =
            layout is not null && (uint)column < (uint)layout.Data.Count
                ? layout._columns[column].Measured
                : 0f;
        return fill
            ? new CellSize(default, default, measured, 1f, true)
            : new CellSize(default, measured, default, 0f, true);
    }

    internal void Sync<TItem>(TableColumn<TItem>[] columns)
    {
        ref var d = ref Data;
        if (ReferenceEquals(columns, d.Columns))
            return;
        var before = d.Columns as TableColumn<TItem>[] ?? [];
        d.Columns = columns;
        var count = columns.Length;
        var kept = _columns;
        var synced = count == 0 ? [] : SharedArrays<Column>.Rent(count);
        var moved = count != d.Count;
        for (var i = 0; i < count; i++)
        {
            var was = PlaceOf(columns[i], i, before, kept, synced);
            moved |= was != i;
            synced[i] = was >= 0 ? kept[was] : new Column { Id = ++_ids, Dragged = float.NaN };
        }
        _columns = synced;
        SharedArrays<Column>.Return(kept);
        if (!moved)
            return;
        EndHeaderDrag();
        _resizing = -1;
        if (count == d.Count)
            return;
        d.Count = count;
        Renew(ref _order, count);
        for (var i = 0; i < count; i++)
            _order[i] = i;
    }

    static int PlaceOf<TItem>(
        TableColumn<TItem> column,
        int at,
        TableColumn<TItem>[] before,
        Column[] kept,
        Column[] synced
    )
    {
        if (at < before.Length && Same(column, before[at]) && !Taken(kept[at].Id, synced, at))
            return at;
        for (var i = 0; i < before.Length; i++)
        {
            if (Same(column, before[i]) && !Taken(kept[i].Id, synced, at))
                return i;
        }
        return -1;
    }

    static bool Taken(int id, Column[] synced, int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (synced[i].Id == id)
                return true;
        }
        return false;
    }

    static bool Same<TItem>(TableColumn<TItem> column, TableColumn<TItem> was)
    {
        if (ReferenceEquals(column, was))
            return true;
        if (column.Width != was.Width || column.Fill != was.Fill)
            return false;
        if (column.SortKey.IsKeyed || was.SortKey.IsKeyed)
            return column.SortKey == was.SortKey;
        return (!column.Header.IsNull && column.Header == was.Header)
            || (column.Text == was.Text && column.Cell == was.Cell);
    }

    static void Renew<T>(ref T[] array, int count)
    {
        SharedArrays<T>.Return(array);
        array = count == 0 ? [] : SharedArrays<T>.Rent(count);
    }

    internal void Register(int column, NodeRef header)
    {
        if ((uint)column < (uint)Data.Count)
            _columns[column].Header = header;
    }

    internal void Grow(int column, float width)
    {
        if ((uint)column >= (uint)Data.Count || !(width > _columns[column].Measured))
            return;
        _columns[column].Measured = width;
        Bump();
    }

    void Bump()
    {
        var version = Data.Version;
        version.Value = version.Peek + 1;
    }

    internal void Resize(int column, ref DragEvent e)
    {
        switch (e.Phase)
        {
            case DragPhase.Start:
                if (
                    !Data.Resizable
                    || (uint)column >= (uint)Data.Count
                    || _columns[column].Header.IsNone
                )
                {
                    e.PreventDefault();
                    return;
                }
                _resizing = column;
                _resizeFrom = _columns[column].Header.Size.Width;
                _resizeBefore = _columns[column].Dragged;
                break;
            case DragPhase.Move when _resizing == column:
                ref var dragged = ref _columns[column].Dragged;
                var width = MathF.Max(MathF.Min(_resizeFrom, Narrowest), _resizeFrom + e.Offset.X);
                if (width == dragged)
                    return;
                dragged = width;
                Bump();
                break;
            case DragPhase.End:
                _resizing = -1;
                break;
            case DragPhase.Cancel when _resizing == column:
                _resizing = -1;
                _columns[column].Dragged = _resizeBefore;
                Bump();
                break;
        }
    }

    void DragHeader(ref DragEvent e)
    {
        switch (e.Phase)
        {
            case DragPhase.Start:
                StartHeaderDrag(ref e);
                break;
            case DragPhase.Move when _mode == HeaderDragMode.Pan:
                Data.Rows.ScrollBy(new Vector2(0f, -e.Delta.Y));
                break;
            case DragPhase.Move when _mode == HeaderDragMode.Move:
                Aim(e.Position.X);
                break;
            case DragPhase.End:
                if (_mode == HeaderDragMode.Move)
                    Place();
                EndHeaderDrag();
                break;
            case DragPhase.Cancel:
                EndHeaderDrag();
                break;
        }
    }

    void StartHeaderDrag(ref DragEvent e)
    {
        ref readonly var d = ref Data;
        var offset = e.Offset;
        var vertical = MathF.Abs(offset.Y) > MathF.Abs(offset.X);
        if (e.Pointer.Kind != PointerKind.Mouse)
        {
            if (vertical)
            {
                _mode = HeaderDragMode.Pan;
                return;
            }
            if (d.ScrollsSideways && d.Sideways.CanScroll(new Vector2(-offset.X, 0f)))
            {
                e.PreventDefault();
                return;
            }
        }
        var shown = vertical || !d.Reorderable ? -1 : ShownAt(e.Position.X - offset.X);
        if (shown < 0)
        {
            e.PreventDefault();
            return;
        }
        _mode = HeaderDragMode.Move;
        _moving = shown;
        Aim(e.Position.X);
    }

    void EndHeaderDrag()
    {
        _mode = HeaderDragMode.None;
        _moving = -1;
        _drop = -1;
        Data.Drop.Value = default;
    }

    int ShownAt(float x)
    {
        for (var shown = 0; shown < Data.Count; shown++)
        {
            var bounds = HeaderBounds(shown);
            if (x >= bounds.X && x < bounds.Right)
                return shown;
        }
        return -1;
    }

    Rect HeaderBounds(int shown)
    {
        var header = _columns[_order[shown]].Header;
        if (header.IsNone)
            return default;
        var bounds = header.Bounds;
        return new Rect(bounds.X - Data.HeaderRow.Bounds.X, 0f, bounds.Width, bounds.Height);
    }

    void Aim(float x)
    {
        var count = Data.Count;
        var drop = count;
        var edge = count > 0 ? HeaderBounds(count - 1).Right : 0f;
        for (var shown = 0; shown < count; shown++)
        {
            var bounds = HeaderBounds(shown);
            if (x < bounds.X + bounds.Width / 2f)
            {
                drop = shown;
                edge = bounds.X;
                break;
            }
        }
        _drop = drop;
        Data.Drop.Value = new ReorderLine(
            true,
            edge,
            0f,
            Data.HeaderRow.Bounds.Height,
            Upright: true
        );
    }

    void Place()
    {
        var from = _moving;
        var to = _drop > from ? _drop - 1 : _drop;
        if (from < 0 || to < 0 || to == from)
            return;
        var column = _order[from];
        if (to > from)
            Array.Copy(_order, from + 1, _order, from, to - from);
        else
            Array.Copy(_order, to, _order, to + 1, from - to);
        _order[to] = column;
        Bump();
    }

    void Wheel(ref WheelEvent e)
    {
        ref readonly var d = ref Data;
        var dy = -e.Notches.Y * Notch;
        var dx = e.Notches.X * Notch;
        var down = d.Rows.CanScroll(new Vector2(0f, dy));
        var across = d.ScrollsSideways && d.Sideways.CanScroll(new Vector2(dx, 0f));
        if (!down && !across)
            return;
        if (down)
            d.Rows.ScrollBy(new Vector2(0f, dy), animate: true);
        if (across)
            d.Sideways.ScrollBy(new Vector2(dx, 0f), animate: true);
        e.StopPropagation();
        e.PreventDefault();
    }

    internal override void LetGo()
    {
        Renew(ref _order, 0);
        Renew(ref _columns, 0);
        _mode = HeaderDragMode.None;
        _moving = -1;
        _drop = -1;
        _resizing = -1;
    }

    struct Column
    {
        public int Id;
        public float Measured;
        public float Dragged;
        public NodeRef Header;
    }

    internal struct Values
    {
        public State<int> Version;
        public State<ReorderLine> Drop;
        public ScrollHandle Rows;
        public ScrollHandle Sideways;
        public NodeRef HeaderRow;
        public Callback<UiKey> OnSort;
        public bool Reorderable;
        public bool Resizable;
        public bool ScrollsSideways;
        public object? Columns;
        public int Count;
    }
}
