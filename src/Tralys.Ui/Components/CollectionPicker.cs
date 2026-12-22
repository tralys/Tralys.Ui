using System.Runtime.CompilerServices;
using Tralys.Ui.Fonts;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct CollectionPickerProps<TItem>
{
    public required IItemsSource<TItem> Items { get; init; }

    public required KeyOf<TItem> ItemKey { get; init; }

    /// <summary>What the field shows of the picked item, what the search matches, and what a row or tile shows while
    /// its slot is empty; an item it throws for has none.</summary>
    public required Query<TItem, TextValue> ItemText { get; init; }

    /// <summary>What a row of the <see cref="ListLayout.Rows"/> layout shows inside the row's look.</summary>
    public Slot<TItem> Item { get; init; }

    /// <summary>What a tile of the <see cref="ListLayout.Grid"/> layout shows; <see cref="Item"/> while empty.</summary>
    public Slot<TItem> Card { get; init; }

    /// <summary>The picked item's key.</summary>
    public UiKey Value { get; init; }

    public Callback<UiKey> OnValueChange { get; init; }

    /// <summary>Whether the popup shows; null leaves it to the field, starting at <see cref="DefaultOpen"/>.</summary>
    public bool? Open { get; init; }

    public bool DefaultOpen { get; init; }

    public Callback<bool> OnOpenChange { get; init; }

    /// <summary>How the popup lays the items out; null leaves it to its view-mode button, starting at
    /// <see cref="DefaultLayout"/>.</summary>
    public ListLayout? Layout { get; init; }

    /// <summary><see cref="ListLayout.Grid"/> when null.</summary>
    public ListLayout? DefaultLayout { get; init; }

    public Callback<ListLayout> OnLayoutChange { get; init; }

    /// <summary>A tile's width in the grid; 80 when 0.</summary>
    public float ItemWidth { get; init; }

    /// <summary>A tile's height in the grid; 96 when 0.</summary>
    public float ItemHeight { get; init; }

    /// <summary>Shown while nothing is picked; "Select…" when null.</summary>
    public TextValue Placeholder { get; init; }

    /// <summary>A muted label before the field's value.</summary>
    public TextValue Sublabel { get; init; }

    public FieldVariant Variant { get; init; }

    public ComponentSize? Size { get; init; }

    public Length Width { get; init; }

    /// <summary>The narrowest the popup gets, which is otherwise as wide as the field; 360 when null.</summary>
    public float? PopupMinWidth { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>A picker field over a collection: its popup holds a search box over the items, as a grid of tiles or a list
/// of rows, and a button that switches between the two. <see cref="CollectionPickerProps{TItem}.Value"/> is the picked
/// item's key, which it reports through <see cref="CollectionPickerProps{TItem}.OnValueChange"/>; the field shows that
/// item's text, else the placeholder.</summary>
/// <remarks>Opening focuses the search, which keeps the items whose text contains it, ignoring case. A click on an item
/// picks it and closes; a pressable inside an item owns its own press. Down from the search moves the focus into the
/// items, where the arrows pick each item they reach and Enter closes; Enter in the search with one item left picks it
/// and closes. Escape and a press outside close it, and closing forgets the search.</remarks>
public sealed partial class CollectionPicker<TItem> : Component<CollectionPickerProps<TItem>>
{
    protected override void Render(Ui ui, in CollectionPickerProps<TItem> p)
    {
        var items = p.Items;
        var itemKey = p.ItemKey.IsEmpty
            ? throw new ArgumentException(
                "A collection picker needs its ItemKey.",
                nameof(p.ItemKey)
            )
            : p.ItemKey;
        var itemText = p.ItemText;
        var disabled = ui.IsDisabled;
        var disclosure = ui.Model<Disclosure>();
        var open = disclosure.Bind(ui.State(p.DefaultOpen), p.Open, p.OnOpenChange) && !disabled;
        ui.Effect(disclosure, disabled, Disclosure.ShutWhenDisabled);
        var list = ui.Model<DropdownModel<TItem>>();
        list.Bind(
            ui.State(0),
            items,
            itemKey,
            itemText,
            itemDisabled: default,
            searches: true,
            focuses: true
        );
        list.Follow(open, p.Value, lights: false);
        var model = ui.Model<CollectionPickerModel<TItem>>();
        ref var d = ref model.Data;
        d.Host = ui.Self(p);
        d.Open = disclosure;
        d.List = list;
        d.OwnLayout = ui.State(p.DefaultLayout ?? ListLayout.Grid);
        d.Rows = ui.Ref();
        ui.Provide(
            DropdownModel<TItem>.Rows,
            new DropdownRow<TItem>(p.Item, p.Card, itemKey, itemText, default, default)
        );
        var size = p.Size ?? ComponentSize.Md;
        var field = ui.Ref();
        ui.PickerBox(
            open: open,
            text: model.PickedText(),
            placeholder: p.Placeholder.IsNull ? "Select…" : p.Placeholder,
            sublabel: p.Sublabel,
            hasArrow: true,
            variant: p.Variant,
            size: size,
            width: p.Width,
            onClick: disclosure.Toggle,
            field: field
        );
        if (!open)
            return;
        using (
            ui.PickerDropdown(
                field: field,
                minWidth: p.PopupMinWidth ?? 360f,
                onDismiss: disclosure.Close,
                closesOnBlur: false
            )
        )
            ui.CollectionPickerPopup<TItem>(
                model: model,
                list: list,
                count: list.Matches.Count,
                itemKey: itemKey,
                itemText: itemText,
                value: p.Value,
                onValueChange: p.OnValueChange,
                layout: p.Layout ?? d.OwnLayout.Value,
                itemWidth: p.ItemWidth > 0f ? p.ItemWidth : 80f,
                itemHeight: p.ItemHeight > 0f ? p.ItemHeight : 96f,
                size: size
            );
    }
}

internal readonly record struct CollectionPickerPopupProps<TItem>
{
    public required CollectionPickerModel<TItem> Model { get; init; }

    public required DropdownModel<TItem> List { get; init; }

    public int Count { get; init; }

    public required KeyOf<TItem> ItemKey { get; init; }

    public required Query<TItem, TextValue> ItemText { get; init; }

    public UiKey Value { get; init; }

    public Callback<UiKey> OnValueChange { get; init; }

    public ListLayout Layout { get; init; }

    public float ItemWidth { get; init; }

    public float ItemHeight { get; init; }

    public ComponentSize Size { get; init; }
}

internal sealed partial class CollectionPickerPopup<TItem>
    : Component<CollectionPickerPopupProps<TItem>>
{
    protected override void Render(Ui ui, in CollectionPickerPopupProps<TItem> p)
    {
        var model = p.Model;
        ref readonly var d = ref model.Data;
        var t = ui.Theme;
        var m = t.Metrics(p.Size);
        var grid = p.Layout == ListLayout.Grid;
        var scroll = ui.ScrollHandle();
        p.List.Scrolls(scroll);
        var height = PickerParts.ListHeight(
            scroll,
            estimate: p.Count == 0 ? 0f : PickerParts.MaxDropdownHeight,
            header: m.Height,
            least: 80f
        );
        using (ui.OverlayFrame(size: p.Size))
        {
            using (ui.Box(align: Align.Center))
            {
                ui.PickerSearch(model: p.List, size: p.Size, onKeyDown: model.SearchKey, grow: 1f);
                using (
                    ui.Box(
                        width: 1f,
                        alignSelf: AlignSelf.Stretch,
                        background: t.Color(ColorToken.Border)
                    )
                ) { }
                using (ui.Tooltip(text: grid ? "List view" : "Grid view"))
                    ui.Toggle(
                        value: grid,
                        onValueChange: model.LayoutToggled,
                        icon: IconGlyph.Of(IconRole.Grid),
                        activeIcon: IconGlyph.Of(IconRole.List),
                        size: p.Size
                    );
            }
            ui.ListBox(
                items: p.List.Matches,
                itemKey: p.ItemKey,
                itemText: p.ItemText,
                item: model.Row,
                card: model.Tile,
                value: p.Value,
                onValueChange: p.OnValueChange,
                onItemActivate: model.Activated,
                layout: p.Layout,
                itemWidth: p.ItemWidth,
                itemHeight: p.ItemHeight,
                emptyText: PickerParts.NoResults,
                scroll: scroll,
                nodeRef: d.Rows,
                size: p.Size,
                height: height
            );
        }
    }
}

internal readonly record struct CollectionPickerEntryProps<TItem>
{
    public required CollectionPickerModel<TItem> Model { get; init; }

    public required TItem Item { get; init; }

    public int Index { get; init; }

    public bool Tile { get; init; }

    public Thickness Around { get; init; }
}

/// <summary>An item's row or tile content, pressable so a click picks it while a pressable inside keeps its own
/// press.</summary>
internal sealed partial class CollectionPickerEntry<TItem>
    : Component<CollectionPickerEntryProps<TItem>>
{
    protected override void Render(Ui ui, in CollectionPickerEntryProps<TItem> p)
    {
        var entries = ui.Use(DropdownModel<TItem>.Rows);
        var slot = p.Tile && !entries.Card.IsEmpty ? entries.Card : entries.Item;
        using (
            ui.Box(
                direction: p.Tile ? Direction.Column : Direction.Row,
                padding: p.Around,
                align: Align.Center,
                justify: p.Tile ? Justify.Center : default,
                focusable: false,
                onClick: Callback.Of(ui.Self(p), static h => h.Props.Model.Pick(h.Props.Item))
            )
        )
        {
            if (!slot.IsEmpty)
                slot.Render(ui, p.Item, p.Index);
            else if (entries.Text is { IsEmpty: false } itemText)
                ui.Text(
                    itemText.Ask(p.Item, default),
                    grow: p.Tile ? 0f : 1f,
                    textAlign: p.Tile ? TextAlign.Center : default,
                    trimming: TextTrimming.CharacterEllipsis
                );
        }
    }
}

[FramePath]
internal sealed class CollectionPickerModel<TItem> : UiModel<CollectionPickerModel<TItem>.Values>
{
    internal Callback<bool> LayoutToggled =>
        Callback<bool>.Of(
            this,
            static (m, grid) => m.SetLayout(grid ? ListLayout.Grid : ListLayout.Rows)
        );

    internal Callback<UiKey> Activated =>
        Callback<UiKey>.Of(this, static (m, _) => m.SetOpen(false));

    internal Handler<KeyEvent> SearchKey =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.Searched(ref e));

    internal Slot<TItem> Row =>
        Slot<TItem>.Of(this, static (ui, m, item, index) => m.RenderEntry(ui, item, index, false));

    internal Slot<TItem> Tile =>
        Slot<TItem>.Of(this, static (ui, m, item, index) => m.RenderEntry(ui, item, index, true));

    // The list picks from anywhere on the row or tile, so the entry, whose click closes, reaches its edges too.
    void RenderEntry(
        Ui ui,
        TItem item,
        int index,
        bool tile,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        var around = tile
            ? new Thickness(1f)
            : ui.Theme.Metrics(ui.Use(Overlay.Frame.Context).Size).Padding;
        ui.CollectionPickerEntry<TItem>(
            model: this,
            item: item,
            index: index,
            tile: tile,
            around: around,
            grow: 1f,
            alignSelf: AlignSelf.Stretch,
            margin: new Thickness(-around.Left, -around.Top, -around.Right, -around.Bottom),
            file: file,
            line: line
        );
    }

    ref readonly CollectionPickerProps<TItem> Props => ref Data.Host.Props;

    internal TextValue PickedText()
    {
        ref readonly var p = ref Props;
        ref var d = ref Data;
        if (p.Items is not { } items || p.ItemKey.IsEmpty)
            return default;
        d.Picked = items.IndexOfKey(p.Value, p.ItemKey, d.Picked);
        return d.Picked >= 0 ? p.ItemText.Ask(items.ItemAt(d.Picked), default) : default;
    }

    internal void Pick(TItem item)
    {
        if (Props.ItemKey is { IsEmpty: false } itemKey)
        {
            var key = itemKey.Read(item);
            if (key != Props.Value)
                Props.OnValueChange.Invoke(key);
        }
        SetOpen(false);
    }

    void Searched(ref KeyEvent e)
    {
        if (e.Modifiers != ModifierKeys.None)
            return;
        switch (e.Key)
        {
            case Key.Down:
                Data.Rows.Focus(visible: true);
                break;
            case Key.Enter when Data.List is { Matches: { Count: 1 } only }:
                Pick(only.ItemAt(0));
                break;
            default:
                return;
        }
        e.Take();
    }

    void SetLayout(ListLayout layout)
    {
        ref readonly var d = ref Data;
        if ((Props.Layout ?? d.OwnLayout.Peek) == layout)
            return;
        if (Props.Layout is null)
            d.OwnLayout.Value = layout;
        Props.OnLayoutChange.Invoke(layout);
    }

    void SetOpen(bool open) => Data.Open?.Set(open);

    internal struct Values
    {
        public Host<CollectionPickerProps<TItem>> Host;
        public Disclosure? Open;
        public DropdownModel<TItem>? List;
        public State<ListLayout> OwnLayout;
        public NodeRef Rows;
        public int Picked;
    }
}
