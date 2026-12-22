using System.Numerics;

namespace Tralys.Ui;

public enum SelectionMode : byte
{
    None,
    Single,
    Multiple,
}

public enum SelectionAction : byte
{
    /// <summary>The key alone.</summary>
    Replace,

    /// <summary>The key in or out.</summary>
    Toggle,

    /// <summary>The enabled items' keys from the anchor to the key.</summary>
    Range,

    /// <summary>Every enabled item's key.</summary>
    All,

    /// <summary>No key.</summary>
    Clear,
}

/// <summary>A selection a list asks for; the list never writes its selection. A range, or every key, leaves out the
/// items the list holds disabled, as <c>SelectionSet.Apply</c> does.</summary>
public readonly record struct SelectionChange(SelectionAction Action, UiKey Key, UiKey Anchor)
{
    internal object? Enabled { get; init; }

    public bool Equals(SelectionChange other) =>
        Action == other.Action && Key == other.Key && Anchor == other.Anchor;

    public override int GetHashCode() => HashCode.Combine(Action, Key, Anchor);
}

internal interface IEnabledItems<in TItem>
{
    [FramePath]
    bool Enabled(TItem item);
}

/// <summary>The keys a list shows selected.</summary>
public interface ISelection
{
    [UserCode]
    bool Contains(UiKey key);

    /// <summary>Changes whenever the keys do; reading it is tracked.</summary>
    [Trusted]
    int Version { get; }
}

[FramePath]
internal static class ItemQueries
{
    public static bool Disables<TItem>(this Query<TItem, bool> itemDisabled, TItem item) =>
        !itemDisabled.IsEmpty && itemDisabled.Ask(item, true);
}

[FramePath]
internal static class Selections
{
    public static bool Holds(ISelection selection, UiKey key) =>
        UserCode.Run(selection, key, static (keys, k) => keys.Contains(k), false);
}

/// <summary>The list primitive.</summary>
[FramePath]
public static partial class ListPrimitives
{
    /// <summary>A scrolling list that renders only the rows in view and within <c>cacheLength</c> of it, each from
    /// <c>item</c> during layout, keyed by <c>itemKey</c>. Its offset is <c>scroll</c>'s, or its own.
    /// With more than one of <c>columns</c>, or a <c>columnWidth</c>, it is a grid of <c>columns</c> columns, or with
    /// none given, of as many <c>columnWidth</c> wide as its width holds, counted as it is laid out. Each column is
    /// <c>columnWidth</c> across, what is left staying at the end, or with none given, or under <c>fillWidth</c>, an
    /// even share of the width, which <c>fillWidth</c> takes in whole units; under <c>fixedRowHeight</c>, a row grows
    /// by <c>rowGrowth</c> for each unit its column widens past <c>columnWidth</c>, to a whole unit. A grid takes the
    /// whole of any bounded width it is offered. At its least a list asks for its padding, its border, and its
    /// columns of <c>columnWidth</c> and the gaps between them, one column where it counts them; to fit its content,
    /// the same, with a column given no width as wide as the widest row it has shown. Either counts the room its
    /// <c>gutter</c> keeps: always, or under an auto gutter, while its rows overflow the length it is offered, or
    /// with none offered, unless it builds every row.
    /// Across a horizontal list a column is a band of the height.
    /// The keys and typing pass over an item <c>itemDisabled</c> holds disabled, built or not, as over a built row
    /// whose root is disabled.</summary>
    [Primitive]
    static void VirtualList<TItem>(
        Ui ui,
        scoped in Placement place,
        IItemsSource<TItem> items,
        KeyOf<TItem> itemKey,
        Slot<TItem> item,
        float rowHeight = 0,
        bool fixedRowHeight = false,
        int columns = 0,
        float columnWidth = 0,
        bool fillWidth = false,
        float rowGrowth = 0,
        bool horizontal = false,
        float gap = 0,
        Thickness padding = default,
        ScrollHandle scroll = default,
        ScrollGutter gutter = default,
        bool realizeAll = false,
        float? cacheLength = null,
        SelectionMode selectionMode = default,
        ISelection? selection = null,
        Callback<SelectionChange> onSelectionChange = default,
        Callback<UiKey> onAction = default,
        Query<TItem, TextValue> typeahead = default,
        Slot empty = default,
        bool autoFocus = false,
        int tabIndex = 0,
        Length width = default,
        Length height = default,
        Length minWidth = default,
        Length minHeight = default,
        Length maxWidth = default,
        Length maxHeight = default,
        float aspectRatio = 0,
        float? opacity = null,
        Transform transform = default,
        Vector2? transformOrigin = null,
        Cursor? cursor = null,
        PointerEvents pointerEvents = default,
        NodeRef nodeRef = default,
        Query<TItem, bool> itemDisabled = default,
        UiKey key = default,
        string file = "",
        int line = 0
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        if (itemKey.IsEmpty)
            throw new ArgumentException("A list keys its items with something.", nameof(itemKey));
        var b = ui.Builder;
        if (b.Discarding)
            return;
        var node = b.Claim(NodeKind.VirtualList, null, key, file, line, out _);
        var view = b.View;
        if (node.Payload is ListPayload other and not ListPayload<TItem>)
            other.UnmountRows();
        var payload = node.PayloadAs<ListPayload<TItem>>(view, out var fresh);
        if (fresh)
            payload.Attach(view, node, b.CurrentHost, file, line);
        var changed = payload.Write(
            new ListProps<TItem>
            {
                Items = items,
                ItemKey = itemKey,
                Item = item,
                RowHeight = rowHeight,
                FixedRowHeight = fixedRowHeight,
                Columns = Math.Max(0, columns),
                ColumnWidth = MathF.Max(0f, columnWidth),
                FillWidth = fillWidth,
                RowGrowth = MathF.Max(0f, rowGrowth),
                Horizontal = horizontal,
                RealizeAll = realizeAll,
                CacheLength = cacheLength,
                SelectionMode = selectionMode,
                Selection = selection,
                OnSelectionChange = onSelectionChange,
                OnAction = onAction,
                Typeahead = typeahead,
                ItemDisabled = itemDisabled,
                Empty = empty,
            }
        );
        changed |= node.WriteScroll(
            new ScrollProps
            {
                Panning = horizontal ? Panning.HorizontalFirst : Panning.VerticalFirst,
            },
            scroll.Cell,
            scrolls: true
        );
        Primitives.Write(
            view,
            node,
            new LayoutStyle
            {
                Direction = horizontal ? Direction.Row : Direction.Column,
                RowGap = gap,
                ColumnGap = gap,
                Padding = padding,
                Overflow = horizontal ? Overflow.ScrollX : Overflow.ScrollY,
                Gutter = gutter,
                Width = width,
                Height = height,
                MinWidth = minWidth,
                MinHeight = minHeight,
                MaxWidth = maxWidth,
                MaxHeight = maxHeight,
                AspectRatio = aspectRatio,
            },
            new VisualStyle
            {
                Opacity = opacity,
                Transform = transform,
                TransformOrigin = transformOrigin,
            },
            new InheritStyle { PointerEvents = pointerEvents },
            payload.Interaction(cursor, autoFocus, tabIndex),
            place,
            false,
            nodeRef,
            changed
        );
    }
}

