using Tralys.Ui.Components;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Docking;

internal readonly record struct DockTabGroupProps
{
    public DockTabs? Tabs { get; init; }

    // A drag over a floating group can only join its tabs.
    public bool Floating { get; init; }
}

internal readonly record struct DockTabGroupContext(TabGroupEntry? Entry);

/// <summary>A leaf group, framed unless it floats: its tabs over the selected one's panel, the selected tab in the
/// accent only while the group holds the dock's active element. A tool alone in a docked group shows its title as a
/// header with a close button, and a floating group of one shows only its panel, since the window's title bar names
/// and moves it. A press anywhere in it activates its active element, and its tabs reorder, move to another strip, or
/// drag out to dock elsewhere.</summary>
internal sealed class DockTabGroup : Component<DockTabGroupProps>
{
    internal static readonly ContextKey<DockTabGroupContext> Context = new("DockTabGroup", default);

    protected override void Render(Ui ui, in DockTabGroupProps p)
    {
        var c = ui.Use(Dock.Context);
        var groupRef = ui.Ref();
        var entry = ui.Remember(
            (c.Dock, groupRef),
            static d => new TabGroupEntry(d.Dock, d.groupRef)
        );
        entry.Tabs = p.Tabs;
        entry.Floating = p.Floating;
        entry.Sink = c.Sink;
        ui.Provide(Context, new DockTabGroupContext(entry));
        if (p.Tabs is not { } tabs)
            return;
        var t = ui.Theme;
        var elements = tabs.Elements;
        var manager = elements[0].Manager;
        var active = manager?.ActiveTabOf(tabs) ?? elements[0];
        var focused = manager?.ActiveElement is { } current && elements.IndexOf(current) >= 0;
        var alone = elements.Length == 1;
        var header = alone && !p.Floating && active.DockType == DockType.Tool;
        using (
            ui.Box(
                direction: Direction.Column,
                minWidth: 0f,
                minHeight: 0f,
                background: t.Color(ColorToken.Bg),
                border: p.Floating ? default : new Border(1f, t.Color(ColorToken.BorderMuted)),
                radius: p.Floating ? default : t.Radius(RadiusToken.Md),
                overflow: p.Floating ? Overflow.Visible : Overflow.Clip,
                onPointerDown: entry.Press,
                nodeRef: entry.Ref
            )
        )
        {
            if (alone && p.Floating)
            {
                ui.DockPanel(element: active, index: 0, grow: 1f, key: UiKey.Of(active));
                return;
            }
            using (
                ui.Tabs(
                    value: header ? default(UiKey) : active.Id,
                    onValueChange: entry.Select,
                    size: header ? ComponentSize.Sm : null,
                    variant: header ? TabsVariant.Line : TabsVariant.Enclosed,
                    reorderable: true,
                    dragGroup: c.Dock?.Strips,
                    groupKey: tabs.Id.Value,
                    onReorder: entry.Reorder,
                    onTabMove: entry.Move,
                    onTabTearOff: entry.TearOff,
                    onTabDrag: entry.Drag,
                    onTabDragEnd: entry.DragEnd,
                    grow: 1f
                )
            )
            {
                using (ui.TabsList(trailing: header && active.CanClose ? entry.Closer : default))
                {
                    for (var i = 0; i < elements.Length; i++)
                        ui.DockTab(
                            element: elements[i],
                            selected: !header && ReferenceEquals(elements[i], active),
                            header: header,
                            focused: focused,
                            key: UiKey.Of(elements[i])
                        );
                }
                if (header)
                {
                    using (ui.Box(height: 1f, background: t.Color(ColorToken.BorderMuted))) { }
                    ui.DockPanel(element: active, index: 0, grow: 1f, key: UiKey.Of(active));
                }
                else
                    using (ui.TabsPanel(value: active.Id, key: UiKey.Of(active), grow: 1f))
                        ui.DockPanel(element: active, index: elements.IndexOf(active), grow: 1f);
            }
        }
    }
}

internal readonly record struct DockTabProps
{
    public DockElement? Element { get; init; }

    public bool Selected { get; init; }

    /// <summary>Whether the tab is its group's header: the title of a tool alone in a docked group.</summary>
    public bool Header { get; init; }

    /// <summary>Whether its group holds the dock's active element.</summary>
    public bool Focused { get; init; }
}

/// <summary>A tab of a dock's group: its label, its accent muted unless its group is focused, and a menu that closes
/// it, the rest of its group, or all of its group.</summary>
internal sealed class DockTab : Component<DockTabProps>
{
    protected override void Render(Ui ui, in DockTabProps p)
    {
        var group = ui.Use(DockTabGroup.Context).Entry;
        var tab = ui.Remember(static () => new TabEntry());
        tab.Element = p.Element;
        tab.Group = group;
        tab.Selected = p.Selected;
        tab.Header = p.Header;
        tab.Focused = p.Focused;
        if (p.Element is not { } element)
            return;
        using (ui.Box(onPointerDown: tab.Down))
        using (ui.ContextMenu(menu: tab.Menu))
            ui.TabsTab(
                value: element.Id,
                content: tab.Label,
                accent: p.Focused ? null : ui.Theme.Color(ColorToken.BorderMuted)
            );
    }
}

