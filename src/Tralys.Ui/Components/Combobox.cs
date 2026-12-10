using System.Runtime.CompilerServices;
using Tralys.Ui.Fonts;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct ComboboxProps<TItem>
{
    public UiKey Value { get; init; }

    public Callback<UiKey> OnValueChange { get; init; }

    public bool? Open { get; init; }

    public bool DefaultOpen { get; init; }

    public Callback<bool> OnOpenChange { get; init; }

    public required IItemsSource<TItem> Items { get; init; }

    public required KeyOf<TItem> ItemKey { get; init; }

    /// <summary>What a row and the field show of an item; an item it throws for shows none.</summary>
    public required Query<TItem, TextValue> ItemText { get; init; }

    public Slot<TItem> Item { get; init; }

    public TextValue Placeholder { get; init; }

    /// <summary>A muted label before the field's text.</summary>
    public TextValue Sublabel { get; init; }

    /// <summary>Draws the field's border in the danger colour, as an <see cref="Input"/>'s.</summary>
    public bool Invalid { get; init; }

    public FieldVariant Variant { get; init; }

    public ComponentSize? Size { get; init; }

    public Length Width { get; init; }

    /// <summary>The narrowest the popup gets, which is otherwise as wide as the field.</summary>
    public float PopupMinWidth { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>What a <see cref="Combobox{TItem}"/> tells its <see cref="Combobox.Item"/>s: the selected value, the
/// highlighted one, and how to pick or highlight one.</summary>
public readonly record struct ComboboxContext(
    UiKey Value,
    UiKey Active,
    Callback<UiKey> Select,
    Callback<UiKey> Activate,
    ComponentSize Size
);

public readonly record struct ComboboxItemProps
{
    public UiKey Value { get; init; }

    public TextValue Text { get; init; }

    /// <summary>What the row shows when it has no <see cref="Text"/>.</summary>
    public Slot Content { get; init; }
}

/// <summary>A <see cref="Combobox{TItem}"/>'s context key and parts.</summary>
public static partial class Combobox
{
    public static readonly ContextKey<ComboboxContext> Context = new("Combobox", default);

    /// <summary>A row of a combobox's popup in the shared row look: lit while highlighted, selected while it holds the
    /// value. A pointer moving over it highlights it, and a click on it picks it, leaving the focus in the combobox's
    /// text; a pressable in its <see cref="ComboboxItemProps.Content"/> owns its own press.</summary>
    public sealed class Item : Component<ComboboxItemProps>
    {
        protected override void Render(Ui ui, in ComboboxItemProps p)
        {
            var c = ui.Use(Context);
            var self = ui.Self(p);
            using (
                ui.Box(
                    direction: Direction.Column,
                    height: Length.Full,
                    onPointerMove: Handler<PointerEvent>.Of(
                        self,
                        static (h, ref e) => Moved(h, ref e)
                    )
                )
            )
            using (
                ui.Box(
                    direction: Direction.Column,
                    grow: 1f,
                    focusable: false,
                    onClick: Callback.Of(
                        self,
                        static h => h.Use(Context).Select.Invoke(h.Props.Value)
                    )
                )
            )
            using (
                ui.ListBoxRow(
                    size: c.Size,
                    selected: c.Value.IsKeyed && c.Value == p.Value,
                    lit: c.Active.IsKeyed && c.Active == p.Value,
                    minHeight: 0f,
                    grow: 1f
                )
            )
            {
                if (p.Text.IsNull)
                    p.Content.Render(ui);
                else
                    ui.Text(p.Text, grow: 1f, trimming: TextTrimming.CharacterEllipsis);
            }
        }

        [FramePath]
        static void Moved(Host<ComboboxItemProps> h, ref PointerEvent e)
        {
            if (e.Phase == PointerPhase.Move)
                h.Use(Context).Activate.Invoke(h.Props.Value);
        }
    }
}

/// <summary>A text field that filters <see cref="ComboboxProps{TItem}.Items"/> into a popup list to pick from,
/// controlled by <see cref="ComboboxProps{TItem}.Value"/>, the picked item's key, which it reports through
/// <see cref="ComboboxProps{TItem}.OnValueChange"/>. Its <see cref="ComboboxProps{TItem}.Open"/> reports through
/// <see cref="ComboboxProps{TItem}.OnOpenChange"/>, and is its own when null, starting at
/// <see cref="ComboboxProps{TItem}.DefaultOpen"/>.</summary>
/// <remarks>Closed, the field shows the selected item's text. Typing opens the popup on the items whose text contains
/// what was typed, ignoring case, and lights the first; Up or Down opens it on every item, lighting the selected one,
/// and so does a click on its chevron. While it is open, Up and Down move the light without wrapping, PageUp and
/// PageDown move it a popup's height, Enter picks the lit item and closes, Tab picks it and moves on, and Escape (or
/// gamepad East), Alt+Up, a press outside and the focus leaving close it without picking, putting the selected item's
/// text back. Focus stays in the field throughout. Rows render through <see cref="ComboboxProps{TItem}.Item"/>, a slot
/// of <c>ui.ComboboxItem</c>, or show <see cref="ComboboxProps{TItem}.ItemText"/> by default; the popup is a
/// <c>VirtualList</c> of at most eight rows on the shared floating frame, in a <c>Positioner</c> as wide as the field,
/// which fades out as it closes.</remarks>
public sealed partial class Combobox<TItem> : Component<ComboboxProps<TItem>>
{
    protected override void Render(Ui ui, in ComboboxProps<TItem> p)
    {
        if (p.ItemKey.IsEmpty)
            throw new ArgumentException("A combobox needs its ItemKey.", nameof(p.ItemKey));
        var size = p.Size ?? ComponentSize.Md;
        var m = ui.Theme.Metrics(size);
        var disabled = ui.IsDisabled;
        var disclosure = ui.Model<Disclosure>();
        var open = disclosure.Bind(ui.State(p.DefaultOpen), p.Open, p.OnOpenChange) && !disabled;
        var model = ui.Model<ComboboxModel<TItem>>();
        ref var d = ref model.Data;
        d.Host = ui.Self(p);
        d.Open = disclosure;
        d.Filtering = ui.State(false);
        d.Active = ui.State<UiKey>(default);
        d.Scroll = ui.ScrollHandle();
        d.Text = ui.Ref();
        ui.Effect(model, open, ComboboxModel<TItem>.ShutWhenClosed);
        model.Shown.Bind(p.Items, p.ItemText);
        var field = ui.Ref();
        var filtering = d.Filtering.Value;
        if (open && !filtering)
            model.Shown.Match("");
        var count = model.Shown.ShownCount;
        ui.Provide(
            Combobox.Context,
            new ComboboxContext(p.Value, d.Active.Value, model.Select, model.Activate, size)
        );
        if (!filtering)
            model.Search.Set(model.SelectedText().Span);
        using (
            ui.Box(
                direction: Direction.Column,
                width: p.Width,
                onKeyDown: model.KeyDown,
                nodeRef: field
            )
        )
            ui.Input(
                new InputProps
                {
                    Text = model.Search,
                    OnEdit = model.Typed,
                    Placeholder = p.Placeholder,
                    Invalid = p.Invalid,
                    Variant = p.Variant,
                    Size = size,
                    NodeRef = d.Text,
                    Sublabel = p.Sublabel,
                    Suffix = model.Chevron(open),
                }
            );

        if (!open)
            return;
        using (ui.PickerDropdown(field: field, minWidth: p.PopupMinWidth, onDismiss: model.Dismiss))
            ui.ComboboxPopup<TItem>(
                model: model,
                item: p.Item.IsEmpty ? model.DefaultRow : p.Item,
                itemKey: p.ItemKey,
                size: size,
                rowHeight: m.Height,
                listHeight: Math.Min(count, ComboboxModel<TItem>.Rows) * m.Height,
                empty: count == 0
            );
    }
}

internal readonly record struct ComboboxPopupProps<TItem>
{
    public required ComboboxModel<TItem> Model { get; init; }

    public Slot<TItem> Item { get; init; }

    public required KeyOf<TItem> ItemKey { get; init; }

    public ComponentSize Size { get; init; }

    public float RowHeight { get; init; }

    public float ListHeight { get; init; }

    public bool Empty { get; init; }
}

internal sealed partial class ComboboxPopup<TItem> : Component<ComboboxPopupProps<TItem>>
{
    protected override void Render(Ui ui, in ComboboxPopupProps<TItem> p)
    {
        var model = p.Model;
        using (
            ui.Box(
                direction: Direction.Column,
                opacity: ui.Presence(),
                tabNavigation: Navigation.None,
                arrowNavigation: Navigation.None
            )
        )
        using (ui.OverlayFrame(size: p.Size))
        {
            if (p.Empty)
                ui.EmptyState(text: "No results");
            else
                using (ui.Box(direction: Direction.Column, height: p.ListHeight))
                {
                    ui.VirtualList(
                        items: model.Shown,
                        itemKey: p.ItemKey,
                        item: p.Item,
                        rowHeight: p.RowHeight,
                        fixedRowHeight: true,
                        gutter: ListBarParts.Gutter,
                        scroll: model.Data.Scroll,
                        tabIndex: -1,
                        grow: 1f
                    );
                    ui.ListBar(scroll: model.Data.Scroll, visibility: ScrollbarVisibility.Auto);
                }
        }
    }
}

[FramePath]
internal sealed class ComboboxModel<TItem> : UiModel<ComboboxModel<TItem>.Values>
{
    internal const int Rows = 8;

    internal readonly TextMatches<TItem> Shown = new();
    internal readonly ObservableText Search = new(pooled: true);

    internal static EffectFn<ComboboxModel<TItem>, bool> ShutWhenClosed =>
        static (m, open, _) =>
        {
            if (!open)
                m.Close();
        };

    internal Callback<UiKey> Select =>
        Callback<UiKey>.Of(this, static (m, key) => m.Pick(key, close: true));

    internal Callback<UiKey> Activate => Callback<UiKey>.Of(this, static (m, key) => m.Light(key));

    internal Callback Typed => Callback.Of(this, static m => m.Type());

    internal Callback Dismiss => Callback.Of(this, static m => m.Close());

    internal Callback Toggle => Callback.Of(this, static m => m.ToggleOpen());

    internal Handler<KeyEvent> KeyDown =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.Pressed(ref e));

    internal Slot<TItem> DefaultRow =>
        Slot<TItem>.Of(
            this,
            static (ui, m, item, _) =>
            {
                ref readonly var p = ref m.Props;
                ui.ComboboxItem(value: p.ItemKey.Read(item), text: p.ItemText.Ask(item, default));
            }
        );

    internal Slot Chevron(bool open) =>
        open
            ? Slot.Of(this, static (ui, m) => m.RenderChevron(ui, open: true))
            : Slot.Of(this, static (ui, m) => m.RenderChevron(ui, open: false));

    ref readonly ComboboxProps<TItem> Props => ref Data.Host.Props;

    bool IsOpen => Data.Open?.IsOpen ?? false;

    void RenderChevron(
        Ui ui,
        bool open,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        var t = ui.Theme;
        var disabled = ui.IsDisabled;
        using (
            ui.Box(
                shrink: 0f,
                margin: new Thickness(4f, 0f, 0f, 0f),
                cursor: disabled ? Cursors.Arrow : Cursors.Hand,
                focusable: false,
                onClick: Toggle,
                onPointerDown: ButtonParts.KeepPress,
                file: file,
                line: line
            )
        )
            ui.Chevron(
                color: t.Color(disabled ? ColorToken.IconDisabled : ColorToken.Icon),
                size: t.Metrics(Props.Size ?? ComponentSize.Md).IconSize,
                open: open
            );
    }

    internal TextValue SelectedText()
    {
        ref readonly var p = ref Props;
        ref var d = ref Data;
        if (p.Items is not { } items)
            return default;
        d.Selected = items.IndexOfKey(p.Value, p.ItemKey, d.Selected);
        return d.Selected >= 0 ? p.ItemText.Ask(items.ItemAt(d.Selected), default) : default;
    }

    void Type()
    {
        Data.Filtering.Value = true;
        Shown.Match(Search.Span);
        LightAt(Shown.Count > 0 ? 0 : -1);
        SetOpen(true);
    }

    void Pressed(ref KeyEvent e)
    {
        var modifiers = e.Modifiers;
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Gui)) != 0)
            return;
        var alt = (modifiers & ModifierKeys.Alt) != 0;
        var open = IsOpen;
        switch (e.Key)
        {
            case Key.Up when open && alt:
            case Key.Escape when open:
                Close();
                break;
            case Key.Down or Key.Up when !open:
                OpenOn(down: e.Key == Key.Down);
                break;
            case Key.Down or Key.Up when !alt:
                Move(e.Key == Key.Down ? 1 : -1);
                break;
            case Key.PageDown or Key.PageUp when open && !alt:
                Move(e.Key == Key.PageDown ? Rows - 1 : 1 - Rows);
                break;
            case Key.Enter when open && LitIndex() >= 0:
                Pick(Data.Active.Peek, close: true);
                break;
            case Key.Tab when open && (modifiers & ModifierKeys.Shift) == 0 && LitIndex() >= 0:
                Pick(Data.Active.Peek, close: false);
                return;
            default:
                return;
        }
        e.Take();
    }

    void ToggleOpen()
    {
        if (IsOpen)
        {
            Close();
            return;
        }
        OpenOn(down: true);
        Data.Text.Focus();
    }

    void OpenOn(bool down)
    {
        Data.Filtering.Value = false;
        Shown.Match("");
        var at = Shown.IndexOfKey(Props.Value, Props.ItemKey);
        var count = Shown.Count;
        LightAt(
            at >= 0 ? at
            : count == 0 ? -1
            : down ? 0
            : count - 1
        );
        SetOpen(true);
    }

    void Move(int by)
    {
        var count = Shown.Count;
        if (count == 0)
            return;
        var at = LitIndex();
        LightAt(at < 0 ? (by > 0 ? 0 : count - 1) : Math.Clamp(at + by, 0, count - 1));
    }

    void Light(UiKey key)
    {
        ref var d = ref Data;
        d.Lit = -1;
        d.Active.Value = key;
    }

    void LightAt(int index)
    {
        ref var d = ref Data;
        d.Lit = index;
        d.Active.Value = index >= 0 ? Props.ItemKey.Read(Shown.ItemAt(index)) : default;
        if (index >= 0)
            d.Scroll.ScrollToIndex(index);
    }

    int LitIndex()
    {
        ref var d = ref Data;
        return d.Lit = Shown.IndexOfKey(d.Active.Peek, Props.ItemKey, d.Lit);
    }

    void Pick(UiKey key, bool close)
    {
        Data.Filtering.Value = false;
        if (key != Props.Value)
            Props.OnValueChange.Invoke(key);
        if (close)
            Close();
    }

    void Close()
    {
        Data.Filtering.Value = false;
        SetOpen(false);
    }

    void SetOpen(bool open) => Data.Open?.Set(open);

    internal override void LetGo()
    {
        Shown.Release();
        Search.Release();
    }

    internal struct Values
    {
        public Host<ComboboxProps<TItem>> Host;
        public Disclosure? Open;
        public State<bool> Filtering;
        public State<UiKey> Active;
        public ScrollHandle Scroll;
        public NodeRef Text;
        public int Selected;
        public int Lit;
    }
}
