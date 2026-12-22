using Tralys.Ui.Fonts;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct MultiSelectProps<TItem>
{
    public required IItemsSource<TItem> Items { get; init; }

    public required KeyOf<TItem> ItemKey { get; init; }

    /// <summary>What a row and the closed field show of an item while <see cref="Item"/> is empty; an item it throws
    /// for shows none.</summary>
    public Query<TItem, TextValue> ItemText { get; init; }

    /// <summary>What a row shows after its tick, and the closed field of its first ticked item.</summary>
    public Slot<TItem> Item { get; init; }

    /// <summary>Whether an item's row is disabled: it greys out, and the arrows pass over it. An item it throws for
    /// is disabled.</summary>
    public Query<TItem, bool> ItemDisabled { get; init; }

    /// <summary>The ticked items' keys.</summary>
    public ISelection? Value { get; init; }

    /// <summary>A row ticked or unticked, as a toggle of its key, which <c>SelectionSet.Apply</c> takes.</summary>
    public Callback<SelectionChange> OnValueChange { get; init; }

    /// <summary>Whether the dropdown shows; null leaves it to the field, starting at <see cref="DefaultOpen"/>.</summary>
    public bool? Open { get; init; }

    public bool DefaultOpen { get; init; }

    public Callback<bool> OnOpenChange { get; init; }

    /// <summary>Shown while nothing is ticked.</summary>
    public TextValue Placeholder { get; init; }

    /// <summary>A muted label before the field's value.</summary>
    public TextValue Sublabel { get; init; }

    public FieldVariant Variant { get; init; }

    /// <summary>The field's size; <see cref="ComponentSize.Md"/> by default.</summary>
    public ComponentSize? Size { get; init; }

    public Length Width { get; init; }

    /// <summary>The narrowest the dropdown gets, which is otherwise as wide as the field.</summary>
    public float PopupMinWidth { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>A picker field over a set of keys: each item is one row of its dropdown, a ticked row's key is in
/// <see cref="MultiSelectProps{TItem}.Value"/>, and the closed field shows the first ticked item, in item order, and
/// how many more as <c>+N</c>, or the placeholder while nothing is ticked.</summary>
/// <remarks>A press on the field, or Down, Space or Enter while it has the focus, opens the dropdown, focusing its first
/// enabled row; a press on a row, or Space or Enter on the focused one, ticks or unticks it and leaves the dropdown
/// open. The arrows, Home, End, Page Up and Page Down move between the enabled rows, a pointer moving over a row
/// focuses it, and the focused row is the one lit. Escape, a press outside and the focus leaving close it, handing the
/// focus back to the field. <see cref="MultiSelectProps{TItem}.Open"/> reports through
/// <see cref="MultiSelectProps{TItem}.OnOpenChange"/>, and the ticks through
/// <see cref="MultiSelectProps{TItem}.OnValueChange"/>; the field never writes either.</remarks>
public sealed partial class MultiSelect<TItem> : Component<MultiSelectProps<TItem>>
{
    protected override void Render(Ui ui, in MultiSelectProps<TItem> p)
    {
        var items = p.Items;
        var itemKey = p.ItemKey.IsEmpty
            ? throw new ArgumentException("A multi-select needs its ItemKey.", nameof(p.ItemKey))
            : p.ItemKey;
        var size = p.Size ?? ComponentSize.Md;
        var disabled = ui.IsDisabled;
        var disclosure = ui.Model<Disclosure>();
        var open = disclosure.Bind(ui.State(p.DefaultOpen), p.Open, p.OnOpenChange) && !disabled;
        ui.Effect(disclosure, disabled, Disclosure.ShutWhenDisabled);
        var list = ui.Model<DropdownModel<TItem>>();
        list.Bind(
            ui.State(0),
            items,
            itemKey,
            p.ItemText,
            p.ItemDisabled,
            searches: false,
            focuses: true
        );
        list.Follow(open, value: default);
        var model = ui.Model<MultiSelectModel<TItem>>();
        ref var d = ref model.Data;
        d.Host = ui.Self(p);
        d.Open = disclosure;
        d.List = list;
        ui.Provide(
            DropdownModel<TItem>.Rows,
            new DropdownRow<TItem>(
                p.Item,
                default,
                itemKey,
                p.ItemText,
                p.ItemDisabled,
                list.Target
            )
        );
        var first = -1;
        var ticked = 0;
        if (p.Value is { } value)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (!Selections.Holds(value, itemKey.Read(items.ItemAt(i))))
                    continue;
                if (first < 0)
                    first = i;
                ticked++;
            }
        }
        d.First = first;
        d.Ticked = ticked;
        var field = ui.Ref();
        ui.PickerBox(
            open: open,
            text: default,
            placeholder: p.Placeholder,
            sublabel: p.Sublabel,
            hasArrow: true,
            variant: p.Variant,
            size: size,
            width: p.Width,
            onClick: disclosure.Toggle,
            field: field,
            value: first >= 0 ? model.Summary : default,
            onKeyDown: model.FieldKey
        );

        if (!open)
            return;
        using (
            ui.PickerDropdown(field: field, minWidth: p.PopupMinWidth, onDismiss: disclosure.Close)
        )
            ui.DropdownPopup<TItem>(
                model: list,
                items: items,
                count: items.Count,
                template: model.Row,
                size: size,
                onKeyDown: model.PopupKey,
                tabNavigation: Navigation.Contained,
                typeahead: p.ItemText,
                selectionMode: SelectionMode.Multiple,
                selection: model.Ticks.Of(p.Value),
                onSelectionChange: model.Picked
            );
    }
}

