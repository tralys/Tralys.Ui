using System.Runtime.CompilerServices;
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
                ui.RowContent(p.Text, p.Content);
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
/// <c>VirtualList</c> of at most eight rows on the shared floating frame, in a <c>Positioner</c> as wide as the
/// field.</remarks>
public sealed partial class Combobox<TItem> : Component<ComboboxProps<TItem>>
{
    protected override void Render(Ui ui, in ComboboxProps<TItem> p)
    {
        if (p.ItemKey.IsEmpty)
            throw new ArgumentException("A combobox needs its ItemKey.", nameof(p.ItemKey));
        var size = p.Size ?? ComponentSize.Md;
        var disabled = ui.IsDisabled;
        var disclosure = ui.Model<Disclosure>();
        var open = disclosure.Bind(ui.State(p.DefaultOpen), p.Open, p.OnOpenChange) && !disabled;
        var list = ui.Model<DropdownModel<TItem>>();
        list.Bind(
            ui.State(0),
            p.Items,
            p.ItemKey,
            p.ItemText,
            itemDisabled: default,
            searches: true,
            focuses: false
        );
        list.Follow(open, p.Value);
        var model = ui.Model<ComboboxModel<TItem>>();
        ref var d = ref model.Data;
        d.Host = ui.Self(p);
        d.Open = disclosure;
        d.List = list;
        d.Filtering = ui.State(false);
        d.Text = ui.Ref();
        var filtering = d.Filtering.Value;
        ui.Effect(model, (open, filtering), ComboboxModel<TItem>.ShutWhenClosed);
        var field = ui.Ref();
        ui.Provide(
            Combobox.Context,
            new ComboboxContext(p.Value, list.Lit, model.Select, model.Activate, size)
        );
        ui.Provide(
            DropdownModel<TItem>.Rows,
            new DropdownRow<TItem>(p.Item, default, p.ItemKey, p.ItemText, default, default)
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
            ui.DropdownPopup<TItem>(
                model: list,
                items: list.Matches,
                count: list.Matches.Count,
                template: p.Item.IsEmpty ? ComboboxModel<TItem>.DefaultRow : p.Item,
                size: size,
                mostRows: ComboboxModel<TItem>.Rows,
                saysEmpty: true,
                tabNavigation: Navigation.None,
                arrowNavigation: Navigation.None,
                tabIndex: -1
            );
    }
}

[FramePath]
internal sealed class ComboboxModel<TItem> : UiModel<ComboboxModel<TItem>.Values>
{
    internal const int Rows = 8;

    internal readonly ObservableText Search = new(pooled: true);

    // Typing while the owner refuses to open leaves it shut and filtering, which closing it puts right too.
    internal static EffectFn<ComboboxModel<TItem>, (bool Open, bool Filtering)> ShutWhenClosed =>
        static (m, shown, _) =>
        {
            if (!shown.Open)
                m.Close();
        };

    internal Callback<UiKey> Select => Callback<UiKey>.Of(this, static (m, key) => m.Pick(key));

    internal Callback<UiKey> Activate =>
        Callback<UiKey>.Of(this, static (m, key) => m.Data.List?.Light(key));

    internal Callback Typed => Callback.Of(this, static m => m.Type());

    internal Callback Dismiss => Callback.Of(this, static m => m.Close());

    internal Callback Toggle => Callback.Of(this, static m => m.ToggleOpen());

    internal Handler<KeyEvent> KeyDown =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.Pressed(ref e));

    internal static readonly Slot<TItem> DefaultRow = Slot<TItem>.Of(
        static (ui, item, _) =>
        {
            var row = ui.Use(DropdownModel<TItem>.Rows);
            ui.ComboboxItem(value: row.Key.Read(item), text: row.Text.Ask(item, default));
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
        Data.List?.Search(Search.Span);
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
            case Key.Enter when open && IsLit(out var lit):
                Pick(lit);
                break;
            case Key.Tab
                when open && (modifiers & ModifierKeys.Shift) == 0 && IsLit(out var tabbed):
                Pick(tabbed);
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
        Data.List?.Open(Props.Value, fromEnd: !down);
        SetOpen(true);
    }

    void Move(int by)
    {
        if (Data.List is not { Matches: { Count: > 0 and var count } } list)
            return;
        var at = list.LitIndex();
        list.Light(at < 0 ? (by > 0 ? 0 : count - 1) : Math.Clamp(at + by, 0, count - 1));
    }

    bool IsLit(out UiKey key)
    {
        key = Data.List?.Lit ?? default;
        return Data.List?.LitIndex() >= 0;
    }

    void Pick(UiKey key)
    {
        Data.Filtering.Value = false;
        if (key != Props.Value)
            Props.OnValueChange.Invoke(key);
        Close();
    }

    void Close()
    {
        Data.Filtering.Value = false;
        Data.List?.Matches.Match("");
        SetOpen(false);
    }

    void SetOpen(bool open) => Data.Open?.Set(open);

    internal override void LetGo() => Search.Release();

    internal struct Values
    {
        public Host<ComboboxProps<TItem>> Host;
        public Disclosure? Open;
        public DropdownModel<TItem>? List;
        public State<bool> Filtering;
        public NodeRef Text;
        public int Selected;
    }
}
