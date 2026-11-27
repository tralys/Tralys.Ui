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
    private readonly Dictionary<string, DockElement> _elementsById = [];
    private readonly List<FloatingWindow> _floatingWindows = [];
    private readonly IReadOnlyList<FloatingWindow> _floatingView;
    private readonly Dictionary<DockNodeId, float> _shares = [];
    private readonly Dictionary<DockNodeId, DockElement> _activeTabs = [];
    private readonly Queue<Pending> _pending = new();
    private DockLayout _layout = DockLayout.Empty;
    private DockElement? _activeElement;
    private DockPanelSizes _panelSizes;
    private ObserverSet _observers;
    private int _nextId;
    private bool _draining;

    ref ObserverSet IObservable.Observers => ref _observers;

    public DockManager() => _floatingView = _floatingWindows.AsReadOnly();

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

    internal DockElement? CurrentActive => _activeElement;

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

    /// <summary>The group of tabs <paramref name="element"/> sits in; none while it is hidden.</summary>
    public DockTabs? TabsOf(DockElement element)
    {
        var layout = Layout;
        for (var i = 0; i < 5; i++)
        {
            if (DockTree.TabsOf(layout.Region(DockEdit.RegionAt(i)), element) is { } tabs)
                return tabs;
        }
        foreach (var part in layout.Floats)
        {
            if (part.Tabs.Elements.Contains(element))
                return part.Tabs;
        }
        return null;
    }

    /// <summary>The floating window <paramref name="element"/> sits in; none while it is docked or hidden.</summary>
    public FloatingWindow? WindowOf(DockElement element)
    {
        foreach (var part in Layout.Floats)
        {
            if (part.Tabs.Elements.Contains(element))
                return part.Window;
        }
        return null;
    }

    /// <summary>The tab <paramref name="tabs"/> shows.</summary>
    public DockElement ActiveTabOf(DockTabs tabs)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        Observation.Read(this, TabsBit);
        return CurrentActiveTab(tabs);
    }

    internal DockElement CurrentActiveTab(DockTabs tabs) =>
        _activeTabs.TryGetValue(tabs.Id, out var active) && tabs.Elements.Contains(active)
            ? active
            : tabs.Elements[0];

    /// <summary>The share of <paramref name="split"/>'s room its <see cref="DockSplit.First"/> side takes, 0 to 1.</summary>
    public float ShareOf(DockSplit split)
    {
        ArgumentNullException.ThrowIfNull(split);
        Observation.Read(this, SharesBit);
        return _shares.TryGetValue(split.Id, out var share) ? share : 0.5f;
    }

    internal float ShareOfCurrent(DockSplit split) =>
        _shares.TryGetValue(split.Id, out var share) ? share : 0.5f;

    /// <summary>Gives <paramref name="split"/>'s first side <paramref name="share"/> of its room, clamped to 0 to 1; a
    /// split no longer in the layout is left alone.</summary>
    public void Resize(DockSplit split, float share)
    {
        ArgumentNullException.ThrowIfNull(split);
        if (!_shares.TryGetValue(split.Id, out var was))
            return;
        var clamped = float.IsFinite(share) ? Math.Clamp(share, 0f, 1f) : 0.5f;
        if (clamped == was)
            return;
        _shares[split.Id] = clamped;
        _observers.Notify(this, SharesBit);
        Queue(new Pending(PendingKind.Layout));
        Drain();
    }

    internal void ResizePanels(DockPanelSizes sizes)
    {
        if (sizes == _panelSizes)
            return;
        _panelSizes = sizes;
        _observers.Notify(this, SizesBit);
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
        Register(element);
        (source as DockSource)?.Bind(element);
        return element;
    }

    /// <summary>Adds the element to the dock, hidden, unless the last layout loaded placed an element of its ID that
    /// was not registered then: it takes that place, beside the tabs it shared, or hidden there.</summary>
    /// <exception cref="InvalidOperationException">An element with the same ID is registered.</exception>
    public void Register(DockElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Manager is not null || _elementsById.ContainsKey(element.Id))
            throw new InvalidOperationException(
                $"An element with ID '{element.Id}' is already registered."
            );

        _elementsById[element.Id] = element;
        element.Manager = this;
        element.Lifecycle = DockLifecycle.Open;
        _elements.Add(element);
        Apply((this, element), static (edit, a) => a.Item1.Unplaced.Place(edit, a.element));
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

        Apply(
            element,
            static (edit, element) =>
            {
                edit.Remove(element);
                if (element.Lifecycle != DockLifecycle.Closed)
                    (edit.Closing ??= []).Add(element);
                return true;
            },
            drain: false
        );
        _elementsById.Remove(element.Id);
        _elements.Remove(element);
        element.Manager = null;
        element.Lifecycle = DockLifecycle.Unregistered;
        (element.Source as DockSource)?.Bind(null);
        Drain();
        return true;
    }

    /// <summary>One user close of several elements: those the close handler handles go to it in a single request, once
    /// the rest have closed here. True when any closed here.</summary>
    public bool Close(IReadOnlyList<DockElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        return Apply((this, elements), static (edit, a) => a.Item1.CloseIn(edit, a.elements));
    }

    /// <inheritdoc cref="Close(IReadOnlyList{DockElement})"/>
    public bool Close(DockElement element) => Close([element]);

    bool CloseIn(DockEdit edit, IReadOnlyList<DockElement> elements)
    {
        var handler = CloseHandler;
        var closedHere = false;
        for (var i = 0; i < elements.Count; i++)
        {
            var element = elements[i];
            if (!element.CanClose || !ReferenceEquals(element.Manager, this))
                continue;
            if (
                handler is not null
                && UserCode.Run((handler, element), static h => h.handler.Handles(h.element), false)
            )
            {
                (edit.Handed ??= []).Add(element);
                continue;
            }
            edit.Remove(element);
            (edit.Closing ??= []).Add(element);
            closedHere = true;
        }
        return closedHere;
    }

    /// <summary>A user close of every tab in <paramref name="window"/>: a document closes as <see cref="Close(IReadOnlyList{DockElement})"/>
    /// closes it, a tool the close handler takes goes to it, the other tools hide, and an element that cannot close
    /// docks back where <see cref="Show"/> would put it. The window goes once it is empty, so it stays open while the
    /// handler keeps any of its tabs; closing it again once gone does nothing.</summary>
    public void CloseWindow(FloatingWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (_layout.TabsOf(window) is not { } tabs)
            return;
        Apply(
            (this, tabs),
            static (edit, a) =>
            {
                var manager = a.Item1;
                List<DockElement>? closing = null;
                foreach (var element in a.tabs.Elements)
                {
                    if (!element.CanClose)
                        edit.DockIn(element, edit.ShowPosition(element));
                    else if (
                        element.DockType == DockType.Document
                        || (
                            manager.CloseHandler is { } handler
                            && UserCode.Run(
                                (handler, element),
                                static h => h.handler.Handles(h.element),
                                false
                            )
                        )
                    )
                        (closing ??= []).Add(element);
                    else
                        edit.Remove(element);
                }
                if (closing is not null)
                    manager.CloseIn(edit, closing);
            }
        );
    }

    public DockElement? GetElement(string id) =>
        _elementsById.TryGetValue(id, out var element) ? element : null;

    /// <summary>Docks the element into a root region, beside the active element when it sits there. Throws for a
    /// position with no root region, or an element this manager never registered, leaving the dock as it was.</summary>
    public void Dock(DockElement element, DockPosition position)
    {
        ArgumentNullException.ThrowIfNull(element);
        RequireRegistered(element);
        _ = DockEdit.RegionIndex(position);
        Apply((element, position), static (edit, a) => edit.DockIn(a.element, a.position));
    }

    /// <summary>Center tabs into the target's group; the rest split it, which a floating target refuses.</summary>
    public void DockRelativeTo(DockElement element, DockElement target, DockDirection direction)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(target);
        RequireRegistered(element);
        if (TabsOf(target) is not { } tabs)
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

    internal void DockAt(DockElement element, DockNodeId tabs, DockDirection side, int? index) =>
        Apply(
            (element, tabs, side, index),
            static (edit, a) =>
            {
                if (a.side == DockDirection.Center)
                    edit.Insert(a.element, a.tabs, a.index ?? int.MaxValue);
                else
                    edit.Split(a.element, a.tabs, a.side);
            }
        );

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
        return Apply(
            (element, x, y, width, height),
            static (edit, a) => edit.Float(a.element, a.x, a.y, a.width, a.height)
        );
    }

    /// <summary>Docks a hidden element back where it last sat, or where its source asks, and makes it active.</summary>
    public void Show(DockElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        RequireRegistered(element);
        Apply(
            element,
            static (edit, element) =>
            {
                if (!edit.IsPlaced(element))
                    edit.DockIn(element, edit.ShowPosition(element));
                edit.Activate(element);
            }
        );
    }

    /// <summary>Takes the element out of the dock without closing it; <see cref="Show"/> brings it back.</summary>
    public void Hide(DockElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        RequireRegistered(element);
        Apply(element, static (edit, element) => edit.Remove(element));
    }

    /// <summary>Makes the element the active tab of its group and the dock's active element; a hidden element has no tab
    /// to make active, so nothing changes. It changes no part of the layout, so it raises no
    /// <see cref="LayoutChanged"/>.</summary>
    public void Activate(DockElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (TabsIn(_layout, element) is not { } tabs)
            return;
        if (!ReferenceEquals(CurrentActiveTab(tabs), element))
        {
            _activeTabs[tabs.Id] = element;
            _observers.Notify(this, TabsBit);
        }
        if (!ReferenceEquals(_activeElement, element))
        {
            _activeElement = element;
            _observers.Notify(this, ActiveBit);
            Queue(new Pending(PendingKind.Active, element));
        }
        Drain();
    }

    /// <summary>Moves the element to another place among its group's tabs, clamping the index.</summary>
    public void MoveTab(DockElement element, int index)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (TabsOf(element) is not { } tabs)
            throw new InvalidOperationException("Element is not docked.");
        Apply((element, tabs, index), static (edit, a) => edit.Reorder(a.element, a.tabs, a.index));
    }

    // One operation, so a drop raises one layout change however many tabs it carries.
    internal void Drop<TArg>(
        ReadOnlySpan<DockElement> tabs,
        DockElement activate,
        int? gap,
        TArg arg,
        Action<DockEdit, DockElement, TArg> land
    )
    {
        var edit = new DockEdit(this);
        var first = tabs[0];
        land(edit, first, arg);
        if (edit.Locate(first, out _, out _) is { } landed)
        {
            for (var i = 1; i < tabs.Length; i++)
                edit.Insert(tabs[i], landed.Id, gap is { } at ? at + i : int.MaxValue);
        }
        edit.Activate(activate);
        Finish(edit, drain: true);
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
        Apply(
            (this, saved),
            static (edit, a) =>
            {
                LayoutSerializer.Restore(a.Item1, edit, a.saved);
                edit.Announce = true;
            }
        );
    }

    /// <summary>Hides every element and forgets where each sat, and where a loaded layout put those not registered
    /// yet, except the open documents, which dock back where <see cref="Show"/> would put them: the centre, unless
    /// their source names another region.</summary>
    public void ResetLayout()
    {
        Unplaced = new();
        Apply(
            this,
            static (edit, manager) =>
            {
                var active = edit.Active;
                var documents = manager.Clear(edit);
                manager.DockBack(edit, documents);
                if (active is not null && edit.IsPlaced(active))
                    edit.Activate(active);
                edit.Announce = true;
            }
        );
    }

    internal List<DockElement> Clear(DockEdit edit)
    {
        var documents = new List<DockElement>();
        for (var i = 0; i < _elements.Count; i++)
        {
            var element = _elements[i];
            if (element.DockType == DockType.Document && edit.IsPlaced(element))
                documents.Add(element);
            edit.SetPosition(element, DockPosition.None);
        }
        edit.Clear();
        return documents;
    }

    // Unlike a panel, nothing lists a hidden document to show it again.
    internal void DockBack(DockEdit edit, List<DockElement> documents)
    {
        foreach (var document in documents)
        {
            if (!edit.IsPlaced(document) && ReferenceEquals(document.Manager, this))
                edit.DockIn(document, edit.ShowPosition(document));
        }
    }

    internal DockNodeId NextId() => new(++_nextId);

    internal void Apply<TArg>(TArg arg, Action<DockEdit, TArg> change)
    {
        var edit = new DockEdit(this);
        change(edit, arg);
        Finish(edit, drain: true);
    }

    internal TResult Apply<TArg, TResult>(
        TArg arg,
        Func<DockEdit, TArg, TResult> change,
        bool drain = true
    )
    {
        var edit = new DockEdit(this);
        var result = change(edit, arg);
        Finish(edit, drain);
        return result;
    }

    void Finish(DockEdit edit, bool drain)
    {
        var next = edit.Build();
        Validate(next);
        Commit(edit, next);
        if (drain)
            Drain();
    }

    void Validate(DockLayout layout)
    {
        var seen = new HashSet<DockElement>();
        var windows = new HashSet<FloatingWindow>();
        var placed = new List<DockElement>();
        for (var i = 0; i < 5; i++)
            DockTree.Collect(layout.Region(DockEdit.RegionAt(i)), placed);
        foreach (var part in layout.Floats)
        {
            if (!windows.Add(part.Window))
                throw WindowTwice();
            DockTree.Collect(part.Tabs, placed);
        }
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
            _observers.Notify(this, LayoutBit);

        if (edit.Shares is { } added)
        {
            foreach (var (id, share) in added)
                _shares[id] = share;
        }
        var splits = new HashSet<DockNodeId>();
        for (var i = 0; i < 5; i++)
            DockTree.CollectSplits(next.Region(DockEdit.RegionAt(i)), splits);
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
            _observers.Notify(this, SharesBit);

        CommitFloats(old, next);
        CommitTabs(edit, next);
        Place(edit, next);
        if (edit.PanelSizes is { } sizes && sizes != _panelSizes)
        {
            _panelSizes = sizes;
            _observers.Notify(this, SizesBit);
        }

        // The active element is the tab its group shows, so a tab docked over it takes its place.
        var active =
            edit.Active is { } wanted && TabsIn(next, wanted) is { } held
                ? CurrentActiveTab(held)
                : null;
        if (!ReferenceEquals(active, _activeElement))
        {
            _activeElement = active;
            _observers.Notify(this, ActiveBit);
            Queue(new Pending(PendingKind.Active, active));
        }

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

        if ((changed && edit.Touched) || edit.Announce)
            Queue(new Pending(PendingKind.Layout));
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
            _floatingWindows.Remove(part.Window);
            Queue(new Pending(PendingKind.FloatRemoved, window: part.Window));
        }
        foreach (var part in next.Floats)
        {
            if (old.TabsOf(part.Window) is not null)
                continue;
            floatsChanged = true;
            part.Window.Manager = this;
            _floatingWindows.Add(part.Window);
            Queue(new Pending(PendingKind.FloatAdded, window: part.Window));
        }
        if (floatsChanged)
            _observers.Notify(this, FloatsBit);
    }

    void CommitTabs(DockEdit edit, DockLayout next)
    {
        var changed = false;
        if (edit.ActiveTabs is { } chosen)
        {
            foreach (var (id, element) in chosen)
            {
                if (!_activeTabs.TryGetValue(id, out var was) || !ReferenceEquals(was, element))
                {
                    _activeTabs[id] = element;
                    changed = true;
                }
            }
        }
        var groups = new List<DockTabs>();
        for (var i = 0; i < 5; i++)
            DockTree.CollectTabs(next.Region(DockEdit.RegionAt(i)), groups);
        foreach (var part in next.Floats)
            groups.Add(part.Tabs);
        var live = new HashSet<DockNodeId>();
        foreach (var tabs in groups)
        {
            live.Add(tabs.Id);
            if (
                !_activeTabs.TryGetValue(tabs.Id, out var active) || !tabs.Elements.Contains(active)
            )
            {
                _activeTabs[tabs.Id] = tabs.Elements[0];
                changed = true;
            }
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
            _observers.Notify(this, TabsBit);
    }

    void Place(DockEdit edit, DockLayout next)
    {
        var placed = new Dictionary<DockElement, DockPosition>();
        for (var i = 0; i < 5; i++)
        {
            var position = DockEdit.RegionAt(i);
            var found = new List<DockElement>();
            DockTree.Collect(next.Region(position), found);
            foreach (var element in found)
                placed[element] = position;
        }
        foreach (var part in next.Floats)
        {
            foreach (var element in part.Tabs.Elements)
                placed[element] = DockPosition.Floating;
        }

        for (var i = 0; i < _elements.Count; i++)
        {
            var element = _elements[i];
            DockState state;
            DockPosition position;
            if (placed.TryGetValue(element, out var at))
            {
                state = at == DockPosition.Floating ? DockState.Floating : DockState.Docked;
                position = at;
            }
            else
            {
                state = DockState.Hidden;
                position =
                    edit.Positions is { } positions && positions.TryGetValue(element, out var kept)
                        ? kept
                        : element.Position;
            }
            if (element.Place(state, position, out var stateChanged, out var positionChanged))
            {
                if (positionChanged)
                    Queue(
                        new Pending(PendingKind.Property, element, args: DockElement.PositionArgs)
                    );
                if (stateChanged)
                    Queue(new Pending(PendingKind.Property, element, args: DockElement.StateArgs));
            }
            if (state != DockState.Hidden && element.Lifecycle == DockLifecycle.Closed)
            {
                element.Lifecycle = DockLifecycle.Open;
                if (element.Source is not null)
                    Queue(new Pending(PendingKind.Reopened, element));
            }
        }
    }

    static DockTabs? TabsIn(DockLayout layout, DockElement element)
    {
        for (var i = 0; i < 5; i++)
        {
            if (DockTree.TabsOf(layout.Region(DockEdit.RegionAt(i)), element) is { } tabs)
                return tabs;
        }
        foreach (var part in layout.Floats)
        {
            if (part.Tabs.Elements.Contains(element))
                return part.Tabs;
        }
        return null;
    }

    void Queue(in Pending pending) => _pending.Enqueue(pending);

    // A handler that changes the dock runs its operation at once; what that raises waits behind what is queued.
    void Drain()
    {
        if (_draining)
            return;
        _draining = true;
        try
        {
            while (_pending.TryDequeue(out var next))
                Raise(next);
        }
        finally
        {
            _draining = false;
        }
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
