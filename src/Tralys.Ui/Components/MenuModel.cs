using System.Diagnostics.CodeAnalysis;

namespace Tralys.Ui.Components;

[FramePath]
internal sealed class MenuLevel : UiModel<MenuLevel.Values>
{
    internal static readonly TimeSpan HoverDelay = TimeSpan.FromMilliseconds(400);

    RovingList<MenuEntry> _rows;

    internal Handler<KeyEvent> KeyDown =>
        Handler<KeyEvent>.Of(this, static (l, ref e) => l.Pressed(ref e));

    internal Callback CloseAll => Callback.Of(this, static l => l.Root.Close());

    internal MenuLevel? Parent => Data.Parent;

    internal MenuEntry? Header => Data.Header;

    internal bool IsBar => Data.IsBar;

    MenuLevel Root
    {
        get
        {
            var level = this;
            while (level.Data.Parent is { } parent)
                level = parent;
            return level;
        }
    }

    [MemberNotNullWhen(true, nameof(Parent))]
    bool InDropdown => Parent is { IsBar: true };

    internal void Bind(MenuLevel? parent, MenuEntry? header, Callback onClose, bool isBar)
    {
        ref var d = ref Data;
        d.Parent = parent;
        d.OnClose = onClose;
        d.IsBar = isBar;
        if (!ReferenceEquals(d.Header, header))
        {
            if (d.Header is { } old && ReferenceEquals(old.Child, this))
                old.Child = null;
            d.Header = header;
        }
        if (header is not null)
            header.Child = this;
    }

    internal void Register(MenuEntry entry) => _rows.Add(entry);

    internal void Unregister(MenuEntry entry)
    {
        _rows.Remove(entry);
        if (ReferenceEquals(Data.Hovered, entry))
            Data.Hovered = null;
        if (ReferenceEquals(Data.PendingHeader, entry))
            Data.PendingHeader = null;
        if (ReferenceEquals(Data.OpenRow.Peek, entry))
            Data.OpenRow.Value = null;
        RefreshReserve();
    }

    internal void RefreshReserve()
    {
        if (Data.Reserve.IsNone)
            return;
        var any = false;
        for (var i = 0; i < _rows.Count && !any; i++)
            any = _rows[i].WantsIcon;
        Data.Reserve.Value = any;
    }

    internal bool IsOpen(MenuEntry entry) => ReferenceEquals(Data.OpenRow.Value, entry);

    internal bool IsOpenNow(MenuEntry entry) => ReferenceEquals(Data.OpenRow.Peek, entry);

    internal void SetOpen(MenuEntry? entry)
    {
        var openRow = Data.OpenRow;
        if (openRow.IsNone)
            return;
        var was = openRow.Peek;
        if (ReferenceEquals(was, entry))
            return;
        if (
            Data.Hovered is { } hovered
            && (ReferenceEquals(hovered, was) || ReferenceEquals(hovered, entry))
        )
            Data.Hovered = null;
        openRow.Value = entry;
    }

    internal void OpenItemsChanged()
    {
        var changes = Data.Changes;
        changes.Value = changes.Peek + 1;
    }

    internal void Open(MenuEntry entry, bool focusFirst)
    {
        if (!entry.HasItems)
            return;
        if (IsOpenNow(entry))
        {
            if (focusFirst)
                entry.Child?.FocusFirstRow();
            return;
        }
        entry.FocusFirstOnOpen = focusFirst;
        SetOpen(entry);
    }

    void Close()
    {
        if (IsBar)
            SetOpen(null);
        else
            Data.OnClose.Invoke();
    }

    internal void Shown()
    {
        if (Data.FocusFirst)
            FocusFirstRow();
        else if (Data.TakesFocus)
            Data.Panel.Focus();
    }

    // A header asked to take the focus while the dropdown holds it would wait for the dropdown to give it back.
    internal void CloseTo(MenuEntry? header, bool visible)
    {
        Data.PendingHeader = header;
        Data.PendingVisible = visible;
        SetOpen(null);
        Data.Closed.Value++;
    }

    internal void DropdownClosed()
    {
        if (Data.PendingHeader is not { } header)
            return;
        Data.PendingHeader = null;
        header.Ref.Focus(visible: Data.PendingVisible);
    }

    internal void FocusFirstRow()
    {
        _rows.Order();
        Focus(Step(0, 1));
    }

    static void Focus(MenuEntry? entry)
    {
        if (entry is null)
            return;
        entry.Ref.Focus(visible: true);
        entry.Ref.ScrollIntoView();
    }