internal readonly record struct DockTabLabelProps
{
    public DockElement? Element { get; init; }

    /// <summary>Whether the tab is hovered, which shows its close button when its element can close.</summary>
    public bool Hovered { get; init; }

    /// <summary>Whether the tab is selected, which shows its close button when its element can close and is not
    /// dirty.</summary>
    public bool Selected { get; init; }

    /// <summary>Whether the label is its group's header, a tool's title alone.</summary>
    public bool Header { get; init; }

    /// <summary>Whether its group holds the dock's active element, which shows a header's title strong.</summary>
    public bool Focused { get; init; }

    public Callback OnClose { get; init; }
}

/// <summary>A tab's title, then a slot that holds the unsaved-changes dot while its element is dirty, until hovered, and
/// otherwise its close button while the tab is selected or hovered and its element can close; a header's title is a
/// muted caption in the interface weight, strong while its group is focused.</summary>
internal sealed class DockTabLabel : Component<DockTabLabelProps>
{
    const float CloseSize = 24f;
    const float Dot = 6f;

    protected override void Render(Ui ui, in DockTabLabelProps p)
    {
        if (p.Element is not { } element)
            return;
        var t = ui.Theme;
        var dirty = element.IsDirty;
        if (p.Header)
        {
            using (ui.Box(align: Align.Center, gap: 6f))
            {
                ui.Text(
                    element.Title,
                    color: t.Color(p.Focused ? ColorToken.FgStrong : ColorToken.FgMuted),
                    fontWeight: t.Weight(WeightToken.Interface),
                    variant: TextVariant.Caption
                );
                if (dirty)
                    Dirty(ui, t);
            }
            return;
        }
        var closable = element.CanClose;
        using (ui.Box(align: Align.Center, gap: 4f))
        {
            ui.Text(element.Title);
            if (!closable && !dirty)
                return;
            using (
                ui.Box(
                    width: CloseSize,
                    height: CloseSize,
                    align: Align.Center,
                    justify: Justify.Center
                )
            )
            {
                if (closable && (p.Hovered || (p.Selected && !dirty)))
                    ui.IconButton(
                        icon: IconGlyph.Of(IconRole.X),
                        size: ComponentSize.Xs,
                        scheme: ColorScheme.Secondary,
                        variant: ComponentVariant.Ghost,
                        onClick: p.OnClose
                    );
                else if (dirty)
                    Dirty(ui, t);
            }
        }
    }

    [FramePath]
    static void Dirty(
        Ui ui,
        UiTheme t,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        using (
            ui.Box(
                width: Dot,
                height: Dot,
                radius: Dot / 2f,
                background: t.Color(ColorToken.Fg),
                file: file,
                line: line
            )
        ) { }
    }
}

internal readonly record struct DockPanelProps
{
    public DockElement? Element { get; init; }

    public int Index { get; init; }
}

/// <summary>The selected element's panel, drawn by the dock's content slot, inset when the element is a tool.</summary>
internal sealed class DockPanel : Component<DockPanelProps>
{
    protected override void Render(Ui ui, in DockPanelProps p)
    {
        var c = ui.Use(Dock.Context);
        if (p.Element is not { } element)
            return;
        using (
            ui.Box(
                direction: Direction.Column,
                minWidth: 0f,
                minHeight: 0f,
                padding: element.DockType == DockType.Tool ? 8f : 0f
            )
        )
            c.Content.Render(ui, element, p.Index);
    }
}

[FramePath]
internal sealed class TabGroupEntry : IDisposable
{
    internal readonly Callback<UiKey> Select;
    internal readonly Handler<PointerEvent> Press;
    internal readonly Callback<TabReorder> Reorder;
    internal readonly Callback<TabMove> Move;
    internal readonly Callback<TabTearOff> TearOff;
    internal readonly Callback<TabDrag> Drag;
    internal readonly Callback<UiKey> DragEnd;
    internal readonly Slot Closer;
    internal readonly NodeRef Ref;
    readonly DockModel? _dock;
    internal DockTabs? Tabs;
    internal bool Floating;
    internal IDockDragSink? Sink;
    internal DockElement? Pressed;
    bool _dragging;

