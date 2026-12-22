using System.Runtime.CompilerServices;
using Tralys.Ui.Fonts;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

[FramePath]
internal static class PickerParts
{
    public const float MaxDropdownHeight = 400f;
    public const string NoResults = "No results";

    public static float ListHeight(
        ScrollHandle scroll,
        float estimate,
        float header = 0f,
        float least = 0f
    )
    {
        var extent = (float)scroll.Extent.Height;
        var most = MaxDropdownHeight - Overlay.Frame.ListChrome - header;
        return Math.Clamp(extent > 0f ? extent : estimate, least, most);
    }

    public static void RowContent(
        this Ui ui,
        TextValue text,
        Slot content,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        if (text.IsNull)
            content.Render(ui);
        else
            ui.Text(
                text,
                grow: 1f,
                trimming: TextTrimming.CharacterEllipsis,
                file: file,
                line: line
            );
    }

    public static void PickerSearch<TItem>(
        this Ui ui,
        DropdownModel<TItem> model,
        ComponentSize size,
        Handler<KeyEvent> onKeyDown,
        NodeRef text = default,
        float grow = 0f,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using (
            ui.Box(
                direction: Direction.Column,
                onKeyDown: onKeyDown,
                grow: grow,
                key: key,
                file: file,
                line: line
            )
        )
        {
            model.Query.Set(model.Matches.Query);
            ui.SearchInput(
                text: model.Query,
                onEdit: model.Typed,
                onClear: model.Typed,
                placeholder: "Search…",
                variant: FieldVariant.Flush,
                size: size,
                autoFocus: true,
                nodeRef: text
            );
        }
    }

    public static Scope PickerDropdown(
        this Ui ui,
        NodeRef field,
        float minWidth,
        Callback onDismiss,
        PlacementMode? placement = null,
        bool closesOnBlur = true,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    ) =>
        ui.Positioner(
            anchor: field,
            placement: placement,
            matchAnchorWidth: true,
            restoreFocus: true,
            dismissOn: closesOnBlur
                ? Dismiss.Escape | Dismiss.OutsidePress | Dismiss.FocusOutside
                : Dismiss.Escape | Dismiss.OutsidePress,
            dismissExempt: field,
            direction: Direction.Column,
            minWidth: minWidth,
            onDismiss: onDismiss,
            key: key,
            file: file,
            line: line
        );

    /// <summary>The closed box a picker opens from: a muted sublabel, the value in the strong foreground (its text, or
    /// what <paramref name="value"/> draws) or the placeholder, the sublabel and placeholder at the body size whatever
    /// the field's, and a chevron turned while open, on an input's fill and
    /// border, the border lit while open; <paramref name="valueColor"/> colours the value in place of the strong
    /// foreground.</summary>
    public static void PickerBox(
        this Ui ui,
        bool open,
        TextValue text,
        TextValue placeholder,
        TextValue sublabel,
        bool hasArrow,
        FieldVariant variant,
        ComponentSize size,
        Length width,
        Callback onClick,
        NodeRef field,
        Slot value = default,
        Handler<KeyEvent> onKeyDown = default,
        Paint? valueColor = null,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        var t = ui.Theme;
        var m = t.Metrics(size);
        var disabled = ui.IsDisabled;
        var flush = variant == FieldVariant.Flush;
        var palette = t.Field(variant, ui.FieldState);
        var radius = flush ? default : t.Radius(RadiusToken.Md);
        var shownColor =
            valueColor ?? t.Color(disabled ? ColorToken.FgDisabled : ColorToken.FgStrong);
        using (
            ui.Box(
                align: Align.Center,
                width: width,
                minHeight: m.Height,
                padding: m.FieldPaddingX,
                background: palette.Background,
                border: new Border(
                    flush ? new Thickness(0f, 0f, 0f, 1f) : new Thickness(1f),
                    open && !flush ? t.Color(ColorToken.BorderFocus) : palette.Border
                ),
                radius: radius,
                color: palette.Foreground,
                fontSize: m.FontSize,
                fontWeight: t.Weight(WeightToken.Interface),
                cursor: Cursors.Hand,
                onClick: onClick,
                onKeyDown: onKeyDown,
                nodeRef: field,
                key: key,
                file: file,
                line: line
            )
        )
        {
            using (ui.Box(grow: 1f, minWidth: 0f))
            {
                if (!sublabel.IsNull)
                    ui.Text(
                        sublabel,
                        color: t.Color(disabled ? ColorToken.FgDisabled : ColorToken.FgMuted),
                        variant: TextVariant.Body,
                        shrink: 0f,
                        margin: new Thickness(0f, 0f, 4f, 0f)
                    );
                if (!value.IsEmpty)
                    using (
                        ui.Box(
                            align: Align.Center,
                            grow: 1f,
                            minWidth: 0f,
                            overflow: Overflow.Clip,
                            color: shownColor
                        )
                    )
                        value.Render(ui);
                else if (text.IsNull)
                    ui.Text(
                        placeholder,
                        color: t.Color(disabled ? ColorToken.FgDisabled : ColorToken.FgPlaceholder),
                        variant: TextVariant.Body,
                        grow: 1f,
                        trimming: TextTrimming.CharacterEllipsis
                    );
                else
                    ui.Text(
                        text,
                        color: shownColor,
                        grow: 1f,
                        trimming: TextTrimming.CharacterEllipsis
                    );
                if (hasArrow)
                    using (
                        ui.Box(
                            shrink: 0f,
                            alignSelf: AlignSelf.Center,
                            margin: new Thickness(4f, 0f, 0f, 0f)
                        )
                    )
                        ui.Chevron(
                            color: t.Color(disabled ? ColorToken.IconDisabled : ColorToken.Icon),
                            size: m.IconSize,
                            open: open
                        );
            }
            if (ui.IsFocusVisible)
                ui.FocusRing(radius: radius);
        }
    }
}

