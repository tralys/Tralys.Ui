using System.Numerics;

namespace Tralys.Ui.Components;

[FramePath]
internal sealed class TabsModel : UiModel<TabsModel.Values>
{
    RovingList<TabEntry> _tabs;

    internal Handler<KeyEvent> KeyDown =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.Pressed(ref e));

    internal ref readonly TabsProps Props => ref Data.Props;

    internal NodeRef Root => Data.Root;

    internal NodeRef List => Data.List;

    internal TabActivation Activation => Props.ActivationMode;

    UiView? View => Data.Root.Node?.View;

    internal void Bind(
        in TabsProps props,
        State<UiKey> own,
        State<int> version,
        State<TabSeam> seam,
        NodeRef root,
        NodeRef list
    )
    {
        ref var d = ref Data;
        d.Props = props;
        d.Own = own;
        d.Version = version;
        d.Seam = seam;
        d.Root = root;
        d.List = list;
    }

    internal void Register(TabEntry tab)
    {
        _tabs.Add(tab);
        Data.Version.Value++;
    }

    internal void Renamed() => Data.Version.Value++;

    internal void Unregister(TabEntry tab)
    {
        ref var d = ref Data;
        var at = _tabs.Remove(tab);
        if (at < 0)
            return;
        if (ReferenceEquals(d.Dragged, tab))
            DragEnded(tab);
        if (tab.Value.IsKeyed && (tab.Value == d.Selected || tab.Value == d.Lost))
        {
            var next = _tabs.Count > 0 ? Step(Math.Min(at, _tabs.Count - 1), -1, wraps: true) : -1;
            d.Lost = next >= 0 ? _tabs[next].Value : default;
            d.Losses++;
        }
        d.Version.Value++;
    }

    internal UiKey ResolveNone()
    {
        _tabs.Order();
        ref var d = ref Data;
        d.Lost = default;
        return d.Selected = default;
    }

    internal UiKey Resolve(UiKey value)
    {
        _tabs.Order();
        ref var d = ref Data;
        if (value.IsKeyed && IndexOf(value) >= 0)
        {
            d.Lost = default;
            return d.Selected = value;
        }
        if (
            d.Lost.IsKeyed
            && IndexOf(d.Lost) is >= 0 and var lost
            && RovingList<TabEntry>.Eligible(_tabs[lost], Data.Root.Node)
        )
            return d.Selected = d.Lost;
        var first = Step(0, 1, wraps: false);
        return d.Selected = first >= 0 ? _tabs[first].Value : value;
    }

    internal void ReportLost()
    {
        ref readonly var d = ref Data;
        var current = Props.Value ?? d.Own.Peek;
        if (d.Lost.IsKeyed && !(current.IsKeyed && IndexOf(current) >= 0))
            Report(d.Lost);
    }

    internal void Select(UiKey value)
    {
        if (value.IsKeyed && value != Data.Selected)
            Report(value);
    }

    void Report(UiKey value)
    {
        if (Props.Value is null)
            Data.Own.Value = value;
        Props.OnValueChange.Invoke(value);
    }

    internal void Activate(TabEntry tab, bool select)
    {
        var target = tab.Ref;
        if (target.IsNone)
            return;
        target.Focus(visible: true);
        target.ScrollIntoView();
        if (select)
            Select(tab.Value);
    }

    internal void TabKey(TabEntry tab, ref KeyEvent e)
    {
        if ((e.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Gui)) != 0)
            return;
        _tabs.Order();
        var at = _tabs.IndexOf(tab);
        var next = e.Key switch
        {
            Key.Left or Key.Up => Step(at - 1, -1, wraps: true),
            Key.Right or Key.Down => Step(at + 1, 1, wraps: true),
            Key.Home => Step(0, 1, wraps: false),
            Key.End => Step(_tabs.Count - 1, -1, wraps: false),
            _ => -2,
        };
        if (next == -2)
            return;
        e.Take();
        if (next >= 0)
            Activate(_tabs[next], Activation == TabActivation.Automatic);
    }

    void Pressed(ref KeyEvent e)
    {
        var modifiers = e.Modifiers;
        if ((modifiers & (ModifierKeys.Alt | ModifierKeys.Gui)) != 0)
            return;
        _tabs.Order();
        int next;
        if (e.Key == Key.Tab && (modifiers & ModifierKeys.Control) != 0)
        {
            var back = (modifiers & ModifierKeys.Shift) != 0;
            var step = back ? -1 : 1;
            var at = IndexOf(Data.Selected);
            next =
                at >= 0
                    ? Step(at + step, step, wraps: true)
                    : Step(back ? _tabs.Count - 1 : 0, step, wraps: true);
            e.Take();
            if (next >= 0)
                Activate(_tabs[next], select: true);
            return;
        }
        if ((modifiers & ModifierKeys.Control) != 0 || e.Key is not (Key.Home or Key.End))
            return;
        next =
            e.Key == Key.Home ? Step(0, 1, wraps: false) : Step(_tabs.Count - 1, -1, wraps: false);
        e.Take();
        if (next >= 0)
            Select(_tabs[next].Value);
    }

    internal void Dragged(TabEntry tab, ref DragEvent e)
    {
        ref var d = ref Data;
        switch (e.Phase)
        {
            case DragPhase.Start:
                if (e.Pointer.Kind != PointerKind.Mouse && !e.IsHeld)
                    e.PreventDefault();
                else
                {
                    d.Dragged = tab;
                    d.ReorderedFrom = -1;
                }
                return;
            case DragPhase.Move when ReferenceEquals(d.Dragged, tab):
                DragTo(tab, tab.PressedAt + e.Offset);
                return;
            case DragPhase.End when ReferenceEquals(d.Dragged, tab):
                Drop(tab, tab.PressedAt + e.Offset);
                return;
            case DragPhase.Cancel when ReferenceEquals(d.Dragged, tab):
                DragEnded(tab);
                return;
        }
    }

    void DragEnded(TabEntry tab)
    {
        ref var d = ref Data;
        d.Dragged = null;
        d.Group?.Land(null, 0);
        Props.OnTabDragEnd.Invoke(tab.Value);
    }

    void DragTo(TabEntry tab, Vector2 point)
    {
        var target = Target(point, out var gap);
        if (ReferenceEquals(target, this))
        {
            Data.Group?.Land(null, 0);
            if (Props.Reorderable)
                ReorderTo(tab, gap);
        }
        else
            Data.Group?.Land(target, gap);
        Props.OnTabDrag.Invoke(new TabDrag(tab.Value, point, target?.Props.GroupKey));
    }

    void Drop(TabEntry tab, Vector2 point)
    {
        var target = Target(point, out var gap);
        Data.Dragged = null;
        Data.Group?.Land(null, 0);
        if (target is null)
            Props.OnTabTearOff.Invoke(new TabTearOff(tab.Value, point));
        else if (!ReferenceEquals(target, this))
            Props.OnTabMove.Invoke(new TabMove(tab.Value, target.Props.GroupKey, gap));
        Props.OnTabDragEnd.Invoke(tab.Value);
    }

    // A reorder waits for the next update to lay out the app's move, so moves before it don't use stale places.
    void ReorderTo(TabEntry tab, int gap)
    {
        _tabs.Order();
        ref var d = ref Data;
        var from = _tabs.IndexOf(tab);
        var stamp = View?.UpdateStamp ?? 0;
        if (from < 0 || (from == d.ReorderedFrom && stamp == d.ReorderedAt))
            return;
        var to = gap > from ? gap - 1 : gap;
        if (to == from)
        {
            d.ReorderedFrom = -1;
            return;
        }
        if (from == d.ReorderedFrom && to == d.ReorderedTo)
            return;
        d.ReorderedFrom = from;
        d.ReorderedTo = to;
        d.ReorderedAt = stamp;
        Props.OnReorder.Invoke(new TabReorder(tab.Value, from, to));
    }

    TabsModel? Target(Vector2 point, out int gap)
    {
        if (Data.Group is { } group && View is { } view)
            return group.Find(view, point, null, out gap);
        var covers = Covers(point);
        gap = covers ? GapAt(point.X) : 0;
        return covers ? this : null;
    }

    internal bool Covers(Vector2 point)
    {
        if (Root.Node is not { } root)
            return false;
        var across = root.ViewBounds;
        if (List.Node is not { ViewBounds.Height: > 0f } list)
            return across.Contains(point);
        var row = list.ViewBounds;
        return new Rect(across.X, row.Y, across.Width, row.Height).Contains(point);
    }

    internal int GapAt(float x)
    {
        _tabs.Order();
        var gap = 0;
        for (var i = 0; i < _tabs.Count; i++)
        {
            if (!LaysOut(_tabs[i], out var bounds))
                continue;
            if (x < bounds.X + bounds.Width / 2f)
                break;
            gap = i + 1;
        }
        return gap;
    }

    internal void ShowSeam(int gap)
    {
        if (Root.Node is not { } root)
            return;
        var origin = root.ViewBounds;
        if (List.Node is not { ViewBounds.Height: > 0f } list)
        {
            var start = List.Node?.ViewBounds.X ?? origin.X;
            Data.Seam.Value = new TabSeam(true, start - origin.X, 0f, origin.Height);
            return;
        }
        _tabs.Order();
        var x = float.NaN;
        for (var i = Math.Max(gap, 0); i < _tabs.Count && float.IsNaN(x); i++)
        {
            if (LaysOut(_tabs[i], out var bounds))
                x = bounds.X;
        }
        for (var i = Math.Min(gap, _tabs.Count) - 1; i >= 0 && float.IsNaN(x); i--)
        {
            if (LaysOut(_tabs[i], out var bounds))
                x = bounds.X + bounds.Width;
        }
        if (float.IsNaN(x))
        {
            HideSeam();
            return;
        }
        var row = list.ViewBounds;
        Data.Seam.Value = new TabSeam(true, x - origin.X, row.Y - origin.Y, row.Height);
    }

    internal void HideSeam() => Data.Seam.Value = default;

    internal void Join(TabDragGroup? group)
    {
        ref var d = ref Data;
        if (ReferenceEquals(group, d.Group))
            return;
        d.Group?.Leave(this);
        d.Group = group;
        group?.Join(this);
    }

    internal bool IsShownIn(UiView view) =>
        Root.Node is { } root
        && ReferenceEquals(root.View, view)
        && view.Root.IsAncestorOrSelfOf(root)
        && UiView.Shown(root);

    int Step(int from, int step, bool wraps) => _tabs.Step(from, step, wraps, Data.Root.Node);

    bool LaysOut(TabEntry tab, out Rect bounds)
    {
        bounds = default;
        if (tab.Ref.Node is not { Parent: not null } node)
            return false;
        for (var at = node; at is not null && !ReferenceEquals(at, Root.Node); at = at.Parent)
        {
            if (at.Placement.Collapsed || at.IsLayoutHidden)
                return false;
        }
        bounds = node.ViewBounds;
        return true;
    }

    int IndexOf(UiKey value)
    {
        for (var i = 0; i < _tabs.Count; i++)
        {
            if (_tabs[i].Value == value)
                return i;
        }
        return -1;
    }

    protected override void Reset()
    {
        if (Data.Dragged is { } dragged)
            DragEnded(dragged);
        Join(null);
        _tabs.Release();
    }

    internal struct Values
    {
        public TabsProps Props;
        public State<UiKey> Own;
        public State<int> Version;
        public State<TabSeam> Seam;
        public NodeRef Root;
        public NodeRef List;
        public int Losses;
        public UiKey Selected;
        public UiKey Lost;
        public TabDragGroup? Group;
        public TabEntry? Dragged;
        public int ReorderedFrom;
        public int ReorderedTo;
        public int ReorderedAt;
    }
}