[FramePath]
internal record struct ListProps<TItem>
{
    public IItemsSource<TItem> Items;
    public KeyOf<TItem> ItemKey;
    public Slot<TItem> Item;
    public float RowHeight;
    public bool FixedRowHeight;
    public int Columns;
    public float ColumnWidth;
    public bool FillWidth;
    public float RowGrowth;
    public bool Horizontal;
    public bool RealizeAll;
    public float? CacheLength;
    public SelectionMode SelectionMode;
    public ISelection? Selection;
    public Callback<SelectionChange> OnSelectionChange;
    public Callback<UiKey> OnAction;
    public Query<TItem, TextValue> Typeahead;
    public Query<TItem, bool> ItemDisabled;
    public Slot Empty;
}

[FramePath]
internal readonly record struct ListShape(int Columns, float Cell, float Row)
{
    internal static ListShape Of(
        int columns,
        float columnWidth,
        bool fillWidth,
        float rowHeight,
        float rowGrowth,
        float inner,
        float gap
    )
    {
        var known = float.IsFinite(inner);
        var count =
            columns > 0 ? columns
            : columnWidth > 0f && known
                ? Math.Max(1, (int)MathF.Floor((MathF.Max(0f, inner) + gap) / (columnWidth + gap)))
            : 1;
        float cell;
        if (columnWidth > 0f && (!fillWidth || !known || inner <= 0f))
            cell = columnWidth;
        else if (!known)
            cell = float.NaN;
        else
        {
            var share = MathF.Max(0f, (inner - (count - 1) * gap) / count);
            cell = fillWidth ? MathF.Floor(share) : share;
        }
        var row =
            rowGrowth > 0f && columnWidth > 0f && float.IsFinite(cell)
                ? MathF.Max(1f, MathF.Round(rowHeight + (cell - columnWidth) * rowGrowth))
                : rowHeight;
        return new ListShape(count, cell, row);
    }
}

internal sealed class VirtualListRow;
