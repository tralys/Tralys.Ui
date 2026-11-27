using System.Diagnostics.CodeAnalysis;

namespace Tralys.Ui.Components;

[FramePath]
internal sealed class MenuLevel : UiModel<MenuLevel.Values>
{
    static readonly TimeSpan HoverDelay = TimeSpan.FromMilliseconds(400);

    readonly List<MenuEntry> _rows = [];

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

    internal void Shown(UiView view)
    {
        Data.View = view;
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
        Order();
        Focus(Step(-1, 1));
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
        if (Data.View is not { } view)
            return;
        Data.Hovered = entry;
        Data.Due = view.Context.Now + HoverDelay;
        Tick(view);
    }

    void Tick(UiView view)
    {
        if (Data.Ticking)
            return;
        Data.Ticking = true;
        view.Context.Dispatcher.Post(Callback.Of(this, static l => l.Ticked()));
    }

    void Ticked()
    {
        Data.Ticking = false;
        if (Data.Hovered is not { } entry || Data.View is not { } view)
            return;
        if (view.Context.Now < Data.Due)
        {
            Tick(view);
            return;
        }
        Data.Hovered = null;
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
        if (IsOpenNow(entry))
        {
            if (focusFirst)
                entry.Child?.FocusFirstRow();
            return;
        }
        entry.FocusFirstOnOpen = focusFirst;
        SetOpen(entry);
    }

    void Move(MenuEntry? from, int step)
    {
        Order();
        var at = IndexOf(from);
        if (Step(at, step) is not { } target)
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
        Order();
        var focused = FocusedRow();
        if (IsBar)
        {
            if (focused is not null && BarKey(focused, e.Key))
                Take(ref e);
            return;
        }
        if (focused is null && !PanelFocused())
        {
            if (e.Key == Key.Right && InDropdown)
            {
                Parent.Move(Header, 1);
                Take(ref e);
            }
            return;
        }
        if (MenuKey(focused, e.Key))
            Take(ref e);
    }

    bool BarKey(MenuEntry focused, Key key)
    {
        switch (key)
        {
            case Key.Right or Key.Left:
                Move(focused, key == Key.Right ? 1 : -1);
                return true;
            case Key.Down or Key.Enter or Key.Space when focused.HasItems && Eligible(focused):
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
        var at = focused is null ? -1 : IndexOf(focused);
        switch (key)
        {
            case Key.Down:
                Focus(Step(at, 1));
                return true;
            case Key.Up:
                Focus(Step(at < 0 ? _rows.Count : at, -1));
                return true;
            case Key.Home:
                Focus(Step(-1, 1));
                return true;
            case Key.End:
                Focus(Step(_rows.Count, -1));
                return true;
            case Key.Right
            or Key.Enter
            or Key.Space when focused is { HasItems: true } && Eligible(focused):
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

    static void Take(ref KeyEvent e)
    {
        e.PreventDefault();
        e.StopPropagation();
    }

    MenuEntry? FocusedRow()
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Ref.Node is { } node && (node.States & InputStates.Focused) != 0)
                return _rows[i];
        }
        return null;
    }

    bool PanelFocused() =>
        Data.Panel.Node is { } panel && (panel.States & InputStates.Focused) != 0;

    MenuEntry? Step(int from, int step)
    {
        var count = _rows.Count;
        for (var n = 1; n <= count; n++)
        {
            var i = ((from + step * n) % count + count) % count;
            if (Eligible(_rows[i]))
                return _rows[i];
        }
        return null;
    }

    bool Eligible(MenuEntry entry)
    {
        if (entry.Ref.Node is not { Parent: not null } node)
            return false;
        if ((node.States & InputStates.Disabled) != 0)
            return false;
        for (var at = node; at is not null && !ReferenceEquals(at, Data.Panel.Node); at = at.Parent)
        {
            if (at.Placement.Hidden || at.Placement.Collapsed)
                return false;
        }
        return true;
    }

    int IndexOf(MenuEntry? entry)
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            if (ReferenceEquals(_rows[i], entry))
                return i;
        }
        return -1;
    }

    void Order()
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Ref.Node is not { Parent: not null })
                return;
        }
        for (var i = 1; i < _rows.Count; i++)
        {
            var row = _rows[i];
            var j = i - 1;
            while (j >= 0 && TreeOrder.Before(row.Ref.Node, _rows[j].Ref.Node))
            {
                _rows[j + 1] = _rows[j];
                j--;
            }
            _rows[j + 1] = row;
        }
    }

    protected override void Reset()
    {
        if (Data.Header is { } header && ReferenceEquals(header.Child, this))
            header.Child = null;
        _rows.Clear();
    }

    internal struct Values
    {
        public MenuLevel? Parent;
        public MenuEntry? Header;
        public Callback OnClose;
        public bool IsBar;
        public State<MenuEntry?> OpenRow;
        public State<bool> Reserve;
        public NodeRef Panel;
        public UiView? View;
        public bool FocusFirst;
        public bool TakesFocus;
        public State<int> Closed;
        public MenuEntry? Hovered;
        public MenuEntry? PendingHeader;
        public bool PendingVisible;
        public TimeSpan Due;
        public bool Ticking;
    }
}

[FramePath]
internal sealed class MenuEntry : UiModel<MenuEntry.Values>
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

    internal void Update(bool hasItems, bool wantsIcon)
    {
        ref var d = ref Data;
        d.HasItems = hasItems;
        if (!hasItems && Level is { } level && level.IsOpenNow(this))
            level.SetOpen(null);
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
        public MenuLevel? Child;
        public bool FocusFirstOnOpen;
        public bool HasItems;
        public bool WantsIcon;
        public bool Rested;
    }
}
