using System.Numerics;

namespace Tralys.Ui;

public sealed partial class UiView
{
    const float CoastFrom = 40f;
    static readonly TimeSpan StillAfter = TimeSpan.FromSeconds(0.1);

    ValueList<PanRecord> _pans;

    bool StopCoasts(Node target)
    {
        var stopped = false;
        for (var node = target; node is not null; node = node._parent)
        {
            if (node.Scroller is { Motion: ScrollMotion.Coast } cell)
            {
                cell.StopMotion();
                stopped = true;
            }
            if (KeepsPans(node))
                break;
        }
        return stopped;
    }

    void ArmPan(Pointer pointer, Node origin, Vector2 at, TimeSpan time)
    {
        DropPan(pointer);
        _pans.Add(
            new PanRecord
            {
                Pointer = pointer,
                Origin = new Held<Node>(origin),
                Start = at,
                Last = at,
                Sampled = at,
                SampledAt = time,
            }
        );
    }

    void PanCaptured(Pointer pointer)
    {
        var at = PanOf(pointer);
        if (at >= 0 && _pans[at].Claimed.IsEmpty)
            _pans[at].Explicit = true;
    }

    bool PanMoved(PointerState state, TimeSpan time)
    {
        var at = PanOf(state.Pointer);
        if (at < 0)
            return false;
        ref var pan = ref _pans[at];
        var position = state.Position;
        var seconds = (float)(time - pan.SampledAt).TotalSeconds;
        if (seconds > 0f)
        {
            pan.Velocity = (position - pan.Sampled) / seconds;
            pan.Sampled = position;
            pan.SampledAt = time;
        }
        if (pan.Claimed.IsEmpty)
        {
            if (pan.Explicit || !DragThreshold.IsCrossed(state.Pointer.Kind, position - pan.Start))
                return false;
            if (
                pan.Origin.Item is not { } origin
                || Claimant(origin, state.Pointer.Kind, position - pan.Start, out var axes)
                    is not { } container
            )
                return false;
            pan.Claimed = new Held<Node>(container);
            pan.Axes = axes;
            pan.Last = pan.Start;
            Claim(state, container);
        }
        if (pan.Claimed.Item is not { IsMounted: true } claimed)
        {
            _pans.RemoveAtSwap(at);
            return false;
        }

        var delta = position - pan.Last;
        pan.Last = position;
        if (
            PanBy(claimed, -delta, pan.Axes, chain: state.Pointer.Kind != PointerKind.Mouse) is
            { } moved
        )
            pan.Moved = new Held<Node>(moved);
        return true;
    }

    void Claim(PointerState state, Node container)
    {
        var captor = Live(state.Captor);
        SetCaptor(state, container);
        if (captor is null && state.Pressing && Live(state.Press.Target) is { } pressed)
            Cancel(state, pressed);
        EndPress(state);
    }

    bool EndPan(Pointer pointer, TimeSpan time, bool fling)
    {
        var at = PanOf(pointer);
        if (at < 0)
            return false;
        var pan = _pans[at];
        _pans.RemoveAtSwap(at);
        if (pan.Claimed.IsEmpty)
            return false;
        var velocity = -pan.Velocity * pan.Axes;
        if (
            fling
            && pointer.Kind != PointerKind.Mouse
            && time - pan.SampledAt <= StillAfter
            && velocity.LengthSquared() >= CoastFrom * CoastFrom
            && pan.Moved.Item is { IsMounted: true, Scroller: { } cell }
        )
            Coast(cell, velocity);
        return true;
    }

    internal void EndPans() => _pans.Clear();

    internal void PanOn(Pointer pointer, Node container, TimeSpan time)
    {
        if (FindState(pointer) is not { InContact: true } state || !TakesInput(container))
            return;
        DropPan(pointer);
        var at = state.Position;
        _pans.Add(
            new PanRecord
            {
                Pointer = pointer,
                Origin = new Held<Node>(container),
                Claimed = new Held<Node>(container),
                Axes = Axes(container.ScrollProps.Panning),
                Start = at,
                Last = at,
                Sampled = at,
                SampledAt = time,
            }
        );
        Claim(state, container);
    }

    internal bool Pans(Pointer pointer, Node container)
    {
        var at = PanOf(pointer);
        return at >= 0 && _pans[at].Claimed.Is(container);
    }