internal interface IDropdownRows
{
    [FramePath]
    void Focused(UiKey key, bool focused);
}

internal readonly record struct DropdownSpot(IDropdownRows? Rows, UiKey Key, bool Targeted);

internal readonly record struct DropdownRow<TItem>(
    Slot<TItem> Item,
    Slot<TItem> Card,
    KeyOf<TItem> Key,
    Query<TItem, TextValue> Text,
    Query<TItem, bool> Disabled,
    UiKey Target
);

[FramePath]
internal sealed class DropdownModel<TItem>
    : UiModel<DropdownModel<TItem>.Values>,
        IItemsSourceListener,
        INavigableRows<TItem>,
        IDropdownRows
{
    internal static readonly ContextKey<DropdownRow<TItem>> Rows = new("Dropdown.Rows", default);

    internal readonly TextMatches<TItem> Matches = new();
    internal readonly ObservableText Query = new(pooled: true);

    internal Callback Typed => Callback.Of(this, static m => m.Search(m.Query.Span));

    internal IItemsSource<TItem>? Listed =>
        Data.Searches ? Matches : Data.Items.Source as IItemsSource<TItem>;

    internal UiKey Lit => Data.Lit;

    internal UiKey Target => Data.Target;

    internal void Bind(
        State<int> changes,
        IItemsSource<TItem> items,
        KeyOf<TItem> itemKey,
        Query<TItem, TextValue> itemText,
        Query<TItem, bool> itemDisabled,
        bool searches,
        bool focuses
    )
    {
        ref var d = ref Data;
        d.Changes = changes;
        d.Key = itemKey;
        d.Disabled = itemDisabled;
        d.Focuses = focuses;
        d.Switched = d.Items.Switch(items, this) && !searches;
        if (searches)
            Matches.Bind(items, itemText);
        else if (d.Searches)
            Matches.Release();
        d.Searches = searches;
    }

    internal void Follow(bool open, UiKey value, bool lights = true)
    {
        ref var d = ref Data;
        if (!open)
        {
            Forget();
            d.WasOpen = false;
            return;
        }
        if (!d.WasOpen && lights && !d.Aim.Pending && !d.Lit.IsKeyed && !d.Target.IsKeyed)
            AimAt(value, near: 0, step: 1);
        d.WasOpen = true;
        KeepLit();
        Land();
        // Left pending, it would take the focus from the search as soon as a row matched.
        if (d.Focuses && d.Searches)
            d.Aim = default;
        d.Switched = false;
    }

    internal void Forget()
    {
        ref var d = ref Data;
        d.Lit = default;
        d.Target = default;
        d.LitAt = -1;
        d.RevealAt = null;
        d.Aim = default;
        if (d.Searches)
            Matches.Match("");
    }

    internal void Scrolls(ScrollHandle scroll)
    {
        ref var d = ref Data;
        d.Scroll = scroll;
        if (d.RevealAt is { } index)
            scroll.ScrollToShown(index);
        d.RevealAt = null;
    }

    internal void Open(UiKey value, bool fromEnd = false)
    {
        Forget();
        AimAt(value, near: fromEnd ? int.MaxValue : 0, step: fromEnd ? -1 : 1);
        Land();
        Changed();
    }

    internal void Search(ReadOnlySpan<char> query)
    {
        ref var d = ref Data;
        Matches.Match(query);
        d.Lit = default;
        d.Target = default;
        if (!d.Focuses)
        {
            AimAt(default, near: 0, step: 1);
            Land();
        }
        Reveal(0);
        Changed();
    }

    internal void Light(int index)
    {
        if (Listed is not { } listed)
            return;
        Reveal(index);
        if (KeyAt(listed, index) == Data.Lit)
            return;
        LightAt(listed, index);
        Changed();
    }

    internal void Light(UiKey key)
    {
        if (key == Data.Lit)
            return;
        Data.Lit = key;
        Changed();
    }

    internal int LitIndex()
    {
        ref var d = ref Data;
        var at = Listed is { } listed ? IndexOf(listed, d.Lit, d.LitAt) : -1;
        if (at >= 0)
            d.LitAt = at;
        return at;
    }

    internal int IndexOf(IItemsSource<TItem> source, UiKey key, int hint = -1) =>
        source.IndexOfKey(key, Data.Key, hint);

    internal int Navigable(IItemsSource<TItem> source, int index, int step)
    {
        for (var count = source.Count; index >= 0 && index < count; index += step)
        {
            if (Enabled(source.ItemAt(index)))
                return index;
        }
        return -1;
    }

    internal bool Enabled(TItem item) => item is not null && !Data.Disabled.Disables(item);

    bool INavigableRows<TItem>.Navigable(TItem item, int index) => Enabled(item);

    // A row whose item went or was disabled loses the focus too, and stays the lit one until another is found for it.
    void IDropdownRows.Focused(UiKey key, bool focused)
    {
        ref var d = ref Data;
        if (focused)
        {
            d.Lit = key;
            d.Aim = default;
            LitIndex();
            if (!d.Target.IsKeyed)
                return;
            d.Target = default;
        }
        else if (key != d.Lit)
            return;
        else if (Holds(key))
        {
            d.Lit = default;
            return;
        }
        Changed();
    }

    public void OnItemsChanged(IItemsSource source, in ItemsChange change) => Changed();

    void AimAt(UiKey key, int near, int step)
    {
        ref var d = ref Data;
        d.Lit = default;
        d.Target = default;
        d.Aim = new Aiming(true, key, near, step);
    }

    void KeepLit()
    {
        ref var d = ref Data;
        var key = d.Lit.IsKeyed ? d.Lit : d.Target;
        if (key.IsKeyed && !Holds(key))
            AimAt(key, Math.Max(0, d.LitAt), step: 1);
    }

    bool Holds(UiKey key)
    {
        if (Listed is not { } listed)
            return false;
        var at = IndexOf(listed, key, Data.LitAt);
        if (at < 0 || !Enabled(listed.ItemAt(at)))
            return false;
        Data.LitAt = at;
        return true;
    }

    void Land()
    {
        ref var d = ref Data;
        if (!d.Aim.Pending || Listed is not { Count: > 0 } listed)
            return;
        var aim = d.Aim;
        var at = IndexOf(listed, aim.Key);
        if (at < 0 || !Enabled(listed.ItemAt(at)))
        {
            var near = Math.Min(aim.Near, listed.Count - 1);
            at = Navigable(listed, near, aim.Step);
            if (at < 0)
                at = Navigable(listed, near - aim.Step, -aim.Step);
        }
        if (at < 0)
            return;
        LightAt(listed, at);
        Reveal(at);
    }

    void LightAt(IItemsSource<TItem> listed, int index)
    {
        ref var d = ref Data;
        var key = KeyAt(listed, index);
        d.Aim = default;
        d.LitAt = index;
        if (d.Focuses)
            d.Target = key;
        else
            d.Lit = key;
    }

    UiKey KeyAt(IItemsSource<TItem> listed, int index) => Data.Key.Read(listed.ItemAt(index));

    void Reveal(int index)
    {
        ref var d = ref Data;
        // The popup's list forgets where it was to scroll as it takes other items, so it is told once it has them.
        if (d.Scroll.IsNone || d.Switched)
            d.RevealAt = index;
        else
            d.Scroll.ScrollToShown(index);
    }

    void Changed() => Data.Changes.Value = Data.Changes.Peek + 1;

    internal override void LetGo()
    {
        Data.Items.Switch(null, this);
        Matches.Release();
        Query.Release();
    }

    internal readonly record struct Aiming(bool Pending, UiKey Key, int Near, int Step);

    internal struct Values
    {
        public State<int> Changes;
        public ItemsSubscription Items;
        public KeyOf<TItem> Key;
        public Query<TItem, bool> Disabled;
        public bool Searches;
        public bool Focuses;
        public ScrollHandle Scroll;
        public UiKey Lit;
        public UiKey Target;
        public int LitAt;
        public int? RevealAt;
        public Aiming Aim;
        public bool Switched;
        public bool WasOpen;
    }
}

