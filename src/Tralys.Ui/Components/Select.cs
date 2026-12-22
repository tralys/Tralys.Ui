using Tralys.Ui.Fonts;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct SelectProps<TItem>
{
    public UiKey Value { get; init; }

    public Callback<UiKey> OnValueChange { get; init; }

    public bool? Open { get; init; }

    public bool DefaultOpen { get; init; }

    public Callback<bool> OnOpenChange { get; init; }

    public required IItemsSource<TItem> Items { get; init; }

    public required KeyOf<TItem> ItemKey { get; init; }

    /// <summary>What a row and the closed box show of an item while <see cref="Item"/> is empty, and the text typing
    /// and the search find it by; without it, they find no item, nor an item it throws for.</summary>
    public Query<TItem, TextValue> ItemText { get; init; }

    /// <summary>A row of the dropdown, a slot of <c>ui.SelectItem</c>, through which the closed box also shows the
    /// selected item while <see cref="ValueContent"/> is empty.</summary>
    public Slot<TItem> Item { get; init; }

    /// <summary>What the closed box shows of the selected item, where it should differ from its row.</summary>
    public Slot<TItem> ValueContent { get; init; }

    /// <summary>Whether an item is disabled: its row greys out, and the keys and typing pass over it. An item it
    /// throws for is disabled.</summary>
    public Query<TItem, bool> ItemDisabled { get; init; }

    /// <summary>Leads the dropdown with a search box, which hides the items whose text doesn't contain its
    /// own.</summary>
    public bool Searchable { get; init; }

    /// <summary>Builds every row of the dropdown, however many it shows, as a short list does.</summary>
    public bool RealizeAll { get; init; }

    /// <summary>Lays the dropdown's items in this many equal columns, as a picker of glyphs does, the arrows moving
    /// across and down them; one column by default.</summary>
    public int Columns { get; init; }

    /// <summary>Shown in place of the value while nothing is selected.</summary>
    public TextValue Placeholder { get; init; }

    /// <summary>A muted label before the value.</summary>
    public TextValue Sublabel { get; init; }

    /// <summary>Whether the box shows its turning chevron; true when null.</summary>
    public bool? HasArrow { get; init; }

    public FieldVariant Variant { get; init; }

    /// <summary>The box's and the rows' rung; <see cref="ComponentSize.Md"/> by default.</summary>
    public ComponentSize? Size { get; init; }

    public Length Width { get; init; }

    /// <summary>The narrowest the dropdown gets, which is otherwise as wide as the box.</summary>
    public float PopupMinWidth { get; init; }

    public bool Disabled { get; init; }
}

public readonly record struct SelectItemProps
{
    public UiKey Value { get; init; }

    public TextValue Text { get; init; }

    /// <summary>What the row shows when it has no <see cref="Text"/>.</summary>
    public Slot Content { get; init; }
}

internal readonly record struct SelectContext(
    UiKey Value,
    UiKey Target,
    Callback<UiKey> Pick,
    IDropdownRows? Rows,
    ComponentSize Size
);

internal readonly record struct SelectRowContext(bool Disabled, bool Face);

/// <summary>A <see cref="Select{TItem}"/>'s parts.</summary>
public static partial class Select
{
    internal static readonly ContextKey<SelectContext> Context = new("Select", default);

    internal static readonly ContextKey<SelectRowContext> RowContext = new("Select.Row", default);

    /// <summary>A row of a select's dropdown in the shared row look: selected while it holds the value, lit while it
    /// has the focus, which a pointer moving over it gives it. A click on it, or Enter or Space while it has the
    /// focus, picks it and closes the dropdown; a pressable in its <see cref="SelectItemProps.Content"/> owns its own
    /// press. In the closed box it shows only its text, ending in an ellipsis, or its content.</summary>
    public sealed class Item : Component<SelectItemProps>
    {
        protected override void Render(Ui ui, in SelectItemProps p)
        {
            var row = ui.Use(RowContext);
            if (row.Face)
            {
                if (p.Text.IsNull)
                    using (ui.Box(align: Align.Center))
                        p.Content.Render(ui);
                else
                    ui.Text(p.Text, trimming: TextTrimming.CharacterEllipsis);
                return;
            }
            var c = ui.Use(Context);
            using (
                ui.ListBoxRow(
                    new ListBoxRowProps
                    {
                        Size = c.Size,
                        Light = RowLight.Focus,
                        Selected = c.Value.IsKeyed && c.Value == p.Value,
                        MinHeight = 0f,
                        Disabled = row.Disabled,
                        OnClick = Callback.Of(
                            ui.Self(p),
                            static h => h.Use(Context).Pick.Invoke(h.Props.Value)
                        ),
                        Spot = new DropdownSpot(
                            c.Rows,
                            p.Value,
                            c.Target.IsKeyed && c.Target == p.Value
                        ),
                    }
                )
            )
                ui.RowContent(p.Text, p.Content);
        }
    }
}