    internal void Hovered(MenuEntry entry)
    {
        if (IsBar)
        {
            if (Data.OpenRow.Peek is { } open && !ReferenceEquals(open, entry))
                Switch(entry, focusFirst: false, keys: false);
            return;
        }
        entry.Ref.Focus();
        ref var d = ref Data;
        if (d.Panel.Node?.View is not { } view)
            return;
        d.Hovered = entry;
        d.Due = view.Context.Now + HoverDelay;
        d.Tick.Post(view.Context, d.Due, Tick);
    }

    Callback Tick => Callback.Of(this, static l => l.Ticked());

    void Ticked()
    {
        ref var d = ref Data;
        if (d.Panel.Node?.View is not { } view || !d.Tick.Take(view.Context))
            return;
        if (d.Hovered is not { } entry)
            return;
        if (view.Context.Now < d.Due)
        {
            d.Tick.Post(view.Context, d.Due, Tick);
            return;
        }
        d.Hovered = null;
        if (
            entry.Ref.Node is not { } node
            || (node.States & InputStates.Hovered) == 0
            || (node.States & InputStates.Disabled) != 0
        )
            return;
        entry.FocusFirstOnOpen = false;
        SetOpen(entry.HasItems ? entry : null);
    }

    internal void HeaderPressed(MenuEntry entry)
    {
        if (IsOpenNow(entry))
        {
            CloseTo(entry, visible: false);
            return;
        }
        Switch(entry, focusFirst: false, keys: false);
    }

    void Switch(MenuEntry entry, bool focusFirst, bool keys)
    {
        if (!entry.HasItems)
        {
            CloseTo(entry, visible: keys);
            return;
        }
        Open(entry, focusFirst);
    }

    void Move(MenuEntry? from, int step)
    {
        _rows.Order();
        var at = _rows.IndexOf(from);
        if (Step(at + step, step) is not { } target)
            return;
        if (Data.OpenRow.Peek is not null)
            Switch(target, focusFirst: true, keys: true);
        else
            target.Ref.Focus(visible: true);
    }

    void Pressed(ref KeyEvent e)
    {
        if ((e.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Gui)) != 0)
            return;
        _rows.Order();
        var focused = _rows.Focused();
        if (IsBar)
        {
            if (focused is not null && BarKey(focused, e.Key))
                e.Take();
            return;
        }
        if (focused is null && !PanelFocused())
        {
            if (e.Key == Key.Right && InDropdown)
            {
                Parent.Move(Header, 1);
                e.Take();
            }
            return;
        }
        if (MenuKey(focused, e.Key))
            e.Take();
    }

    bool BarKey(MenuEntry focused, Key key)
    {
        switch (key)
        {
            case Key.Right or Key.Left:
                Move(focused, key == Key.Right ? 1 : -1);
                return true;
            case Key.Down
            or Key.Enter
            or Key.Space
                when focused.HasItems && RovingList<MenuEntry>.Eligible(focused, Data.Panel.Node):
                Switch(focused, focusFirst: true, keys: true);
                return true;
            case Key.Down:
                return true;
            default:
                return false;
        }
    }

    bool MenuKey(MenuEntry? focused, Key key)
    {
        var at = focused is null ? -1 : _rows.IndexOf(focused);
        switch (key)
        {
            case Key.Down:
                Focus(Step(at + 1, 1));
                return true;
            case Key.Up:
                Focus(Step((at < 0 ? _rows.Count : at) - 1, -1));
                return true;
            case Key.Home:
                Focus(Step(0, 1));
                return true;
            case Key.End:
                Focus(Step(_rows.Count - 1, -1));
                return true;
            case Key.Right
            or Key.Enter
            or Key.Space
                when focused is { HasItems: true }
                    && RovingList<MenuEntry>.Eligible(focused, Data.Panel.Node):
                Open(focused, focusFirst: true);
                return true;
            case Key.Right when InDropdown:
                Parent.Move(Header, 1);
                return true;
            case Key.Left when focused is not null && IsOpenNow(focused):
                SetOpen(null);
                return true;
            case Key.Left when InDropdown:
                Parent.Move(Header, -1);
                return true;
            case Key.Left when Parent is not null:
                Header?.Ref.Focus(visible: true);
                Parent.SetOpen(null);
                return true;
            case Key.Escape when InDropdown && Data.OpenRow.Peek is null:
                Parent.CloseTo(Header, visible: true);
                return true;
            case Key.Left or Key.Right when Parent is null:
                return true;
            default:
                return false;
        }
    }

    bool PanelFocused() =>
        Data.Panel.Node is { } panel && (panel.States & InputStates.Focused) != 0;

    MenuEntry? Step(int from, int step) =>
        _rows.Step(from, step, wraps: true, Data.Panel.Node) is >= 0 and var at ? _rows[at] : null;

    protected override void Reset()
    {
        if (Data.Header is { } header && ReferenceEquals(header.Child, this))
            header.Child = null;
        _rows.Release();
    }

    internal struct Values
    {
        public MenuLevel? Parent;
        public MenuEntry? Header;
        public Callback OnClose;
        public bool IsBar;
        public State<MenuEntry?> OpenRow;
        public State<int> Changes;
        public State<bool> Reserve;
        public NodeRef Panel;
        public bool FocusFirst;
        public bool TakesFocus;
        public State<int> Closed;
        public MenuEntry? Hovered;
        public MenuEntry? PendingHeader;
        public bool PendingVisible;
        public TimeSpan Due;
        public DueTick Tick;
    }
}