internal readonly record struct DropdownPopupProps<TItem>
{
    public required DropdownModel<TItem> Model { get; init; }

    public required IItemsSource<TItem> Items { get; init; }

    public int Count { get; init; }

    public Slot<TItem> Template { get; init; }

    public ComponentSize Size { get; init; }

    public int Columns { get; init; }

    public bool RealizeAll { get; init; }

    public int MostRows { get; init; }

    public NodeRef Search { get; init; }

    public Handler<KeyEvent> OnSearchKey { get; init; }

    public bool SaysEmpty { get; init; }

    public Handler<KeyEvent> OnKeyDown { get; init; }

    public Navigation TabNavigation { get; init; }

    public Navigation ArrowNavigation { get; init; }

    public int TabIndex { get; init; }

    public Query<TItem, TextValue> Typeahead { get; init; }

    public SelectionMode SelectionMode { get; init; }

    public ISelection? Selection { get; init; }

    public Callback<SelectionChange> OnSelectionChange { get; init; }
}

internal sealed partial class DropdownPopup<TItem> : Component<DropdownPopupProps<TItem>>
{
    protected override void Render(Ui ui, in DropdownPopupProps<TItem> p)
    {
        var model = p.Model;
        var rowHeight = ui.Theme.Metrics(p.Size).Height;
        var searches = !p.OnSearchKey.IsEmpty;
        var scroll = ui.ScrollHandle();
        var columns = Math.Max(1, p.Columns);
        var lines = (p.Count + columns - 1) / columns;
        var height =
            p.MostRows > 0
                ? Math.Min(lines, p.MostRows) * rowHeight
                : PickerParts.ListHeight(scroll, lines * rowHeight, searches ? rowHeight : 0f);
        using (
            ui.Box(
                direction: Direction.Column,
                tabNavigation: p.TabNavigation,
                arrowNavigation: p.ArrowNavigation,
                onKeyDown: p.OnKeyDown
            )
        )
        using (ui.OverlayFrame(size: p.Size))
        {
            if (searches)
                ui.PickerSearch(
                    model: model,
                    size: p.Size,
                    onKeyDown: p.OnSearchKey,
                    text: p.Search
                );
            if (p.Count == 0 && (p.SaysEmpty || (searches && model.Matches.Query.Length > 0)))
                ui.EmptyState(text: PickerParts.NoResults);
            else
                using (ui.Box(direction: Direction.Column, height: height))
                {
                    ui.VirtualList(
                        items: p.Items,
                        itemKey: ui.Use(DropdownModel<TItem>.Rows).Key,
                        item: p.Template,
                        rowHeight: p.MostRows > 0 ? rowHeight : 0f,
                        fixedRowHeight: p.MostRows > 0,
                        columns: columns,
                        gutter: ListBarParts.Gutter,
                        scroll: scroll,
                        realizeAll: p.RealizeAll,
                        selectionMode: p.SelectionMode,
                        selection: p.Selection,
                        onSelectionChange: p.OnSelectionChange,
                        typeahead: p.Typeahead,
                        itemDisabled: ui.Use(DropdownModel<TItem>.Rows).Disabled,
                        tabIndex: p.TabIndex,
                        grow: 1f
                    );
                    ui.ListBar(scroll: scroll, visibility: ScrollbarVisibility.Auto);
                }
        }
        model.Scrolls(scroll);
    }
}