[FramePath]
internal sealed class MultiSelectModel<TItem> : UiModel<MultiSelectModel<TItem>.Values>
{
    internal readonly ShownSelection Ticks = new();

    internal Slot<TItem> Row =>
        Slot<TItem>.Of(
            this,
            static (ui, m, item, index) =>
            {
                var row = ui.Use(DropdownModel<TItem>.Rows);
                var key = row.Key.Read(item);
                using (
                    ui.ListBoxRow(
                        new ListBoxRowProps
                        {
                            Size = ui.Use(Overlay.Frame.Context).Size,
                            Light = RowLight.Focus,
                            MinHeight = 0f,
                            Disabled = row.Disabled.Disables(item),
                            Spot = new DropdownSpot(
                                m.Data.List,
                                key,
                                row.Target.IsKeyed && row.Target == key
                            ),
                        }
                    )
                )
                {
                    using (
                        ui.Box(
                            justify: Justify.Center,
                            width: 16f,
                            shrink: 0f,
                            margin: new Thickness(0f, 0f, 8f, 0f),
                            hidden: !ui.IsSelected
                        )
                    )
                        ui.Icon(glyph: IconGlyph.Of(IconRole.Check), size: 14f);
                    if (!row.Item.IsEmpty)
                        using (ui.Box(align: Align.Center, grow: 1f))
                            row.Item.Render(ui, item, index);
                    else if (row.Text is { IsEmpty: false } text)
                        ui.Text(
                            text.Ask(item, default),
                            grow: 1f,
                            trimming: TextTrimming.CharacterEllipsis
                        );
                }
            }
        );

    internal Slot Summary =>
        Slot.Of(
            this,
            static (ui, m) =>
            {
                ref readonly var d = ref m.Data;
                ref readonly var p = ref d.Host.Props;
                if (p.Items is not { } items)
                    return;
                var item = items.ItemAt(d.First);
                using (ui.Box(align: Align.Center, grow: 1f))
                {
                    if (!p.Item.IsEmpty)
                        p.Item.Render(ui, item, d.First);
                    else if (p.ItemText is { IsEmpty: false } text)
                        ui.Text(text.Ask(item, default), trimming: TextTrimming.CharacterEllipsis);
                }
                if (d.Ticked > 1)
                    ui.Text(
                        ui.Format($"+{d.Ticked - 1}"),
                        color: ui.Theme.Color(
                            ui.IsDisabled ? ColorToken.FgDisabled : ColorToken.FgMuted
                        ),
                        shrink: 0f,
                        margin: new Thickness(4f, 0f, 0f, 0f)
                    );
            }
        );

    internal Callback<SelectionChange> Picked =>
        Callback<SelectionChange>.Of(this, static (m, change) => m.Pick(change));

    internal Handler<KeyEvent> PopupKey =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.Popup(ref e));

    internal Handler<KeyEvent> FieldKey =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.Field(ref e));

    ref readonly MultiSelectProps<TItem> Props => ref Data.Host.Props;

    void Popup(ref KeyEvent e)
    {
        switch (e.Key)
        {
            case Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Tab:
                e.Take();
                break;
            case Key.Enter:
                var chord =
                    e.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Gui);
                if (chord != 0 || Data.List is not { } list || list.LitIndex() < 0)
                    return;
                Tick(list.Lit);
                e.Take();
                break;
        }
    }

    void Field(ref KeyEvent e)
    {
        if (e.Modifiers != ModifierKeys.None || Data.Open is not { } disclosure)
            return;
        var open = disclosure.IsOpen;
        if (!open && e.Key == Key.Down)
            disclosure.Set(true);
        else if (
            !open
            || e.Key
                is not (Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)
        )
            return;
        e.Take();
    }

    void Pick(in SelectionChange change)
    {
        switch (change.Action)
        {
            case SelectionAction.Replace or SelectionAction.Toggle or SelectionAction.Range:
                Tick(change.Key);
                break;
            case SelectionAction.All or SelectionAction.Clear:
                Props.OnValueChange.Invoke(change);
                break;
        }
    }

    void Tick(UiKey key) =>
        Props.OnValueChange.Invoke(new SelectionChange(SelectionAction.Toggle, key, key));

    internal override void LetGo() => Ticks.Clear();

    internal struct Values
    {
        public Host<MultiSelectProps<TItem>> Host;
        public Disclosure? Open;
        public DropdownModel<TItem>? List;
        public int First;
        public int Ticked;
    }
}
