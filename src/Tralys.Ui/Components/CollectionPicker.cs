using Tralys.Ui.Fonts;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct CollectionPickerProps<TItem>
{
    public IItemsSource<TItem>? Items { get; init; }

    public KeyOf<TItem> ItemKey { get; init; }

    /// <summary>What the field shows of the picked item, what the search matches, and what a row or tile shows while
    /// its slot is empty; an item it throws for has none.</summary>
    public Query<TItem, TextValue> ItemText { get; init; }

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
        var items = p.Items ?? throw Missing(nameof(p.Items));
        var itemKey = p.ItemKey.IsEmpty ? throw Missing(nameof(p.ItemKey)) : p.ItemKey;
        var itemText = p.ItemText.IsEmpty ? throw Missing(nameof(p.ItemText)) : p.ItemText;
        var disabled = ui.IsDisabled;
        var disclosure = ui.Model<Disclosure>();
        var open = disclosure.Bind(ui.State(p.DefaultOpen), p.Open, p.OnOpenChange) && !disabled;
        var model = ui.Model<CollectionPickerModel<TItem>>();
        ref var d = ref model.Data;
        d.Host = ui.Self(p);
        d.Open = disclosure;
        d.OwnLayout = ui.State(p.DefaultLayout ?? ListLayout.Grid);
        d.Changes = ui.State(0);
        d.Scroll = ui.ScrollHandle();
        d.List = ui.Ref();
        d.Search = ui.Ref();
        d.Items.Switch(items, model);
        model.Shown.Bind(items, itemText);
        ui.Provide(
            CollectionPickerModel<TItem>.Entries,
            new CollectionPickerEntries<TItem>(p.Item, p.Card, itemText)
        );
        var size = p.Size ?? ComponentSize.Md;
        ui.Effect(model, disabled, CollectionPickerModel<TItem>.ShutWhenDisabled);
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
            onClick: model.Toggle,
            field: field
        );
        if (!open)
        {
            model.Shown.Match("");
            return;
        }
        using (
            ui.Positioner(
                anchor: field,
                matchAnchorWidth: true,
                restoreFocus: true,
                dismissOn: Dismiss.Escape | Dismiss.OutsidePress,
                direction: Direction.Column,
                minWidth: p.PopupMinWidth ?? 360f,
                onDismiss: model.Close
            )
        )
            ui.CollectionPickerPopup<TItem>(
                model: model,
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

    static ArgumentException Missing(string prop) =>
        new($"A collection picker needs its {prop}.", prop);
}

internal readonly record struct CollectionPickerPopupProps<TItem>
{
    public required CollectionPickerModel<TItem> Model { get; init; }

    public required KeyOf<TItem> ItemKey { get; init; }

    public required Query<TItem, TextValue> ItemText { get; init; }

    public UiKey Value { get; init; }

    public Callback<UiKey> OnValueChange { get; init; }

    public ListLayout Layout { get; init; }

    public float ItemWidth { get; init; }

    public float ItemHeight { get; init; }

    public ComponentSize Size { get; init; }
}

internal readonly record struct CollectionPickerEntries<TItem>(
    Slot<TItem> Item,
    Slot<TItem> Card,
    Query<TItem, TextValue> Text
);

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
        var extent = (float)d.Scroll.Extent.Height;
        var most = PickerParts.MaxDropdownHeight - m.Height - Overlay.Frame.ListChrome;
        var height = Math.Clamp(extent > 0f ? extent : most, 80f, most);
        using (ui.OverlayFrame(size: p.Size))
        {
            using (ui.Box(align: Align.Center))
            {
                using (ui.Box(direction: Direction.Column, grow: 1f, onKeyDown: model.SearchKey))
                {
                    model.Query.Set(model.Shown.Query);
                    ui.SearchInput(
                        text: model.Query,
                        onEdit: model.Typed,
                        onClear: model.Typed,
                        placeholder: "Search…",
                        variant: FieldVariant.Flush,
                        size: p.Size,
                        autoFocus: true,
                        nodeRef: d.Search
                    );
                }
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
                items: model.Shown,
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
                emptyText: "No results",
                scroll: d.Scroll,
                nodeRef: d.List,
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
}

/// <summary>An item's row or tile content, pressable so a click picks it while a pressable inside keeps its own
/// press.</summary>
internal sealed partial class CollectionPickerEntry<TItem>
    : Component<CollectionPickerEntryProps<TItem>>
{
    protected override void Render(Ui ui, in CollectionPickerEntryProps<TItem> p)
    {
        var entries = ui.Use(CollectionPickerModel<TItem>.Entries);
        var slot = p.Tile && !entries.Card.IsEmpty ? entries.Card : entries.Item;
        using (
            ui.Box(
                direction: p.Tile ? Direction.Column : Direction.Row,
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
internal sealed class CollectionPickerModel<TItem>
    : UiModel<CollectionPickerModel<TItem>.Values>,
        IItemsSourceListener
{
    internal static readonly ContextKey<CollectionPickerEntries<TItem>> Entries = new(
        "CollectionPicker.Entries",
        default
    );

    internal readonly TextMatches<TItem> Shown = new();
    internal readonly ObservableText Query = new(pooled: true);

    internal static EffectFn<CollectionPickerModel<TItem>, bool> ShutWhenDisabled =>
        static (m, disabled, _) =>
        {
            if (disabled)
                m.SetOpen(false);
        };

    internal Callback Toggle => Callback.Of(this, static m => m.SetOpen(!m.IsOpen));

    internal Callback Close => Callback.Of(this, static m => m.SetOpen(false));

    internal Callback Typed => Callback.Of(this, static m => m.Shown.Match(m.Query.Span));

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
        Slot<TItem>.Of(
            this,
            static (ui, m, item, index) =>
                ui.CollectionPickerEntry<TItem>(
                    model: m,
                    item: item,
                    index: index,
                    tile: false,
                    grow: 1f
                )
        );

    internal Slot<TItem> Tile =>
        Slot<TItem>.Of(
            this,
            static (ui, m, item, index) =>
                ui.CollectionPickerEntry<TItem>(
                    model: m,
                    item: item,
                    index: index,
                    tile: true,
                    grow: 1f
                )
        );

    ref readonly CollectionPickerProps<TItem> Props => ref Data.Host.Props;

    bool IsOpen => Data.Open?.IsOpen ?? false;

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
                Data.List.Focus(visible: true);
                break;
            case Key.Enter when Shown.Count == 1:
                Pick(Shown.ItemAt(0));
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

    public void OnItemsChanged(IItemsSource source, in ItemsChange change) =>
        Data.Changes.Value = Data.Changes.Peek + 1;

    internal override void LetGo()
    {
        Data.Items.Switch(null, this);
        Shown.Release();
        Query.Release();
    }

    internal struct Values
    {
        public Host<CollectionPickerProps<TItem>> Host;
        public Disclosure? Open;
        public State<ListLayout> OwnLayout;
        public State<int> Changes;
        public ItemsSubscription Items;
        public ScrollHandle Scroll;
        public NodeRef List;
        public NodeRef Search;
        public int Picked;
    }
}