    public TabGroupEntry(DockModel? dock, NodeRef groupRef)
    {
        _dock = dock;
        Ref = groupRef;
        dock?.Groups.Add(this);
        Select = Callback<UiKey>.Of(this, static (g, key) => g.Selected(key));
        Press = Handler<PointerEvent>.Of(this, static (g, ref e) => g.Pressing());
        Reorder = Callback<TabReorder>.Of(this, static (g, r) => g.Reordered(r));
        Move = Callback<TabMove>.Of(this, static (g, m) => g.Moved(m));
        TearOff = Callback<TabTearOff>.Of(this, static (g, t) => g.TornOff(t));
        Drag = Callback<TabDrag>.Of(this, static (g, d) => g.Dragged(d));
        DragEnd = Callback<UiKey>.Of(this, static (g, _) => g.EndDrag());
        Closer = Slot.Of(
            this,
            static (ui, g) =>
            {
                using (ui.Box(tabNavigation: Navigation.None))
                    ui.IconButton(
                        icon: IconGlyph.Of(IconRole.X),
                        size: ComponentSize.Xs,
                        scheme: ColorScheme.Secondary,
                        variant: ComponentVariant.Ghost,
                        onClick: Callback.Of(g, static entry => entry.CloseShown()),
                        margin: new Thickness(0f, 0f, 2f, 0f)
                    );
            }
        );
    }

    void CloseShown()
    {
        if (Shown is { Manager: { } manager } shown)
            manager.Close(shown);
    }

    // A drop can unmount this group, and then the strip's end of the drag reaches no one.
    public void Dispose()
    {
        EndDrag();
        _dock?.Groups.Remove(this);
    }

    DockElement? Shown =>
        Tabs is { } tabs ? tabs.Elements[0].Manager?.CurrentActiveTab(tabs) : null;

    DockElement? Find(UiKey key)
    {
        if (Tabs is not { } tabs)
            return null;
        foreach (var element in tabs.Elements)
        {
            if (key == element.Id)
                return element;
        }
        return null;
    }

    void Selected(UiKey key)
    {
        if (Find(key) is { Manager: { } manager } element && !ReferenceEquals(Shown, element))
            manager.Activate(element);
    }

    void Pressing()
    {
        var pressed = Pressed;
        Pressed = null;
        if (
            (pressed is null || ReferenceEquals(pressed, Shown))
            && Shown is { Manager: { } manager } active
        )
            manager.Activate(active);
    }

    void Reordered(TabReorder reorder)
    {
        if (Find(reorder.Value) is { Manager: { } manager } element)
            manager.MoveTab(element, reorder.To);
    }

    void Moved(TabMove move)
    {
        if (
            Find(move.Value) is not { Manager: { } manager } element
            || _dock?.TabsOf(move.Target) is not { } target
        )
            return;

        manager.Drop(
            [element],
            element,
            move.Gap,
            (target.Id, move.Gap),
            static (edit, first, at) => edit.Insert(first, at.Id, at.Gap)
        );
    }

    void Dragged(TabDrag drag)
    {
        if (!_dragging)
        {
            if (Find(drag.Value) is not { } element)
                return;
            _dragging = true;
            Sink?.DragStarted(false, element, drag.Position, default);
        }
        Sink?.DragMoved(false, drag.Position, drag.Over is not null);
    }

    void TornOff(TabTearOff tearOff)
    {
        if (Find(tearOff.Value) is { } element)
            Sink?.Dropped(false, element, tearOff.Position);
    }

    void EndDrag()
    {
        if (!_dragging)
            return;

        _dragging = false;
        Sink?.DragEnded();
    }
}

[FramePath]
internal sealed class TabEntry
{
    internal readonly Slot Label;
    internal readonly Slot Menu;
    internal readonly Handler<PointerEvent> Down;
    readonly Callback _close;
    readonly Callback _closeOthers;
    readonly Callback _closeAll;
    internal DockElement? Element;
    internal TabGroupEntry? Group;
    internal bool Selected;
    internal bool Header;
    internal bool Focused;

    public TabEntry()
    {
        _close = Callback.Of(
            this,
            static t =>
            {
                if (t.Element is { Manager: { } manager } element)
                    manager.Close(element);
            }
        );
        _closeOthers = Callback.Of(this, static t => t.CloseWhere(t.Element));
        _closeAll = Callback.Of(this, static t => t.CloseWhere(null));
        Down = Handler<PointerEvent>.Of(this, static (t, ref e) => t.Group?.Pressed = t.Element);
        Label = Slot.Of(
            this,
            static (ui, t) =>
                ui.DockTabLabel(
                    element: t.Element,
                    hovered: ui.IsHovered,
                    selected: t.Selected,
                    header: t.Header,
                    focused: t.Focused,
                    onClose: t._close
                )
        );
        Menu = Slot.Of(
            this,
            static (ui, t) =>
            {
                ui.MenuItem(
                    text: "Close",
                    disabled: t.Element?.CanClose != true,
                    onClick: t._close
                );
                ui.MenuItem(text: "Close Others", onClick: t._closeOthers);
                ui.MenuItem(text: "Close All", onClick: t._closeAll);
            }
        );
    }

    void CloseWhere(DockElement? spared)
    {
        if (Group?.Tabs is not { } tabs || tabs.Elements[0].Manager is not { } manager)
            return;

        var targets = new List<DockElement>(tabs.Elements.Length);
        foreach (var element in tabs.Elements)
        {
            if (!ReferenceEquals(element, spared))
                targets.Add(element);
        }
        manager.Close(targets);
    }
}