[FramePath]
internal sealed class MenuEntry : UiModel<MenuEntry.Values>, IRoving, IHoverDelayed
{
    internal Callback Click => Callback.Of(this, static m => m.Clicked());

    internal Callback CloseSubmenu =>
        Callback.Of(
            this,
            static m =>
            {
                if (m.Level is { } level && level.IsOpenNow(m))
                    level.SetOpen(null);
            }
        );

    internal Handler<PointerEvent> PointerMove =>
        Handler<PointerEvent>.Of(this, static (m, ref e) => m.Moved(ref e));

    internal Callback<bool> HoverChange =>
        Callback<bool>.Of(
            this,
            static (m, hovered) =>
            {
                if (!hovered)
                    m.Data.Rested = false;
            }
        );

    internal Handler<PointerEvent> HeaderPress =>
        Handler<PointerEvent>.Of(this, static (m, ref e) => m.HeaderPressed(ref e));

    internal NodeRef Ref => Data.Ref;

    NodeRef IRoving.Ref => Data.Ref;

    internal Host<MenuItemProps> Host => Data.Host;

    internal MenuLevel? Child
    {
        get => Data.Child;
        set => Data.Child = value;
    }

    internal bool FocusFirstOnOpen
    {
        get => Data.FocusFirstOnOpen;
        set => Data.FocusFirstOnOpen = value;
    }

    internal bool HasItems => Data.HasItems;

    TimeSpan IHoverDelayed.HoverDelay =>
        HasItems && Level is { IsBar: false } ? MenuLevel.HoverDelay : TimeSpan.Zero;

    internal bool WantsIcon => Data.WantsIcon;

    internal bool IsOpen => Level is { } level && level.IsOpen(this);

    MenuLevel? Level => Data.Level.Item;

    internal void Bind(MenuLevel? level, Host<MenuItemProps> host, NodeRef node)
    {
        ref var d = ref Data;
        d.Host = host;
        d.Ref = node;
        if (level is null || d.Level.Is(level))
            return;
        d.Level.Item?.Unregister(this);
        d.Level = new Held<MenuLevel>(level);
        level.Register(this);
    }

    internal void Update(Slot items, bool wantsIcon)
    {
        ref var d = ref Data;
        var hasItems = !items.IsEmpty;
        var changed = items != d.Items;
        d.Items = items;
        d.HasItems = hasItems;
        if (Level is { } level && level.IsOpenNow(this))
        {
            if (!hasItems)
                level.SetOpen(null);
            else if (changed)
                level.OpenItemsChanged();
        }
        if (wantsIcon == d.WantsIcon)
            return;
        d.WantsIcon = wantsIcon;
        Level?.RefreshReserve();
    }

    void Clicked()
    {
        if (HasItems)
        {
            if (Level is { IsBar: false } level)
                level.Open(this, focusFirst: false);
            return;
        }
        Activate();
    }

    internal void Activate()
    {
        var p = Data.Host.Props;
        if (!p.OnClick.CanRun)
            return;
        if (p.Checkable)
            p.OnCheckedChange.Invoke(!p.Checked);
        p.OnClick.Invoke();
        if (!p.StaysOpen)
            Level?.CloseAll.Invoke();
    }

    void Moved(ref PointerEvent e)
    {
        if (Data.Rested || e.Pointer.Kind == PointerKind.Touch || Level is not { } level)
            return;
        Data.Rested = true;
        level.Hovered(this);
    }

    void HeaderPressed(ref PointerEvent e)
    {
        if (e.Pointer.Kind == PointerKind.Mouse && e.Button != MouseButton.Left)
            return;
        e.PreventDefault();
        Level?.HeaderPressed(this);
    }

    protected override void Reset() => Level?.Unregister(this);

    internal struct Values
    {
        public Held<MenuLevel> Level;
        public Host<MenuItemProps> Host;
        public NodeRef Ref;
        public Slot Items;
        public MenuLevel? Child;
        public bool FocusFirstOnOpen;
        public bool HasItems;
        public bool WantsIcon;
        public bool Rested;
    }
}