[FramePath]
internal sealed class TabEntry : UiModel<TabEntry.Values>, IRoving
{
    internal Callback Click => Callback.Of(this, static t => t.Clicked());

    internal Handler<PointerEvent> PointerDown =>
        Handler<PointerEvent>.Of(this, static (t, ref e) => t.Pressed(ref e));

    internal Handler<KeyEvent> KeyDown =>
        Handler<KeyEvent>.Of(this, static (t, ref e) => t.Keyed(ref e));

    internal Callback<FocusChange> FocusChange =>
        Callback<FocusChange>.Of(this, static (t, f) => t.Focused(f));

    internal Handler<DragEvent> Drag =>
        Handler<DragEvent>.Of(this, static (t, ref e) => t.Data.Model?.Dragged(t, ref e));

    internal UiKey Value => Data.Value;

    internal NodeRef Ref => Data.Ref;

    NodeRef IRoving.Ref => Data.Ref;

    internal Vector2 PressedAt => Data.PressedAt;

    internal void Bind(TabsModel? model, UiKey value, NodeRef node)
    {
        ref var d = ref Data;
        var renamed = d.Bound && d.Value != value;
        d.Value = value;
        d.Ref = node;
        if (renamed)
            d.Model?.Renamed();
        if (d.Bound)
            return;
        d.Bound = true;
        d.Model = model;
        model?.Register(this);
    }