/// <summary>A closed box showing the selected item of <see cref="SelectProps{TItem}.Items"/>, which opens them in a
/// dropdown beneath it. <see cref="SelectProps{TItem}.Value"/> is the selected item's key, which it reports through
/// <see cref="SelectProps{TItem}.OnValueChange"/>; its <see cref="SelectProps{TItem}.Open"/> reports through
/// <see cref="SelectProps{TItem}.OnOpenChange"/>, and is its own when null, starting at
/// <see cref="SelectProps{TItem}.DefaultOpen"/>. It writes neither.</summary>
/// <remarks>A press on the box, Space, Enter, F4, Alt+Down or Alt+Up opens it, focusing the selected row, else the
/// first enabled one, or with <see cref="SelectProps{TItem}.Searchable"/> its search box. While it's closed and
/// focused, Down and Up select the item after or before without wrapping, Home and End the first and last, and typing
/// the next item whose text starts with what was typed: a letter typed again steps through the items starting with
/// it, and a pause over a second starts afresh. Open, the rows take the focus, and the same keys move it instead, Page
/// Up and Page Down by a page, Tab and Shift+Tab one row; a pointer moving over a row focuses it. A click on a row, or
/// Enter or Space on the focused one, picks it and closes; F4, Alt+Down and Alt+Up pick the focused row and close;
/// Escape, a press outside and the focus leaving close without picking, and closing gives the focus back to the box.
/// The keys and typing pass over a disabled item. In the search box, Down or Tab reaches the first match, and Enter
/// closes when the selected item is among the matches, else picks the only one. The dropdown stands at most 400 tall
/// on the shared floating frame, as wide as the box.</remarks>
public sealed partial class Select<TItem> : Component<SelectProps<TItem>>
{
    protected override void Render(Ui ui, in SelectProps<TItem> p)
    {
        var items = p.Items;
        if (p.ItemKey.IsEmpty)
            throw new ArgumentException("A select needs its ItemKey.", nameof(p.ItemKey));
        if (p.ItemText.IsEmpty && p.Item.IsEmpty)
            throw new ArgumentException("A select needs its ItemText.", nameof(p.ItemText));
        var size = p.Size ?? ComponentSize.Md;
        var disabled = ui.IsDisabled;
        var disclosure = ui.Model<Disclosure>();
        var open = disclosure.Bind(ui.State(p.DefaultOpen), p.Open, p.OnOpenChange) && !disabled;
        ui.Effect(disclosure, disabled, Disclosure.ShutWhenDisabled);
        var list = ui.Model<DropdownModel<TItem>>();
        list.Bind(
            ui.State(0),
            items,
            p.ItemKey,
            p.ItemText,
            p.ItemDisabled,
            searches: p.Searchable,
            focuses: true
        );
        list.Follow(open, p.Value, lights: !p.Searchable);
        var model = ui.Model<SelectModel<TItem>>();
        ref var d = ref model.Data;
        d.Host = ui.Self(p);
        d.Open = disclosure;
        d.List = list;
        d.SearchText = ui.Ref();
        model.Follow(open);
        var selected = model.SelectedIndex();
        ui.Provide(Select.Context, new SelectContext(p.Value, list.Target, model.Pick, list, size));
        ui.Provide(Select.RowContext, new SelectRowContext(Disabled: false, Face: true));
        ui.Provide(
            DropdownModel<TItem>.Rows,
            new DropdownRow<TItem>(
                p.Item,
                default,
                p.ItemKey,
                p.ItemText,
                p.ItemDisabled,
                list.Target
            )
        );
        var face = selected >= 0 && !(p.ValueContent.IsEmpty && p.Item.IsEmpty);
        var field = ui.Ref();
        ui.PickerBox(
            open: open,
            text: selected >= 0 && !face && p.ItemText is { IsEmpty: false } itemText
                ? itemText.Ask(items.ItemAt(selected), default)
                : default,
            placeholder: p.Placeholder,
            sublabel: p.Sublabel,
            hasArrow: p.HasArrow ?? true,
            variant: p.Variant,
            size: size,
            width: p.Width,
            onClick: disclosure.Toggle,
            field: field,
            onKeyDown: model.BoxKey,
            value: face ? model.Face : default,
            valueColor: ui.Theme.Field(p.Variant, ui.FieldState).Foreground
        );
        if (!open)
            return;
        var listed = p.Searchable ? list.Matches : items;
        using (
            ui.PickerDropdown(field: field, minWidth: p.PopupMinWidth, onDismiss: disclosure.Close)
        )
            ui.DropdownPopup<TItem>(
                model: list,
                items: listed,
                count: listed.Count,
                template: SelectModel<TItem>.Row,
                size: size,
                columns: p.Columns,
                realizeAll: p.RealizeAll,
                search: d.SearchText,
                onSearchKey: p.Searchable ? model.SearchKey : default,
                onKeyDown: model.PopupKey,
                typeahead: p.Searchable ? default : p.ItemText
            );
    }
}

