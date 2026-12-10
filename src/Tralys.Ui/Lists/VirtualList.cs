using System.Numerics;

namespace Tralys.Ui;

/// <summary>An item's identity in a list: its row keeps its host, state and focus while the key stays.</summary>
[FramePath]
public delegate UiKey KeyOf<in TItem>(TItem item);

/// <summary>The text an item is found by, as typeahead does.</summary>
[FramePath]
public delegate TextValue TextOf<in TItem>(TItem item);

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

    /// <summary>The keys from the anchor to the key.</summary>
    Range,

    /// <summary>Every key.</summary>
    All,

    /// <summary>No key.</summary>
    Clear,
}

/// <summary>A selection a list asks for; the list never writes its selection.</summary>
public readonly record struct SelectionChange(SelectionAction Action, UiKey Key, UiKey Anchor);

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
    /// With more than one of <c>columns</c>, or a <c>columnWidth</c>, it is a grid: each column is
    /// <c>columnWidth</c> across, what is left staying at the end, or an even share of the width, and it takes the
    /// whole of any bounded width it is offered. Across a horizontal list a column is a band of the height.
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
        TextOf<TItem>? typeahead = null,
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
        ArgumentNullException.ThrowIfNull(itemKey);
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
                Columns = Math.Max(1, columns),
                ColumnWidth = columnWidth,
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
    public bool Horizontal;
    public bool RealizeAll;
    public float? CacheLength;
    public SelectionMode SelectionMode;
    public ISelection? Selection;
    public Callback<SelectionChange> OnSelectionChange;
    public Callback<UiKey> OnAction;
    public TextOf<TItem>? Typeahead;
    public Query<TItem, bool> ItemDisabled;
    public Slot Empty;
}

internal sealed class VirtualListRow;