    // A left press selects as it lands, so the click its release makes selects nothing more.
    void Clicked()
    {
        ref var d = ref Data;
        if (d.SelectedOnPress)
        {
            d.SelectedOnPress = false;
            return;
        }
        d.Model?.Select(d.Value);
    }

    void Pressed(ref PointerEvent e)
    {
        ref var d = ref Data;
        d.SelectedOnPress = false;
        if (e.Pointer.Kind == PointerKind.Mouse && e.Button != MouseButton.Left)
            return;
        d.PressedAt = e.ViewPosition;
        if (e.Pointer.Kind != PointerKind.Mouse)
            return;
        d.SelectedOnPress = true;
        d.Model?.Select(d.Value);
    }

    void Keyed(ref KeyEvent e)
    {
        Data.SelectedOnPress = false;
        Data.Model?.TabKey(this, ref e);
    }

    void Focused(FocusChange change)
    {
        if (
            change.Focused
            && change.Cause is FocusCause.Tab or FocusCause.Arrow
            && Data.Model is { Activation: TabActivation.Automatic } model
        )
            model.Select(Data.Value);
    }

    protected override void Reset() => Data.Model?.Unregister(this);

    internal struct Values
    {
        public TabsModel? Model;
        public UiKey Value;
        public NodeRef Ref;
        public Vector2 PressedAt;
        public bool SelectedOnPress;
        public bool Bound;
    }
}
