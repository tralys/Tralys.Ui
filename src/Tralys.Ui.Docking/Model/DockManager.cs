using System.Collections.Immutable;
using System.ComponentModel;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui.Docking;

/// <summary>The model of a dock: its registered elements, the <see cref="Layout"/> they dock into, and the shares of its
/// splits and the sizes of its edges, all of which save and load together. Each change is one operation: it builds the
/// whole new layout, checks it, swaps it in, and only then raises what changed, so a handler always reads a whole
/// dock. Its <see cref="Layout"/>, <see cref="ActiveElement"/>, <see cref="PanelSizes"/>,
/// <see cref="FloatingWindows"/>, <see cref="ShareOf"/> and <see cref="ActiveTabOf"/> report their reads, so a component
/// that read one renders again as it changes.</summary>
public sealed class DockManager : IObservable
{
    const int ActiveBit = 0;
    const int SizesBit = 1;
    const int FloatsBit = 2;
    const int LayoutBit = 3;
    const int SharesBit = 4;
    const int TabsBit = 5;

    private readonly ObservableList<DockElement> _elements = [];
    private readonly List<DockElement> _registered = [];
    private readonly Dictionary<string, DockElement> _elementsById = [];
    private readonly IReadOnlyList<FloatingWindow> _floatingView;
    private readonly Dictionary<DockNodeId, float> _shares = [];
    private readonly Dictionary<DockNodeId, DockElement> _activeTabs = [];
    private readonly Queue<Pending> _pending = new();
    private DockLayout _layout = DockLayout.Empty;
    private DockElement? _activeElement;
    private DockPanelSizes _panelSizes;
    private ObserverSet _observers;
    private HeldFault _held;
    private int _nextId;
    private bool _draining;

    ref ObserverSet IObservable.Observers => ref _observers;

    public DockManager() => _floatingView = new Windows(this);

    /// <summary>Every registered element, in registration order. It reports each registration and removal, so a list
    /// over it follows it without allocating.</summary>
    public IReadOnlyObservableList<DockElement> Elements => _elements;

    /// <summary>What the dock shows now. It never changes; each operation swaps in a new one.</summary>
    public DockLayout Layout
    {
        get
        {
            Observation.Read(this, LayoutBit);
            return _layout;
        }
    }

    internal DockLayout Current => _layout;

    internal IReadOnlyList<DockElement> Registered => _registered;

    internal DockElement? CurrentActive => _activeElement;

    internal DockPanelSizes CurrentPanelSizes => _panelSizes;

    /// <summary>The open floating windows, the last opened on top.</summary>
    public IReadOnlyList<FloatingWindow> FloatingWindows
    {
        get
        {
            Observation.Read(this, FloatsBit);
            return _floatingView;
        }
    }

    public DockElement? ActiveElement
    {
        get
        {
            Observation.Read(this, ActiveBit);
            return _activeElement;
        }
    }

    /// <summary>Saved and loaded with the layout, so splitter drags survive a restart.</summary>
    public DockPanelSizes PanelSizes
    {
        get
        {
            Observation.Read(this, SizesBit);
            return _panelSizes;
        }
    }

    public event EventHandler<ActiveElementChangedEventArgs>? ActiveElementChanged;

    /// <summary>Raised once after each operation that changed anything a saved layout records but a floating window's
    /// bounds, which <see cref="FloatingWindow.BoundsChanged"/> reports: a dock, a float, a hide, a tab's reorder or
    /// selection, a resize of a split or an edge region, a close, an unregister, a layout load or a reset.</summary>
    public event EventHandler? LayoutChanged;

    /// <summary>Null closes every element here.</summary>
    public IDockCloseHandler? CloseHandler { get; set; }

    public event EventHandler<FloatingWindowEventArgs>? FloatingWindowAdded;

    /// <summary>Raised when a floating window is closed or emptied.</summary>
    public event EventHandler<FloatingWindowEventArgs>? FloatingWindowRemoved;

    /// <summary>What a root region holds; none while it is empty or for a position that is no root region.</summary>
    public DockNode? Region(DockPosition position) => Layout.Region(position);