[FramePath]
internal sealed class SelectModel<TItem> : UiModel<SelectModel<TItem>.Values>
{
    const int NotTyped = -2;

    internal static readonly Slot<TItem> Row = Slot<TItem>.Of(
        static (ui, item, index) =>
        {
            var row = ui.Use(DropdownModel<TItem>.Rows);
            ui.Provide(
                Select.RowContext,
                new SelectRowContext(row.Disabled.Disables(item), Face: false)
            );
            if (!row.Item.IsEmpty)
                row.Item.Render(ui, item, index);
            else if (row.Text is { IsEmpty: false } text)
                ui.SelectItem(value: row.Key.Read(item), text: text.Ask(item, default));
        }
    );

    internal Callback<UiKey> Pick =>
        Callback<UiKey>.Of(
            this,
            static (m, key) =>
            {
                m.Choose(key);
                m.SetOpen(false);
            }
        );

    internal Handler<KeyEvent> BoxKey =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.OnBox(ref e));

    internal Handler<KeyEvent> PopupKey =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.OnPopup(ref e));

    internal Handler<KeyEvent> SearchKey =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.OnSearch(ref e));

    internal Slot Face => Slot.Of(this, static (ui, m) => m.RenderFace(ui));

    Typeahead _typeahead;

    ref readonly SelectProps<TItem> Props => ref Data.Host.Props;

    UiView? View => Data.Host.View;

    bool IsOpen => Data.Open?.IsOpen ?? false;

    internal void Follow(bool open)
    {
        ref var d = ref Data;
        if (open == d.WasOpen)
            return;
        d.WasOpen = open;
        _typeahead = default;
    }

    internal int SelectedIndex() =>
        Data.Selected = Props.Items is { } items
            ? items.IndexOfKey(Props.Value, Props.ItemKey, Data.Selected)
            : -1;

    void RenderFace(Ui ui)
    {
        ref readonly var p = ref Props;
        var slot = p.ValueContent.IsEmpty ? p.Item : p.ValueContent;
        var selected = Data.Selected;
        if (p.Items is { } items)
            slot.Render(ui, items.ItemAt(selected), selected);
    }

    void OnBox(ref KeyEvent e)
    {
        var modifiers = e.Modifiers;
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Gui)) != 0)
            return;
        if (Toggles(e.Key, modifiers))
        {
            if (IsOpen)
                PickLit();
            else
                SetOpen(true);
            e.Take();
            return;
        }
        if ((modifiers & ModifierKeys.Alt) != 0)
            return;
        if (IsOpen)
        {
            OnOpen(ref e);
            return;
        }
        if (Props.Items is not { } items || Data.List is not { } list)
            return;
        var from = SelectedIndex();
        var to = Step(e.Key, list, items, from);
        if (to == NotTyped)
            to = Typeahead(e.Key, list, items, from);
        if (to == NotTyped)
            return;
        if (to >= 0 && to != from)
            Choose(Props.ItemKey.Read(items.ItemAt(to)));
        e.Take();
    }

    void OnPopup(ref KeyEvent e)
    {
        var modifiers = e.Modifiers;
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Gui)) != 0)
            return;
        if (Toggles(e.Key, modifiers))
        {
            PickLit();
            e.Take();
            return;
        }
        if ((modifiers & ModifierKeys.Alt) == 0)
            OnOpen(ref e);
    }

    void OnOpen(ref KeyEvent e)
    {
        if (Data.List is not { Listed: { } listed } list)
            return;
        var lit = list.LitIndex();
        switch (e.Key)
        {
            case Key.Tab:
                if (lit < 0)
                    return;
                var back = (e.Modifiers & ModifierKeys.Shift) != 0;
                var next = list.Navigable(listed, lit + (back ? -1 : 1), back ? -1 : 1);
                if (next >= 0)
                    list.Light(next);
                else if (back && Props.Searchable)
                    Data.SearchText.Focus(visible: true);
                break;
            case Key.Down or Key.Up or Key.Home or Key.End or Key.PageDown or Key.PageUp:
                if (lit < 0)
                {
                    var key = e.Key switch
                    {
                        Key.PageDown => Key.Down,
                        Key.PageUp => Key.Up,
                        _ => e.Key,
                    };
                    var to = Step(key, list, listed, list.IndexOf(listed, Props.Value));
                    if (to >= 0)
                        list.Light(to);
                }
                break;
            default:
                if (Props.Searchable || !Tralys.Ui.Typeahead.Takes(e.Key))
                    return;
                break;
        }
        e.Take();
    }

    void OnSearch(ref KeyEvent e)
    {
        var modifiers = e.Modifiers;
        if (Toggles(e.Key, modifiers))
            return;
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Gui)) == 0)
        {
            switch (e.Key)
            {
                case Key.Down:
                case Key.Tab when (modifiers & ModifierKeys.Shift) == 0:
                    if (Data.List is { Listed: { } listed } list)
                    {
                        var first = list.Navigable(listed, 0, 1);
                        if (first >= 0)
                            list.Light(first);
                    }
                    e.Take();
                    return;
                case Key.Tab or Key.Up or Key.PageUp or Key.PageDown:
                    e.Take();
                    return;
                case Key.Enter:
                    Submit();
                    e.Take();
                    return;
            }
        }
        e.StopPropagation();
    }

    void Submit()
    {
        if (Data.List is not { Listed: { } listed } list)
            return;
        if (list.IndexOf(listed, Props.Value) >= 0)
        {
            SetOpen(false);
            return;
        }
        var only = list.Navigable(listed, 0, 1);
        if (only >= 0 && list.Navigable(listed, only + 1, 1) < 0)
        {
            Choose(Props.ItemKey.Read(listed.ItemAt(only)));
            SetOpen(false);
        }
    }

    static bool Toggles(Key key, ModifierKeys modifiers) =>
        (modifiers & ModifierKeys.Alt) != 0 ? key is Key.Up or Key.Down : key == Key.F4;

    static int Step(Key key, DropdownModel<TItem> list, IItemsSource<TItem> source, int from) =>
        key switch
        {
            Key.Down => list.Navigable(source, from + 1, 1),
            Key.Up => from < 0 ? -1 : list.Navigable(source, from - 1, -1),
            Key.Home => list.Navigable(source, 0, 1),
            Key.End => list.Navigable(source, source.Count - 1, -1),
            _ => NotTyped,
        };

    int Typeahead(Key key, DropdownModel<TItem> list, IItemsSource<TItem> source, int from)
    {
        var now = View?.Context.Now ?? default;
        var text = Props.ItemText;
        if (key == Key.Space && !text.IsEmpty)
            return _typeahead.Space(source, text, from, list, now) is >= 0 and var spelled
                ? spelled
                : NotTyped;
        if (!_typeahead.Type(key, now))
            return NotTyped;
        return text.IsEmpty ? -1 : _typeahead.Find(source, text, from, list);
    }

    void PickLit()
    {
        if (Data.List is { } list && list.LitIndex() >= 0)
            Choose(list.Lit);
        SetOpen(false);
    }

    void Choose(UiKey key)
    {
        if (key != Props.Value)
            Props.OnValueChange.Invoke(key);
    }

    void SetOpen(bool open) => Data.Open?.Set(open);

    internal override void LetGo() => _typeahead = default;

    internal struct Values
    {
        public Host<SelectProps<TItem>> Host;
        public Disclosure? Open;
        public DropdownModel<TItem>? List;
        public NodeRef SearchText;
        public int Selected;
        public bool WasOpen;
    }
}
