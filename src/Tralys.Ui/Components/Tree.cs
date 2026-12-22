using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct TreeProps<TRow>
    where TRow : TreeRow
{
    /// <summary>The rows the tree shows: a <see cref="TreeRows{T}"/> flattens each row's children beneath it while it
    /// is expanded, filtered and sorted as it says.</summary>
    public TreeRows<TRow>? Items { get; init; }

    public KeyOf<TRow> ItemKey { get; init; }

    /// <summary>The text a row shows when <see cref="Item"/> is unset, and that typing a row's first letters finds it
    /// by; a row it throws for has none.</summary>
    public Query<TRow, TextValue> ItemText { get; init; }

    /// <summary>Renders a row, as a <c>ui.TreeItem</c> that takes its depth, children and expansion from the tree;
    /// a <c>ui.TreeItem</c> of <see cref="ItemText"/> by default.</summary>
    public Slot<TRow> Item { get; init; }

    /// <summary>Whether a row is disabled: it greys out, and the keys and typing pass over it. A row it throws for is
    /// disabled.</summary>
    public Query<TRow, bool> ItemDisabled { get; init; }

    /// <summary>The selected row's key; one naming no row selects none.</summary>
    public UiKey Value { get; init; }

    public Callback<UiKey> OnValueChange { get; init; }

    /// <summary>A click or tap on a row, or Enter or Space on the focused one, the selected row too: its key. The arrows
    /// and typeahead, which only move the selection, report nothing here.</summary>
    public Callback<UiKey> OnItemInvoke { get; init; }

    /// <summary><see cref="Tralys.Ui.SelectionMode.None"/> turns selection off; a tree selects one row at a time
    /// otherwise.</summary>
    public SelectionMode? SelectionMode { get; init; }

    /// <summary>A row the tree would open or shut: it shows so once the app has set the row's
    /// <see cref="TreeRow.IsExpanded"/>.</summary>
    public Callback<TreeExpandedChange<TRow>> OnExpandedChange { get; init; }

    /// <summary>Sizes every row; <see cref="ComponentSize.Md"/> by default.</summary>
    public ComponentSize? Size { get; init; }

    /// <summary>Scrolls the rows, as to bring a row the app selected into view; one of the tree's own by
    /// default.</summary>
    public ScrollHandle Scroll { get; init; }

    /// <summary>When the bar down the tree's right edge shows; while it does, the rows stop short of it.</summary>
    public ScrollbarVisibility VerticalScrollbar { get; init; }

    /// <summary>When the bar along the tree's bottom edge shows, while rows wider than the tree scroll sideways; while it
    /// does, the rows stop short of it.</summary>
    public ScrollbarVisibility HorizontalScrollbar { get; init; }

    public Length Width { get; init; }

    public Length Height { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>A row a tree would open (<see cref="Expanded"/>) or shut.</summary>
public readonly record struct TreeExpandedChange<TRow>(TRow Row, bool Expanded);

public readonly record struct TreeItemProps
{
    public TextValue Text { get; init; }

    /// <summary>What the row shows when it has no <see cref="Text"/>.</summary>
    public Slot Content { get; init; }

    /// <summary>How many levels the row sits below the top, each indenting it four spacing units; a tree's row takes
    /// its own.</summary>
    public int? Depth { get; init; }

    /// <summary>Whether the row shows the arrow that opens it; a tree's row takes its own.</summary>
    public bool? HasChildren { get; init; }

    /// <summary>Whether the row shows open; a tree's row takes its own.</summary>
    public bool? Expanded { get; init; }

    /// <summary>A press on the arrow or a double press, outside a tree; a tree reports its own.</summary>
    public Callback<bool> OnExpandedChange { get; init; }

    /// <summary>Sizes the row outside a tree; <see cref="ComponentSize.Md"/> by default.</summary>
    public ComponentSize? Size { get; init; }

    public bool Disabled { get; init; }
}

internal readonly record struct TreeContext(TreeModel? Model, ComponentSize Size);

internal readonly record struct TreeRowContext(TreeRow? Row, UiKey Key, bool Disabled);

/// <summary>A <see cref="Tree{TRow}"/>'s parts and context keys.</summary>
public static partial class Tree
{
    internal static readonly ContextKey<TreeContext> Context = new(
        "Tree",
        new TreeContext(null, ComponentSize.Md)
    );

    internal static readonly ContextKey<TreeRowContext> RowContext = new("TreeRow", default);

    /// <summary>A row of a tree: indented by its depth, then the arrow that opens it while it has children, then its
    /// text. It lights under the pointer, fills with the selected-row look while selected, and outlines itself while
    /// it has the focus but isn't selected. A double press, or a press on its arrow, opens or shuts it; the arrow's
    /// press selects nothing. Outside a tree, as a row of a flat list of tree rows, it takes its depth, children and
    /// expansion from its props.</summary>
    public sealed class Item : Component<TreeItemProps>
    {
        protected override void Render(Ui ui, in TreeItemProps p)
        {
            var tree = ui.Use(Context);
            var at = ui.Use(RowContext);
            var t = ui.Theme;
            var m = t.Metrics(p.Size ?? tree.Size);
            var row = at.Row;
            var depth = row?.Depth ?? p.Depth ?? 0;
            var hasChildren = row?.HasChildren ?? p.HasChildren ?? false;
            var expanded = row?.IsExpanded ?? p.Expanded ?? false;
            var entry = ui.Model<TreeItemEntry>();
            var node = ui.Ref();
            entry.Bind(tree.Model, row, at.Key, ui.Self(p), node);
            ui.Effect(entry, at.Key, static (e, _, _) => e.Shown());
            var disabled = ui.IsDisabled || at.Disabled;
            var selected = ui.IsSelected;
            var radius = t.Radius(RadiusToken.Md);
            var paint = RowPaint.Of(
                t,
                selected,
                filled: true,
                pressed: false,
                lit: ui.IsHovered && !disabled,
                disabled: disabled
            );
            using (
                ui.Box(
                    align: Align.Center,
                    minHeight: m.Height,
                    padding: m.Padding,
                    radius: radius,
                    background: paint.Fill,
                    color: paint.Text,
                    fontSize: m.FontSize,
                    fontWeight: t.Weight(WeightToken.Interface),
                    disabled: at.Disabled,
                    cursor: disabled ? null : Cursors.Hand,
                    onClick: entry.Invoke,
                    onDoubleClick: entry.Flip,
                    pressKeys: PressKeys.Space,
                    onKeyDown: entry.KeyDown,
                    onFocusChange: entry.FocusChange,
                    nodeRef: node
                )
            )
            {
                using (ui.Box(width: depth * 4f * t.Spacing, shrink: 0f)) { }
                ui.TreeDisclosure(
                    expanded: expanded,
                    onToggle: entry.Flip,
                    onPress: entry.ArrowPress,
                    shrink: 0f,
                    hidden: !hasChildren
                );
                using (ui.Box(align: Align.Center, margin: new Thickness(4f, 0f, 0f, 0f)))
                {
                    if (!p.Text.IsNull)
                        ui.Text(p.Text);
                    else
                        p.Content.Render(ui);
                }
                if (ui.IsFocused && !selected)
                    using (
                        ui.Box(
                            border: new Border(1f, t.Color(ColorToken.BorderFocus)),
                            radius: radius,
                            pointerEvents: PointerEvents.None,
                            position: Position.Absolute,
                            left: 0f,
                            top: 0f,
                            right: 0f,
                            bottom: 0f
                        )
                    ) { }
            }
        }
    }
}

/// <summary>A tree of rows that open beneath one another, controlled by <see cref="TreeProps{TRow}.Value"/>, the
/// selected row's key, which it reports through <see cref="TreeProps{TRow}.OnValueChange"/>, and by each row's
/// <see cref="TreeRow.IsExpanded"/>, which it reports through <see cref="TreeProps{TRow}.OnExpandedChange"/>. Its rows
/// are a <c>VirtualList</c> of <see cref="TreeProps{TRow}.Items"/>, so a tree of thousands draws only what shows.</summary>
/// <remarks>It is one Tab stop, landing on the selected row, and a row Tab lands on is selected. A press selects a row,
/// a touch or pen on its tap; Up and Down move to the row above or below that can take the focus, without wrapping,
/// and Home and End to the first and last, each selecting the row it reaches. Right opens a shut row, and on an open
/// one moves to its first child; Left shuts an open row, and on a shut one moves to its parent; numpad + and - open and
/// shut a row, and * opens it and every row below it. It scrolls both ways when its rows run past it, with a bar down its
/// right edge while they run past its foot.</remarks>
public sealed partial class Tree<TRow> : Component<TreeProps<TRow>>
    where TRow : TreeRow
{
    /// <summary>A <see cref="TreeProps{TRow}.OnExpandedChange"/> that opens or shuts the row as the tree asks, setting
    /// its <see cref="TreeRow.IsExpanded"/>, for rows whose expansion nothing else decides.</summary>
    public static readonly Callback<TreeExpandedChange<TRow>> ApplyExpanded = Callback<
        TreeExpandedChange<TRow>
    >.Of(static change => change.Row.IsExpanded = change.Expanded);

    protected override void Render(Ui ui, in TreeProps<TRow> p)
    {
        var items = p.Items ?? throw Missing(nameof(p.Items));
        var itemKey = p.ItemKey.IsEmpty ? throw Missing(nameof(p.ItemKey)) : p.ItemKey;
        var t = ui.Theme;
        var size = p.Size ?? ComponentSize.Md;
        var model = ui.Model<TreeModel<TRow>>();
        var scroll = p.Scroll.IsNone ? ui.ScrollHandle() : p.Scroll;
        var selects = p.SelectionMode != SelectionMode.None;
        var entered = ui.State<UiKey>(default);
        model.Bind(ui.Self(p), scroll, selects, entered);
        ui.Effect(model, entered.Value, static (m, key, _) => m.Land(key));
        ui.Provide(Tree.Context, new TreeContext(model, size));
        ui.Provide(
            TreeModel<TRow>.Rows,
            new TreeRowsContext<TRow>(p.Item, p.ItemText, itemKey, p.ItemDisabled)
        );
        var sideways = ui.ScrollHandle();
        var bars = ListBars.Of(scroll, p.VerticalScrollbar, sideways, p.HorizontalScrollbar);
        using (
            ui.Box(
                direction: Direction.Column,
                width: p.Width,
                height: p.Height,
                color: ui.IsDisabled ? t.Color(ColorToken.FgDisabled) : default(Paint),
                onKeyDown: ListEnds.UpDown
            )
        )
        {
            using (
                ui.Box(
                    grow: 1f,
                    basis: 0f,
                    overflow: Overflow.ScrollX,
                    scroll: sideways,
                    gutter: ListBarParts.SidewaysGutterFor(p.HorizontalScrollbar),
                    panning: Panning.HorizontalOnly
                )
            )
                ui.VirtualList(
                    items: items,
                    itemKey: itemKey,
                    item: model.Row,
                    rowHeight: t.Metrics(size).Height,
                    gutter: ListBarParts.GutterFor(p.VerticalScrollbar),
                    scroll: scroll,
                    selectionMode: selects ? SelectionMode.Single : SelectionMode.None,
                    selection: model.Selection.Of(selects ? p.Value : default),
                    onSelectionChange: model.Picked,
                    typeahead: p.ItemText,
                    itemDisabled: p.ItemDisabled,
                    tabIndex: -1,
                    minWidth: Length.Full
                );
            ui.ListBar(scroll: scroll, visibility: p.VerticalScrollbar, bottom: bars.Under);
            ui.SidewaysListBar(
                scroll: sideways,
                visibility: p.HorizontalScrollbar,
                right: bars.Beside
            );
        }
    }

    static ArgumentException Missing(string prop) => new($"A tree needs its {prop}.", prop);
}

internal readonly record struct TreeDisclosureProps
{
    public bool Expanded { get; init; }

    public Callback OnToggle { get; init; }

    public Handler<PointerEvent> OnPress { get; init; }
}

internal sealed class TreeDisclosure : Component<TreeDisclosureProps>
{
    protected override void Render(Ui ui, in TreeDisclosureProps p)
    {
        var t = ui.Theme;
        var turn = ui.Animate(
            p.Expanded ? 1f : 0f,
            t.Motion(DurationToken.Disclosure, EasingToken.Settle)
        );
        var color = t.Color(
            ui.IsDisabled ? ColorToken.IconDisabled
            : ui.IsHovered ? ColorToken.IconHover
            : ColorToken.Icon
        );
        using (
            ui.Box(
                align: Align.Center,
                justify: Justify.Center,
                width: 16f,
                focusable: false,
                cursor: Cursors.Hand,
                onClick: p.OnToggle,
                onPointerDown: p.OnPress
            )
        )
        using (ui.Box(transform: Transform.Rotate(turn * 90f)))
            ui.Icon(glyph: IconGlyph.Of(IconRole.ChevronRight), size: 14f, color: color);
    }
}

internal readonly record struct TreeRowsContext<TRow>(
    Slot<TRow> Item,
    Query<TRow, TextValue> ItemText,
    KeyOf<TRow> ItemKey,
    Query<TRow, bool> ItemDisabled
);

[FramePath]
internal abstract class TreeModel : UiModel<TreeModel.Values>
{
    SharedList<(UiKey Key, Held<TreeItemEntry> Entry)> _shown;
    internal readonly ShownKey Selection = new();

    internal abstract int Count { get; }

    internal abstract TreeRow At(int index);

    internal abstract int IndexOf(TreeRow row);

    internal abstract int IndexOf(UiKey key);

    internal abstract UiKey KeyOf(TreeRow row);

    internal abstract bool Disables(TreeRow row);

    internal abstract UiKey Value { get; }

    internal abstract void ReportValue(UiKey key);

    internal abstract void ReportExpanded(TreeRow row, bool expanded);

    internal abstract bool Invokes { get; }

    internal abstract void ReportInvoke(UiKey key);

    protected abstract void Unbound();

    internal void Show(TreeItemEntry entry)
    {
        if (!entry.Key.IsKeyed)
            return;
        var at = ShownAt(entry.Key);
        if (at >= 0)
            _shown[at].Entry = new Held<TreeItemEntry>(entry);
        else
            _shown.Add((entry.Key, new Held<TreeItemEntry>(entry)));
    }

    internal void Forget(TreeItemEntry entry)
    {
        if (!entry.Key.IsKeyed)
            return;
        var at = ShownAt(entry.Key);
        if (at >= 0 && _shown[at].Entry.Is(entry))
            _shown.RemoveAt(at);
    }

    int ShownAt(UiKey key)
    {
        for (var i = 0; i < _shown.Count; i++)
        {
            if (_shown[i].Key == key)
                return i;
        }
        return -1;
    }

    TreeItemEntry? Shown(UiKey key) =>
        ShownAt(key) is >= 0 and var at ? _shown[at].Entry.Item : null;

    internal void Select(UiKey key)
    {
        if (Data.Selects && key.IsKeyed && key != Value)
            ReportValue(key);
    }

    // Tab can only land on a built row, so the selected one is brought into view to take the focus.
    internal void Entered(UiKey key)
    {
        if (Data.Selects && key != Value && IndexOf(Value) is >= 0 and var at && Reachable(At(at)))
            Data.Entered.Value = Value;
        else
            Select(key);
    }

    // Runs once the row Tab landed on was revealed, which would scroll back from the selected one.
    internal void Land(UiKey key)
    {
        if (!key.IsKeyed)
            return;
        Data.Entered.Value = default;
        MoveTo(IndexOf(key));
    }

    internal void Shown(TreeItemEntry entry)
    {
        ref var d = ref Data;
        if (!d.PendingFocus.IsKeyed || entry.Key != d.PendingFocus)
            return;
        d.PendingFocus = default;
        entry.Ref.Focus(visible: true);
    }

    internal void Pressed(TreeItemEntry entry, ref KeyEvent e)
    {
        if (
            (e.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Gui)) != 0
            || entry.Row is not { } row
        )
            return;
        switch (e.Key)
        {
            case Key.Enter when Invokes && entry.Key.IsKeyed:
                ReportInvoke(entry.Key);
                break;
            case Key.Right or Key.Add when row.HasChildren && !row.IsExpanded:
                ReportExpanded(row, true);
                break;
            case Key.Right when row.HasChildren:
                MoveTo(FirstChild(row));
                break;
            case Key.Left or Key.Subtract when row.HasChildren && row.IsExpanded:
                ReportExpanded(row, false);
                break;
            case Key.Left:
                MoveTo(Parent(row));
                break;
            case Key.Multiply:
                OpenBelow(row);
                break;
            default:
                return;
        }
        e.Take();
    }

    internal void Invoke(TreeItemEntry entry)
    {
        if (entry.Key.IsKeyed)
            ReportInvoke(entry.Key);
    }

    internal void Toggle(TreeItemEntry entry)
    {
        if (entry.Row is { HasChildren: true } row)
            ReportExpanded(row, !row.IsExpanded);
    }

    void OpenBelow(TreeRow row)
    {
        if (row.HasChildren && !row.IsExpanded)
            ReportExpanded(row, true);
        var depth = row.Depth;
        for (var i = IndexOf(row) + 1; i > 0 && i < Count; i++)
        {
            var below = At(i);
            if (below.Depth <= depth)
                break;
            if (below.HasChildren && !below.IsExpanded)
                ReportExpanded(below, true);
        }
    }

    int FirstChild(TreeRow row)
    {
        var at = IndexOf(row);
        if (at < 0)
            return -1;
        var depth = row.Depth;
        for (var i = at + 1; i < Count; i++)
        {
            var below = At(i);
            if (below.Depth <= depth)
                break;
            if (below.Depth == depth + 1 && Reachable(below))
                return i;
        }
        return -1;
    }

    int Parent(TreeRow row)
    {
        var depth = row.Depth;
        for (var i = IndexOf(row) - 1; i >= 0 && depth > 0; i--)
        {
            var above = At(i);
            if (above.Depth >= depth)
                continue;
            if (Reachable(above))
                return i;
            depth = above.Depth;
        }
        return -1;
    }

    bool Reachable(TreeRow row) =>
        !Disables(row)
        && (
            Shown(KeyOf(row))?.Ref.Node is not { } node || (node.States & InputStates.Disabled) == 0
        );

    void MoveTo(int index)
    {
        if (index < 0)
            return;
        var key = KeyOf(At(index));
        Select(key);
        Data.Scroll.ScrollToIndex(index);
        if (Shown(key)?.Ref is { Node.IsMounted: true } shown)
            shown.Focus(visible: true);
        else
            Data.PendingFocus = key;
    }

    internal sealed override void LetGo()
    {
        _shown.Release();
        Unbound();
    }

    internal struct Values
    {
        public ScrollHandle Scroll;
        public bool Selects;
        public State<UiKey> Entered;
        public UiKey PendingFocus;
    }
}

[FramePath]
internal sealed class TreeModel<TRow> : TreeModel
    where TRow : TreeRow
{
    internal static readonly ContextKey<TreeRowsContext<TRow>> Rows = new("Tree.Rows", default);

    Host<TreeProps<TRow>> _host;

    internal Slot<TRow> Row =>
        Slot<TRow>.Of(this, static (ui, m, row, index) => m.RenderRow(ui, row, index));

    internal Callback<SelectionChange> Picked =>
        Callback<SelectionChange>.Of(
            this,
            static (m, change) =>
            {
                if (ListPicks.Picks(change, m.Value))
                    m.Select(change.Key);
            }
        );

    ref readonly TreeProps<TRow> Props => ref _host.Props;

    internal void Bind(
        Host<TreeProps<TRow>> host,
        ScrollHandle scroll,
        bool selects,
        State<UiKey> entered
    )
    {
        _host = host;
        ref var d = ref Data;
        d.Scroll = scroll;
        d.Selects = selects;
        d.Entered = entered;
    }

    protected override void Unbound() => _host = default;

    internal override int Count => Props.Items?.Count ?? 0;

    internal override TreeRow At(int index) =>
        Props.Items is { } items
            ? items[index]
            : throw new ArgumentOutOfRangeException(nameof(index));

    internal override int IndexOf(TreeRow row) => Props.Items?.IndexOf(row) ?? -1;

    internal override int IndexOf(UiKey key) =>
        Props.Items is { } items ? items.IndexOfKey(key, Props.ItemKey) : -1;

    internal override UiKey KeyOf(TreeRow row) =>
        Props.ItemKey is { IsEmpty: false } itemKey
            ? itemKey.Read((TRow)row)
            : throw new InvalidOperationException(
                "A tree keys its rows only while it has its ItemKey."
            );

    internal override bool Disables(TreeRow row) => Props.ItemDisabled.Disables((TRow)row);

    internal override UiKey Value => Props.Value;

    internal override void ReportValue(UiKey key) => Props.OnValueChange.Invoke(key);

    internal override void ReportExpanded(TreeRow row, bool expanded) =>
        Props.OnExpandedChange.Invoke(new TreeExpandedChange<TRow>((TRow)row, expanded));

    internal override bool Invokes => !Props.OnItemInvoke.IsEmpty;

    internal override void ReportInvoke(UiKey key) => Props.OnItemInvoke.Invoke(key);

    void RenderRow(
        Ui ui,
        TRow row,
        int index,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        var rows = ui.Use(Rows);
        if (rows.ItemKey.IsEmpty)
            return;
        ui.Provide(
            Tree.RowContext,
            new TreeRowContext(row, rows.ItemKey.Read(row), rows.ItemDisabled.Disables(row))
        );
        if (!rows.Item.IsEmpty)
            rows.Item.Render(ui, row, index);
        else
            ui.TreeItem(text: rows.ItemText.Ask(row, default), file: file, line: line);
    }
}

[FramePath]
internal sealed class TreeItemEntry : UiModel<TreeItemEntry.Values>
{
    internal Handler<KeyEvent> KeyDown =>
        Handler<KeyEvent>.Of(this, static (t, ref e) => t.Data.Model?.Pressed(t, ref e));

    internal Callback<FocusChange> FocusChange =>
        Callback<FocusChange>.Of(
            this,
            static (t, change) =>
            {
                if (change.Focused && change.Cause == FocusCause.Tab)
                    t.Data.Model?.Entered(t.Data.Key);
            }
        );

    internal Callback Flip => Callback.Of(this, static t => t.Flipped());

    internal Callback Invoke => Callback.Of(this, static t => t.Data.Model?.Invoke(t));

    internal Handler<PointerEvent> ArrowPress =>
        Handler<PointerEvent>.Of(this, static (t, ref e) => t.ArrowPressed(ref e));

    internal TreeRow? Row => Data.Row;

    internal UiKey Key => Data.Key;

    internal NodeRef Ref => Data.Ref;

    internal void Bind(
        TreeModel? model,
        TreeRow? row,
        UiKey key,
        Host<TreeItemProps> host,
        NodeRef node
    )
    {
        ref var d = ref Data;
        d.Host = host;
        d.Ref = node;
        d.Row = row;
        if (ReferenceEquals(model, d.Model) && key == d.Key)
            return;
        d.Model?.Forget(this);
        d.Model = model;
        d.Key = key;
        model?.Show(this);
    }

    internal void Shown() => Data.Model?.Shown(this);

    internal override void LetGo() => Data.Model?.Forget(this);

    void Flipped()
    {
        ref readonly var d = ref Data;
        if (d.Model is not null)
        {
            d.Model.Toggle(this);
            return;
        }
        ref readonly var p = ref d.Host.Props;
        if (p.HasChildren == true)
            p.OnExpandedChange.Invoke(!(p.Expanded ?? false));
    }

    void ArrowPressed(ref PointerEvent e)
    {
        if (e.Pointer.Kind == PointerKind.Mouse && e.Button != MouseButton.Left)
            return;
        e.StopPropagation();
        Data.Ref.Focus();
    }

    internal struct Values
    {
        public TreeModel? Model;
        public TreeRow? Row;
        public UiKey Key;
        public Host<TreeItemProps> Host;
        public NodeRef Ref;
    }
}