    internal bool TakePointer(Pointer pointer, Node node, out Vector2 position)
    {
        position = default;
        if (
            FindState(pointer) is not { InContact: true } state
            || !TakesInput(node)
            || DragDropDrives(state)
            || !state.Gesture.Dragging.IsEmpty
        )
            return false;
        var captor = Live(state.Captor);
        var at = PanOf(pointer);
        var pressed = state.Pressing ? Live(state.Press.Target) : null;
        var held =
            at >= 0 && !_pans[at].Claimed.IsEmpty
                ? !_pans[at].Claimed.Is(node)
                : (
                    captor is not null
                    && captor != node
                    && (!node.IsAncestorOrSelfOf(captor) || (at >= 0 && _pans[at].Explicit))
                ) || (pressed is not null && !node.IsAncestorOrSelfOf(pressed));
        if (held)
            return false;
        if (at >= 0)
            _pans.RemoveAtSwap(at);
        position = state.Position;
        Claim(state, node);
        return true;
    }

    void DropPan(Pointer pointer)
    {
        var at = PanOf(pointer);
        if (at >= 0)
            _pans.RemoveAtSwap(at);
    }

    bool MousePanning() => PanClaimed(Pointer.Mouse);

    bool PanClaimed(Pointer pointer)
    {
        var at = PanOf(pointer);
        return at >= 0 && !_pans[at].Claimed.IsEmpty;
    }

    int PanOf(Pointer pointer)
    {
        for (var i = 0; i < _pans.Count; i++)
        {
            if (_pans[i].Pointer == pointer)
                return i;
        }
        return -1;
    }

    Node? Claimant(Node origin, PointerKind kind, Vector2 travel, out Vector2 axes)
    {
        axes = Vector2.One;
        var horizontal = MathF.Abs(travel.X) > MathF.Abs(travel.Y);
        var pressable = PressableOf(origin);
        for (Node? node = origin; node is not null; node = node._parent)
        {
            if (node.ActiveScroller is { } cell)
            {
                var max = MaxOffset(node, cell);
                var alongX = CanMove(node.ScrollsX, -travel.X, cell.Current.X, max.X);
                var alongY = CanMove(node.ScrollsY, -travel.Y, cell.Current.Y, max.Y);
                if (kind == PointerKind.Mouse)
                {
                    if (
                        node.ScrollProps.DragToPan
                        && (alongX || alongY)
                        && (
                            pressable is null
                            || node.PansFromPressables
                            || !node.IsAncestorOrSelfOf(pressable)
                        )
                    )
                        return node;
                }
                else
                {
                    var claims = node.ScrollProps.Panning switch
                    {
                        Panning.Both => horizontal ? alongX : alongY,
                        Panning.HorizontalOnly or Panning.HorizontalFirst => horizontal && alongX,
                        Panning.VerticalOnly or Panning.VerticalFirst => !horizontal && alongY,
                        _ => false,
                    };
                    if (claims)
                    {
                        axes = Axes(node.ScrollProps.Panning);
                        return node;
                    }
                }
            }
            if (KeepsPans(node))
                break;
        }
        return null;
    }

    static bool KeepsPans(Node node) => node.Kind == NodeKind.Layer || KeepsPointer(node);

    static Vector2 Axes(Panning panning) =>
        panning switch
        {
            Panning.HorizontalOnly => Vector2.UnitX,
            Panning.VerticalOnly => Vector2.UnitY,
            Panning.None => Vector2.Zero,
            _ => Vector2.One,
        };

    Node? PanBy(Node container, Vector2 delta, Vector2 axes, bool chain)
    {
        delta *= axes;
        Node? moved = null;
        for (var node = container; node is not null && delta != default; node = node._parent)
        {
            if (node != container && !chain)
                break;
            if (node.ActiveScroller is { } cell)
            {
                var along = node == container ? Vector2.One : Axes(node.ScrollProps.Panning);
                var max = MaxOffset(node, cell);
                var from = cell.Current;
                var to = Clamp(from + delta * along, max);
                if (to != from)
                {
                    cell.StopMotion();
                    cell.ToEnd = false;
                    cell.Current = to;
                    Scrolled(node, cell);
                    moved = node;
                    delta -= (Vector2)(to - from);
                }
            }
            if (KeepsPans(node))
                break;
        }
        return moved;
    }

    struct PanRecord
    {
        public Pointer Pointer;
        public Held<Node> Origin;
        public Held<Node> Claimed;
        public Held<Node> Moved;
        public Vector2 Axes;
        public Vector2 Start;
        public Vector2 Last;
        public Vector2 Sampled;
        public TimeSpan SampledAt;
        public Vector2 Velocity;
        public bool Explicit;
    }
}