    /// <summary>The elements docked in a root region, in the order its groups and tabs show them; for
    /// <see cref="DockPosition.Floating"/>, those in floating windows; for <see cref="DockPosition.None"/>, the hidden
    /// ones.</summary>
    public ImmutableArray<DockElement> ElementsAt(DockPosition position)
    {
        var layout = Layout;
        var found = new List<DockElement>();
        if (position.IsRootRegion())
            DockTree.Collect(layout.Region(position), found);
        else if (position == DockPosition.Floating)
        {
            foreach (var part in layout.Floats)
                DockTree.Collect(part.Tabs, found);
        }
        else
        {
            for (var i = 0; i < _elements.Count; i++)
            {
                if (_elements[i].State == DockState.Hidden)
                    found.Add(_elements[i]);
            }
        }
        return [.. found];
    }

    /// <inheritdoc cref="DockLayout.TabsOf(DockElement)"/>
    public DockTabs? TabsOf(DockElement element) => Layout.TabsOf(element);

    /// <inheritdoc cref="DockLayout.WindowOf(DockElement)"/>
    public FloatingWindow? WindowOf(DockElement element) => Layout.WindowOf(element);

    /// <summary>The tab <paramref name="tabs"/> shows.</summary>
    public DockElement ActiveTabOf(DockTabs tabs)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        Observation.Read(this, TabsBit);
        return CurrentActiveTab(tabs);
    }

    internal DockElement CurrentActiveTab(DockTabs tabs) =>
        DockEdit.ActiveOf(tabs, ChosenTab(tabs.Id));

    internal DockElement? ChosenTab(DockNodeId tabs) =>
        _activeTabs.TryGetValue(tabs, out var chosen) ? chosen : null;

    internal const float EvenShare = 0.5f;

    // Off the ends, as a layout saved with a side of no share loads it split evenly.
    const float MinShare = 0.001f;

    internal static float ClampShare(float share) =>
        float.IsFinite(share) ? Math.Clamp(share, MinShare, 1f - MinShare) : EvenShare;

    /// <summary>The share of <paramref name="split"/>'s room its <see cref="DockSplit.First"/> side takes, 0 to 1.</summary>
    public float ShareOf(DockSplit split)
    {
        ArgumentNullException.ThrowIfNull(split);
        Observation.Read(this, SharesBit);
        return ShareOfCurrent(split);
    }

    internal float ShareOfCurrent(DockSplit split) =>
        _shares.TryGetValue(split.Id, out var share) ? share : EvenShare;

    /// <summary>Gives <paramref name="split"/>'s first side <paramref name="share"/> of its room, clamped to just inside
    /// 0 to 1, so each side keeps some share through a save and load; a split no longer in the layout is left
    /// alone.</summary>
    public void Resize(DockSplit split, float share)
    {
        ArgumentNullException.ThrowIfNull(split);
        if (!_shares.TryGetValue(split.Id, out var was))
            return;
        var clamped = ClampShare(share);
        if (clamped == was)
            return;
        _shares[split.Id] = clamped;
        Notify(SharesBit);
        Queue(new Pending(PendingKind.Layout));
        Drain();
    }

    internal void ResizePanels(DockPanelSizes sizes)
    {
        if (sizes == _panelSizes)
            return;
        _panelSizes = sizes;
        Notify(SizesBit);
        Queue(new Pending(PendingKind.Layout));
        Drain();
    }

    /// <inheritdoc cref="Register(DockElement)"/>
    /// <returns>The element made for <paramref name="source"/>, which a <see cref="DockSource"/>'s
    /// <see cref="DockSource.DockElement"/> then holds.</returns>
    public DockElement Register(IDockSource source, DockType type = DockType.Tool)
    {
        ArgumentNullException.ThrowIfNull(source);

        var element = new DockElement(source.ContentId, source.Title, type)
        {
            Source = source,
            Content = source.Content,
            IsDirty = source.IsDirty,
        };
        Add(element, source as DockSource);
        return element;
    }

    /// <summary>Adds the element to the dock, hidden, unless the last layout loaded placed an element of its ID that
    /// was not registered then: it takes that place, beside the tabs it shared, split off where the layout saved its
    /// group, or hidden there.</summary>
    /// <exception cref="InvalidOperationException">An element with the same ID is registered.</exception>
    public void Register(DockElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        Add(element, null);
    }

    void Add(DockElement element, DockSource? source)
    {
        if (element.Manager is not null || _elementsById.ContainsKey(element.Id))
            throw new InvalidOperationException(
                $"An element with ID '{element.Id}' is already registered."
            );

        _elementsById[element.Id] = element;
        element.Manager = this;
        element.Lifecycle = DockLifecycle.Open;
        _registered.Add(element);
        try
        {
            ChangeElements((_elements, element), static s => s._elements.Add(s.element));
        }
        catch
        {
            _registered.RemoveAt(_registered.Count - 1);
            element.Lifecycle = DockLifecycle.Unregistered;
            element.Manager = null;
            _elementsById.Remove(element.Id);
            throw;
        }
        Queue(new Pending(PendingKind.Property, element, args: DockElement.ManagerArgs));
        var edit = new DockEdit(this);
        Unplaced.Place(edit, element);
        Finish(edit, drain: false);
        if (source is not null)
            Hold((source, element), static s => s.source.Bind(s.element));
        Drain();
    }

    // Kept until each element registers, or the next load or reset forgets them.
    internal SavedPlaces Unplaced { get; set; } = new();

    internal void RequireRegistered(DockElement element)
    {
        if (!ReferenceEquals(GetElement(element.Id), element))
            throw NotRegistered(element);
    }

    static InvalidOperationException NotRegistered(DockElement element) =>
        new($"The element '{element.Id}' is not registered with this dock manager.");

    /// <summary>Takes the element out of the dock and forgets it. One not yet closed closes on the way, so its source's
    /// <see cref="IDockSource.OnClosed"/> runs.</summary>
    /// <returns>False when the element is not registered here.</returns>
    public bool Unregister(DockElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (!ReferenceEquals(GetElement(element.Id), element))
            return false;

        var at = _registered.IndexOf(element);
        ChangeElements((_elements, at), static s => s._elements.RemoveAt(s.at));
        var edit = new DockEdit(this);
        edit.Remove(element);
        if (element.Lifecycle != DockLifecycle.Closed)
            (edit.Closing ??= []).Add(element);
        edit.Announce = LayoutSerializer.SavesHidden(element);
        Finish(edit, drain: false);
        _elementsById.Remove(element.Id);
        _registered.RemoveAt(at);
        element.Manager = null;
        element.Lifecycle = DockLifecycle.Unregistered;
        Queue(new Pending(PendingKind.Property, element, args: DockElement.ManagerArgs));
        if (element.Source is DockSource source)
            Hold(source, static s => s.Bind(null));
        Drain();
        return true;
    }

    /// <summary>One user close of several elements: those the close handler handles go to it in a single request, once
    /// the rest have closed here. True when any closed here.</summary>
    public bool Close(IReadOnlyList<DockElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        HashSet<DockElement>? handled = null;
        for (var i = 0; i < elements.Count; i++)
            Ask(elements[i], ref handled);
        var edit = new DockEdit(this);
        var closedHere = false;
        for (var i = 0; i < elements.Count; i++)
            closedHere |= CloseIn(edit, elements[i], handled, fromWindow: false);
        Finish(edit);
        return closedHere;
    }

    /// <inheritdoc cref="Close(IReadOnlyList{DockElement})"/>
    public bool Close(DockElement element) => Close([element]);

    bool CloseIn(DockEdit edit, DockElement element, HashSet<DockElement>? handled, bool fromWindow)
    {
        if (
            !ReferenceEquals(element.Manager, this)
            || element.Lifecycle == DockLifecycle.Closed
            || edit.Closing?.Contains(element) == true
            || edit.Handed?.Contains(element) == true
        )
            return false;
        if (!element.CanClose)
        {
            if (fromWindow)
                edit.DockIn(element, edit.ShowPosition(element));
            return false;
        }
        if (handled is not null && handled.Contains(element))
        {
            (edit.Handed ??= []).Add(element);
            return false;
        }
        edit.Remove(element);
        if (fromWindow && element.DockType == DockType.Tool)
            return false;
        (edit.Closing ??= []).Add(element);
        return true;
    }

    // Asked before the edit starts, so a handler that changes the dock as it answers has its change kept.
    void Ask(DockElement element, ref HashSet<DockElement>? handled)
    {
        if (
            CloseHandler is { } handler
            && ReferenceEquals(element.Manager, this)
            && element.Lifecycle != DockLifecycle.Closed
            && element.CanClose
            && UserCode.Run((handler, element), static h => h.handler.Handles(h.element), false)
        )
            (handled ??= []).Add(element);
    }

    /// <summary>A user close of every tab in <paramref name="window"/>: a document closes as <see cref="Close(IReadOnlyList{DockElement})"/>
    /// closes it, a tool the close handler takes goes to it, the other tools hide, and an element that cannot close
    /// docks back where <see cref="Show"/> would put it. The window goes once it is empty, so it stays open while the
    /// handler keeps any of its tabs; closing it again once gone does nothing.</summary>
    public void CloseWindow(FloatingWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (_layout.TabsOf(window) is not { } asked)
            return;
        HashSet<DockElement>? handled = null;
        foreach (var element in asked.Elements)
            Ask(element, ref handled);
        if (_layout.TabsOf(window) is not { } tabs)
            return;
        var edit = new DockEdit(this);
        foreach (var element in tabs.Elements)
        {
            if (asked.Elements.Contains(element))
                CloseIn(edit, element, handled, fromWindow: true);
        }
        Finish(edit);
    }

    public DockElement? GetElement(string id) =>
        _elementsById.TryGetValue(id, out var element) ? element : null;

    /// <summary>Docks the element into a root region, beside the active element when it sits there. Throws for a
    /// position with no root region, or an element this manager never registered, leaving the dock as it was.</summary>
    public void Dock(DockElement element, DockPosition position)
    {
        ArgumentNullException.ThrowIfNull(element);
        RequireRegistered(element);
        _ = DockLayout.RegionIndex(position);
        var edit = new DockEdit(this);
        edit.DockIn(element, position);
        Finish(edit);
    }

    /// <summary>Center tabs into the target's group; the rest split it, which a floating target refuses.</summary>
    public void DockRelativeTo(DockElement element, DockElement target, DockDirection direction)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(target);
        RequireRegistered(element);
        if (_layout.TabsOf(target) is not { } tabs)
            throw new InvalidOperationException("Target element is not docked.");
        if (direction is < DockDirection.Left or > DockDirection.Center)
            throw new ArgumentOutOfRangeException(nameof(direction));
        DockAt(element, tabs.Id, direction, null);
    }

    /// <summary>Tabs the element into <paramref name="tabs"/>, at <paramref name="index"/> or after the last tab.</summary>
    /// <exception cref="InvalidOperationException">The group is no longer in the dock.</exception>
    public void DockInto(DockElement element, DockTabs tabs, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(tabs);
        RequireRegistered(element);
        DockAt(element, tabs.Id, DockDirection.Center, index);
    }

    /// <inheritdoc cref="DockInto(DockElement, DockTabs, int?)"/>
    public void DockInto(DockElement element, FloatingWindow window, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (_layout.TabsOf(window) is not { } tabs)
            throw new InvalidOperationException("The floating window has closed.");
        DockInto(element, tabs, index);
    }

    internal void DockAt(DockElement element, DockNodeId tabs, DockDirection side, int? index)
    {
        var edit = new DockEdit(this);
        edit.Land(element, DockDrop.Beside(tabs, side, index));
        Finish(edit);
    }

    internal const float FloatWidth = 400f;
    internal const float FloatHeight = 300f;

    public FloatingWindow Float(
        DockElement element,
        float x = 100,
        float y = 100,
        float width = FloatWidth,
        float height = FloatHeight
    )
    {
        ArgumentNullException.ThrowIfNull(element);
        RequireRegistered(element);
        var edit = new DockEdit(this);
        var window = edit.Float(element, x, y, width, height);
        Finish(edit);
        return window;
    }

    /// <summary>Docks a hidden element back where it last sat, or where its source asks, and makes it active.</summary>
    public void Show(DockElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        RequireRegistered(element);
        var edit = new DockEdit(this);
        if (!edit.IsPlaced(element))
            edit.DockIn(element, edit.ShowPosition(element));
        edit.Activate(element);
        Finish(edit);
    }

    /// <summary>Takes the element out of the dock without closing it; <see cref="Show"/> brings it back.</summary>
    public void Hide(DockElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        RequireRegistered(element);
        var edit = new DockEdit(this);
        edit.Remove(element);
        Finish(edit);
    }

    /// <summary>Makes the element the active tab of its group and the dock's active element, raising
    /// <see cref="LayoutChanged"/> when either changes, as a saved layout records both; a hidden element has no tab to
    /// make active, so nothing changes.</summary>
    public void Activate(DockElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (_layout.TabsOf(element) is not { } tabs)
            return;
        var tabChanged = SetActiveTab(tabs.Id, element);
        if (tabChanged)
            Notify(TabsBit);
        if (SetActiveElement(element) || tabChanged)
            Queue(new Pending(PendingKind.Layout));
        Drain();
    }

    /// <summary>Moves the element to another place among its group's tabs, clamping the index.</summary>
    public void MoveTab(DockElement element, int index)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (_layout.TabsOf(element) is not { } tabs)
            throw new InvalidOperationException("Element is not docked.");
        var edit = new DockEdit(this);
        edit.Reorder(element, tabs, index);
        Finish(edit);
    }

    // One operation, so a drop raises one layout change however many tabs it carries.
    internal void Drop(ReadOnlySpan<DockElement> tabs, DockElement activate, in DockDrop drop)
    {
        var edit = new DockEdit(this);
        var first = tabs[0];
        edit.Land(first, drop);
        if (edit.Locate(first, out _, out _) is { } landed)
        {
            for (var i = 1; i < tabs.Length; i++)
                edit.Insert(tabs[i], landed.Id, drop.Gap is { } at ? at + i : int.MaxValue);
        }
        edit.Activate(activate);
        Finish(edit);
    }

    public string SaveLayout() => LayoutSerializer.Serialize(this);

    /// <summary>Throws <see cref="InvalidDataException"/>, leaving the manager as it was, for a layout that is
    /// unreadable or of another format version. An open document the layout leaves hidden docks back as
    /// <see cref="ResetLayout"/> docks it. An element the layout names that is not registered yet takes its place once
    /// it registers, and until then <see cref="SaveLayout"/> keeps that place.</summary>
    public void LoadLayout(string layout)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(layout);
        var saved = LayoutSerializer.Read(layout);
        var edit = new DockEdit(this);
        LayoutSerializer.Restore(this, edit, saved);
        edit.Announce = true;
        Finish(edit);
    }

    /// <summary>Hides every element and forgets where each sat, and where a loaded layout put those not registered
    /// yet, except the open documents, which dock back where <see cref="Show"/> would put them: the centre, unless
    /// their source names another region.</summary>
    public void ResetLayout()
    {
        Unplaced = new();
        var edit = new DockEdit(this);
        var active = edit.Active;
        edit.DockBack(edit.Clear());
        if (active is not null && edit.IsPlaced(active))
            edit.Activate(active);
        edit.Announce = true;
        Finish(edit);
    }

    internal DockNodeId NextId() => new(++_nextId);

    void Finish(DockEdit edit, bool drain = true)
    {
        var next = edit.Build();
        Validate(next);
        Commit(edit, next);
        if (drain)
            Drain();
    }

    void Validate(DockLayout layout)
    {
        var windows = new HashSet<FloatingWindow>();
        foreach (var part in layout.Floats)
        {
            if (!windows.Add(part.Window))
                throw WindowTwice();
        }
        var placed = new List<DockElement>();
        layout.Collect(placed);
        var seen = new HashSet<DockElement>();
        foreach (var element in placed)
        {
            RequireRegistered(element);
            if (!seen.Add(element))
                throw ElementTwice(element);
        }
    }

    static InvalidOperationException WindowTwice() =>
        new("A floating window would show in the dock twice.");

    static InvalidOperationException ElementTwice(DockElement element) =>
        new($"The element '{element.Id}' would sit in the dock twice.");

    void Commit(DockEdit edit, DockLayout next)
    {
        var old = _layout;
        var changed = !next.Equals(old);
        _layout = next;
        if (changed)
            Notify(LayoutBit);

        if (edit.Shares is { } added)
        {
            foreach (var (id, share) in added)
                _shares[id] = share;
        }
        var splits = new HashSet<DockNodeId>();
        next.CollectSplits(splits);
        List<DockNodeId>? gone = null;
        foreach (var id in _shares.Keys)
        {
            if (!splits.Contains(id))
                (gone ??= []).Add(id);
        }
        if (gone is not null)
        {
            foreach (var id in gone)
                _shares.Remove(id);
        }
        if (edit.Shares is not null || gone is not null)
            Notify(SharesBit);

        CommitFloats(old, next);
        var selected = CommitTabs(edit, next);
        Place(edit, next);
        if (edit.PanelSizes is { } sizes && sizes != _panelSizes)
        {
            _panelSizes = sizes;
            Notify(SizesBit);
        }

        // The active element is the tab its group shows, so a tab docked over it takes its place.
        selected |= SetActiveElement(
            edit.Active is { } wanted && next.TabsOf(wanted) is { } held
                ? CurrentActiveTab(held)
                : null
        );

        if (edit.Closing is { } closing)
        {
            foreach (var element in closing)
            {
                element.Lifecycle = DockLifecycle.Closed;
                if (element.Source is not null)
                    Queue(new Pending(PendingKind.Closed, element));
            }
        }
        if (edit.Handed is { } handed && CloseHandler is { } handler)
            Queue(new Pending(PendingKind.Handed, handler: handler, handed: [.. handed]));

        if (changed || selected || edit.Announce)
            Queue(new Pending(PendingKind.Layout));
    }

    bool SetActiveElement(DockElement? element)
    {
        if (ReferenceEquals(_activeElement, element))
            return false;
        _activeElement = element;
        Notify(ActiveBit);
        Queue(new Pending(PendingKind.Active, element));
        return true;
    }

    bool SetActiveTab(DockNodeId tabs, DockElement element)
    {
        if (_activeTabs.TryGetValue(tabs, out var was) && ReferenceEquals(was, element))
            return false;
        _activeTabs[tabs] = element;
        return true;
    }

    void CommitFloats(DockLayout old, DockLayout next)
    {
        var floatsChanged = false;
        foreach (var part in old.Floats)
        {
            if (next.TabsOf(part.Window) is not null)
                continue;
            floatsChanged = true;
            part.Window.Manager = null;
            Queue(new Pending(PendingKind.FloatRemoved, window: part.Window));
        }
        foreach (var part in next.Floats)
        {
            if (old.TabsOf(part.Window) is not null)
                continue;
            floatsChanged = true;
            part.Window.Manager = this;
            Queue(new Pending(PendingKind.FloatAdded, window: part.Window));
        }
        if (floatsChanged)
            Notify(FloatsBit);
    }

    bool CommitTabs(DockEdit edit, DockLayout next)
    {
        var groups = new List<DockTabs>();
        next.CollectTabs(groups);
        var changed = false;
        var live = new HashSet<DockNodeId>();
        foreach (var tabs in groups)
        {
            live.Add(tabs.Id);
            changed |= SetActiveTab(tabs.Id, edit.ActiveOf(tabs));
        }
        List<DockNodeId>? gone = null;
        foreach (var id in _activeTabs.Keys)
        {
            if (!live.Contains(id))
                (gone ??= []).Add(id);
        }
        if (gone is not null)
        {
            foreach (var id in gone)
                _activeTabs.Remove(id);
        }
        if (changed)
            Notify(TabsBit);
        return changed;
    }

    void Place(DockEdit edit, DockLayout next)
    {
        for (var i = 0; i < _registered.Count; i++)
        {
            var element = _registered[i];
            DockState state;
            DockPosition position;
            if (next.Locate(element, out var at) is not null)
            {
                state = at == DockPosition.Floating ? DockState.Floating : DockState.Docked;
                position = at;
            }
            else
            {
                state = DockState.Hidden;
                position = edit.PositionOf(element);
            }
            element.Place(state, position, out var stateChanged, out var positionChanged);
            if (stateChanged)
                Hold(element, static e => e.NotifyState());
            if (positionChanged)
                Queue(new Pending(PendingKind.Property, element, args: DockElement.PositionArgs));
            if (stateChanged)
                Queue(new Pending(PendingKind.Property, element, args: DockElement.StateArgs));
            if (state != DockState.Hidden && element.Lifecycle == DockLifecycle.Closed)
            {
                element.Lifecycle = DockLifecycle.Open;
                if (element.Source is not null)
                    Queue(new Pending(PendingKind.Reopened, element));
            }
        }
    }

    void Queue(in Pending pending) => _pending.Enqueue(pending);

    void Notify(int bit) =>
        Hold((Dock: this, Bit: bit), static s => s.Dock._observers.Notify(s.Dock, s.Bit));

    // Held to the operation's end, so a throw no sink claims leaves the dock whole and everyone told.
    void Hold<T>(T state, Action<T> tell)
    {
        try
        {
            tell(state);
        }
        catch (Exception fault)
        {
            _held.Hold(fault);
        }
    }

    void ChangeElements<T>(T state, Action<T> change)
    {
        var count = ElementCount();
        try
        {
            change(state);
        }
        catch (Exception fault) when (ElementCount() != count)
        {
            _held.Hold(fault);
        }
    }

    int ElementCount() => Observation.Untracked(_elements, static e => e.Count);

    // A handler that changes the dock runs its operation at once; what that raises waits behind what is queued.
    void Drain()
    {
        if (_draining)
            return;
        _draining = true;
        try
        {
            while (_pending.TryDequeue(out var next))
            {
                try
                {
                    Raise(next);
                }
                catch (Exception fault)
                {
                    _held.Hold(fault);
                }
            }
        }
        finally
        {
            _draining = false;
        }
        _held.Rethrow();
    }

    void Raise(in Pending pending)
    {
        switch (pending.Kind)
        {
            case PendingKind.Property
                when pending.Element is { } element && pending.Args is { } args:
                element.RaisePropertyChanged(args);
                break;
            case PendingKind.Active:
                UserCode.Raise(
                    ActiveElementChanged,
                    this,
                    pending.Element?.Activated ?? ActiveElementChangedEventArgs.None
                );
                break;
            case PendingKind.FloatAdded when pending.Window is { } window:
                UserCode.Raise(FloatingWindowAdded, this, new FloatingWindowEventArgs(window));
                break;
            case PendingKind.FloatRemoved when pending.Window is { } window:
                UserCode.Raise(FloatingWindowRemoved, this, new FloatingWindowEventArgs(window));
                break;
            case PendingKind.Closed when pending.Element is { Source: { } source } element:
                UserCode.Run(
                    (source, element.ClosedToken),
                    static s => s.source.OnClosed(s.ClosedToken)
                );
                break;
            case PendingKind.Reopened when pending.Element is { Source: { } source }:
                UserCode.Run(source, static s => s.OnReopened());
                break;
            case PendingKind.Handed
                when pending.Handler is { } handler && pending.Handed is { } handed:
                UserCode.Run(handler, handed, static (h, elements) => h.RequestClose(elements));
                break;
            case PendingKind.Layout:
                UserCode.Raise(LayoutChanged, this);
                break;
        }
    }

    enum PendingKind : byte
    {
        Property,
        Active,
        FloatAdded,
        FloatRemoved,
        Closed,
        Reopened,
        Handed,
        Layout,
    }

    readonly struct Pending(
        PendingKind kind,
        DockElement? element = null,
        FloatingWindow? window = null,
        PropertyChangedEventArgs? args = null,
        IDockCloseHandler? handler = null,
        DockElement[]? handed = null
    )
    {
        public PendingKind Kind { get; } = kind;
        public DockElement? Element { get; } = element;
        public FloatingWindow? Window { get; } = window;
        public PropertyChangedEventArgs? Args { get; } = args;
        public IDockCloseHandler? Handler { get; } = handler;
        public DockElement[]? Handed { get; } = handed;
    }

    sealed class Windows(DockManager manager) : IReadOnlyList<FloatingWindow>
    {
        public int Count => manager._layout.Floats.Length;

        public FloatingWindow this[int index] => manager._layout.Floats[index].Window;

        public IEnumerator<FloatingWindow> GetEnumerator()
        {
            foreach (var part in manager._layout.Floats)
                yield return part.Window;
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }
}

internal enum DockLifecycle : byte
{
    Unregistered,
    Open,
    Closed,
}

/// <summary>Proof that a <see cref="DockManager"/> closed <see cref="Element"/>; only the manager makes one, so only it
/// calls <see cref="IDockSource.OnClosed"/>.</summary>
public sealed class DockClosed
{
    internal DockClosed(DockElement element) => Element = element;

    public DockElement Element { get; }
}
