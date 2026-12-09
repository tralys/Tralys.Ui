using System.Numerics;

namespace Tralys.Ui;

public sealed partial class UiView
{
    const float NotchLength = 48f;
    const float GlideSeconds = 0.15f;
    const float CoastSlowing = 1000f;
    const float EdgeZone = 32f;
    const float EdgeSpeed = 600f;
    const float OriginStep = 65536f;

    ValueList<ScrollCell> _scrollMotions;
    ValueList<Held<ScrollCell>> _scrollNotices;
    ValueList<Reveal> _reveals;
    ValueList<Node> _followers;

    TimeSpan? _edgeScrolled;

    internal bool ScrollSettled =>
        _scrollMotions.Count == 0 && _reveals.Count == 0 && EdgeScroller(out _) is null;

    internal void InvalidateArrange(Node node) => MarkLayoutUp(node, measure: false);

    internal static Matrix3x2 ContentToView(Node node) =>
        node.ScrollApplied == default
            ? node.FrameToView
            : Matrix3x2.CreateTranslation(-node.ScrollApplied) * node.FrameToView;

    internal static Matrix3x2 ContentSnappedToView(Node node) =>
        node.ScrollApplied == default
            ? node.SnappedToView
            : Matrix3x2.CreateTranslation(-node.ScrollApplied) * node.SnappedToView;

    internal void BindScroller(Node node, ScrollCell? cell)
    {
        if (node.Scroller is not null)
            ReleaseScroller(node);
        if (cell is null)
        {
            cell = Pool.Rent<ScrollCell>();
            cell.Implicit = true;
        }
        else if (cell.Node is { } other && other != node)
            DropScroller(other);
        cell.Node = node;
        node.Scroller = cell;
        InvalidateArrange(node);
    }

    internal void DropScroller(Node node)
    {
        ReleaseScroller(node);
        if (node.ScrollApplied != default || node.ScrollOrigin != default)
        {
            node.ScrollApplied = node.ScrollOrigin = default;
            InvalidateArrange(node);
        }
    }

    void ReleaseScroller(Node node)
    {
        if (node.Scroller is not { } cell)
            return;
        node.Scroller = null;
        cell.Node = null;
        cell.StopMotion();
        if (cell.Implicit)
        {
            cell.Reset();
            Pool<ScrollCell>.Return(cell);
        }
    }

    internal void UnbindScroller(ScrollCell cell)
    {
        if (cell.Node is not { } node || node.Scroller != cell)
            return;
        node.Scroller = null;
        cell.Node = null;
        if (node.ScrollApplied != default || node.ScrollOrigin != default)
        {
            node.ScrollApplied = node.ScrollOrigin = default;
            InvalidateArrange(node);
        }
    }

    void DetachScroll(Node node)
    {
        if (node.Scroller is not null)
            ReleaseScroller(node);
        if (node.ScrollProps.Lead is not null)
        {
            var at = _followers.IndexOf(node);
            if (at >= 0)
                _followers.RemoveAtSwap(at);
        }
    }

    internal void Followed(Node node, bool following)
    {
        var at = _followers.IndexOf(node);
        if (following && at < 0)
            _followers.Add(node);
        else if (!following && at >= 0)
            _followers.RemoveAtSwap(at);
    }

    static Size ViewportOf(Node node)
    {
        var box = PaddingBox(node, Own(node, node.Frame.Size));
        return new Size(MathF.Max(0f, box.Width), MathF.Max(0f, box.Height));
    }

    static Vector2 MaxOffset(Node node, Size viewport, Size extent)
    {
        var max = new Vector2(
            node.ScrollsX ? MathF.Max(0f, extent.Width - viewport.Width) : 0f,
            node.ScrollsY ? MathF.Max(0f, extent.Height - viewport.Height) : 0f
        );
        if (
            node.ScrollsX
            && node.ScrollProps.Lead is { Node: { ScrollsX: true } } lead
            && lead != node.Scroller
        )
            max.X = MathF.Max(0f, lead.ExtentSize.Width - lead.ViewportSize.Width);
        return max;
    }

    static Vector2 MaxOffset(Node node, ScrollCell cell) =>
        MaxOffset(node, cell.ViewportSize, cell.ExtentSize);

    static Vector2 Clamp(Vector2 offset, Vector2 max) =>
        new(
            float.IsFinite(offset.X) ? Math.Clamp(offset.X, 0f, max.X) : 0f,
            float.IsFinite(offset.Y) ? Math.Clamp(offset.Y, 0f, max.Y) : 0f
        );

    Vector2 SnapOffset(Vector2 offset) => new(SnapEdge(offset.X), SnapEdge(offset.Y));

    void ScrollerArranged(Node node, ScrollCell cell)
    {
        var border = node.Layout.Border;
        var content = node.ContentExtent;
        var extent = new Size(
            MathF.Max(0f, content.Right - border.Left),
            MathF.Max(0f, content.Bottom - border.Top)
        );
        var viewport = ViewportOf(node);
        cell.ViewportSize = viewport;
        cell.ExtentSize = extent;
        var max = MaxOffset(node, viewport, extent);
        ResolveRequests(node, cell, max);
        if (cell.ToEnd)
            cell.Current = EndOf(node, cell.Current, max);
        SettleOffset(node, cell, max);
    }

    static Vector2 EndOf(Node node, Vector2 offset, Vector2 max) =>
        node.ScrollsY ? new Vector2(offset.X, max.Y) : new Vector2(max.X, offset.Y);

    internal void ResolveRequests(Node node, ScrollCell cell, Vector2 max)
    {
        if (!cell.HasRequest)
            return;
        var gliding = cell.Motion == ScrollMotion.Glide;
        var from = cell.RequestAnimate && gliding ? cell.GlideTo : cell.Current;
        var target = Clamp(
            new Vector2(
                (cell.RequestX ?? from.X) + cell.RequestBy.X,
                (cell.RequestY ?? from.Y) + cell.RequestBy.Y
            ),
            max
        );
        var animate = cell.RequestAnimate && Context.SmoothScrolling;
        var acrossX = cell.RequestX is not null || cell.RequestBy.X != 0f;
        cell.HasRequest = false;
        cell.RequestX = cell.RequestY = null;
        cell.RequestBy = default;
        cell.RequestAnimate = false;
        MoveTo(cell, target, animate);
        if (acrossX)
            SyncLead(node, cell, target.X);
    }

    internal void MoveTo(ScrollCell cell, Vector2 to, bool animate)
    {
        if (animate)
            GlideTo(cell, to);
        else
        {
            cell.StopMotion();
            cell.Current = to;
        }
    }

    void SyncLead(Node node, ScrollCell cell, float x)
    {
        if (node.ScrollProps.Lead is not { Node: { } leadNode } lead || lead == cell)
            return;
        lead.StopMotion();
        lead.Current = new Vector2(Math.Clamp(x, 0f, MaxOffset(leadNode, lead).X), lead.Current.Y);
        InvalidateArrange(leadNode);
    }

    internal void SettleOffset(Node node, ScrollCell cell, Vector2 max)
    {
        if (node.ScrollProps.Lead is { } lead && lead != cell)
            cell.Current = new Vector2(lead.Current.X, cell.Current.Y);
        cell.Current = Clamp(cell.Current, max);
        if (cell.Motion == ScrollMotion.Glide)
            cell.GlideTo = Clamp(cell.GlideTo, max);
        var snapped = SnapOffset(cell.Current);
        var origin = node.Kind == NodeKind.VirtualList ? OriginOf(snapped) : default;
        var applied = snapped - origin;
        if (applied != node.ScrollApplied || origin != node.ScrollOrigin)
        {
            var movedX = snapped.X != node.ScrollOrigin.X + node.ScrollApplied.X;
            node.ScrollApplied = applied;
            node.ScrollOrigin = origin;
            if (node.Kind != NodeKind.VirtualList)
                ShiftChildren(node);
            _compositeDirty = true;
            if (movedX)
                LeadMoved(cell);
        }
        QueueScrollNotice(cell);
    }

    // A list lays its rows out from here, so a row far down a long list keeps the fractions a float that large drops.
    static Vector2 OriginOf(Vector2 offset) =>
        new(
            MathF.Floor(offset.X / OriginStep) * OriginStep,
            MathF.Floor(offset.Y / OriginStep) * OriginStep
        );

    void LeadMoved(ScrollCell lead)
    {
        for (var i = 0; i < _followers.Count; i++)
        {
            var follower = _followers[i];
            if (follower.ScrollProps.Lead == lead && follower.Scroller != lead)
                InvalidateArrange(follower);
        }
    }

    void ShiftChildren(Node node)
    {
        var start = _layoutChildren.Count;
        CollectChildren(node, ref _layoutChildren);
        var toView = ContentToView(node);
        var snapped = ContentSnappedToView(node);
        for (var i = start; i < _layoutChildren.Count; i++)
            Shift(_layoutChildren[i], toView, snapped);
        _layoutChildren.Truncate(start);
    }

    void Shift(Node node, in Matrix3x2 parentToView, in Matrix3x2 parentSnapped)
    {
        if (!node.Arranged || node.ArrangedParent == parentToView)
            return;
        var view = Snap(node.Frame.TransformedBy(parentToView));
        node._viewBounds = view;
        node.ArrangedParent = parentToView;
        SetTransforms(node, parentToView, parentSnapped);
        node.Ref?.LaidOut(view);
        ShiftChildren(node);
    }

    void QueueScrollNotice(ScrollCell cell)
    {
        if (
            cell.NoticeQueued
            || (
                cell.Current == cell.ReportedOffset
                && cell.ExtentSize == cell.ReportedExtent
                && cell.ViewportSize == cell.ReportedViewport
            )
        )
            return;
        cell.NoticeQueued = true;
        _scrollNotices.Add(new Held<ScrollCell>(cell));
    }

    void DeliverScrollNotices()
    {
        for (var i = 0; i < _scrollNotices.Count; i++)
        {
            if (_scrollNotices[i].Item is not { } cell)
                continue;
            cell.NoticeQueued = false;
            var change = new ScrollChange(
                cell.Current,
                cell.Current - cell.ReportedOffset,
                cell.ExtentSize,
                new Size(
                    cell.ExtentSize.Width - cell.ReportedExtent.Width,
                    cell.ExtentSize.Height - cell.ReportedExtent.Height
                ),
                cell.ViewportSize,
                new Size(
                    cell.ViewportSize.Width - cell.ReportedViewport.Width,
                    cell.ViewportSize.Height - cell.ReportedViewport.Height
                )
            );
            cell.ReportedOffset = cell.Current;
            cell.ReportedExtent = cell.ExtentSize;
            cell.ReportedViewport = cell.ViewportSize;
            cell.Notify();
            if (cell.Node is { IsMounted: true } node)
                node.ScrollProps.OnScrollChange.Invoke(change);
        }
        _scrollNotices.Clear();
    }

    void GlideTo(ScrollCell cell, Vector2 target)
    {
        if (target == cell.Current)
        {
            cell.StopMotion();
            return;
        }
        cell.Motion = ScrollMotion.Glide;
        cell.GlideFrom = cell.Current;
        cell.GlideTo = target;
        cell.GlideStart = Context.Now;
        AddMotion(cell);
    }

    void Coast(ScrollCell cell, Vector2 velocity)
    {
        cell.Motion = ScrollMotion.Coast;
        cell.CoastVelocity = velocity;
        cell.CoastTime = Context.Now;
        AddMotion(cell);
    }

    void AddMotion(ScrollCell cell)
    {
        if (cell.Moving)
            return;
        cell.Moving = true;
        _scrollMotions.Add(cell);
    }

    internal void AdvanceScroll(TimeSpan now)
    {
        if (EdgeScroller(out var velocity) is { Scroller: { } edged } edging)
        {
            var seconds = _edgeScrolled is { } since ? (float)(now - since).TotalSeconds : 0f;
            _edgeScrolled = now;
            if (seconds > 0f)
            {
                edged.StopMotion();
                edged.ToEnd = false;
                edged.Current = Clamp(edged.Current + velocity * seconds, MaxOffset(edging, edged));
                Scrolled(edging, edged);
            }
        }
        else
            _edgeScrolled = null;
        for (var i = _scrollMotions.Count - 1; i >= 0; i--)
        {
            var cell = _scrollMotions[i];
            if (cell.Motion == ScrollMotion.None || cell.Node is not { } node)
            {
                cell.Moving = false;
                cell.StopMotion();
                _scrollMotions.RemoveAtSwap(i);
                continue;
            }
            if (cell.Motion == ScrollMotion.Glide)
                StepGlide(cell, now);
            else
                StepCoast(node, cell, now);
            InvalidateArrange(node);
        }
    }

    Node? EdgeScroller(out Vector2 velocity)
    {
        velocity = default;
        if (!DragDropActive)
            return null;
        var at = DragDropPosition;
        for (var node = HitAt(at); node is not null; node = node._parent)
        {
            if (node.ActiveScroller is { } cell)
            {
                var max = MaxOffset(node, cell);
                var view = node.ViewBounds;
                var border = node.Layout.Border;
                velocity = new Vector2(
                    node.ScrollsX
                        ? EdgeSpeedAlong(
                            at.X,
                            view.X + border.Left,
                            view.Right - border.Right,
                            cell.Current.X,
                            max.X
                        )
                        : 0f,
                    node.ScrollsY
                        ? EdgeSpeedAlong(
                            at.Y,
                            view.Y + border.Top,
                            view.Bottom - border.Bottom,
                            cell.Current.Y,
                            max.Y
                        )
                        : 0f
                );
                if (velocity != default)
                    return node;
            }
            if (KeepsPans(node))
                break;
        }
        return null;
    }

    static float EdgeSpeedAlong(float at, float start, float end, float offset, float max)
    {
        var zone = MathF.Min(EdgeZone, (end - start) / 4f);
        if (!(zone > 0f))
            return 0f;
        if (at < start + zone && offset > 0f)
            return -EdgeSpeed * Math.Clamp(1f - (at - start) / zone, 0f, 1f);
        if (at > end - zone && offset < max)
            return EdgeSpeed * Math.Clamp(1f - (end - at) / zone, 0f, 1f);
        return 0f;
    }

    static void StepGlide(ScrollCell cell, TimeSpan now)
    {
        var t = (float)(now - cell.GlideStart).TotalSeconds / GlideSeconds;
        if (!(t < 1f))
        {
            cell.Current = cell.GlideTo;
            cell.StopMotion();
            return;
        }
        var left = 1f - MathF.Max(0f, t);
        var eased = 1f - left * left * left;
        cell.Current = cell.GlideFrom + (cell.GlideTo - cell.GlideFrom) * eased;
    }

    static void StepCoast(Node node, ScrollCell cell, TimeSpan now)
    {
        var seconds = (float)(now - cell.CoastTime).TotalSeconds;
        cell.CoastTime = now;
        if (!(seconds > 0f))
            return;
        var max = MaxOffset(node, cell);
        var velocity = cell.CoastVelocity;
        var moved = cell.Current + velocity * seconds;
        var clamped = Clamp(moved, max);
        if (clamped.X != moved.X)
            velocity.X = 0f;
        if (clamped.Y != moved.Y)
            velocity.Y = 0f;
        cell.Current = clamped;
        var speed = velocity.Length();
        var slowed = speed - CoastSlowing * seconds;
        if (!(slowed > 0f))
        {
            cell.StopMotion();
            return;
        }
        cell.CoastVelocity = velocity * (slowed / speed);
    }

    /// <summary>A wheel turn at <paramref name="at"/>, in view pixels: <paramref name="notches"/> positive Y away from
    /// the user, which scrolls toward the top, and positive X to the right.</summary>
    /// <returns>Whether the UI took it.</returns>
    public bool Wheel(Vector2 at, Vector2 notches, ModifierKeys m)
    {
        using var entered = BeginInput();
        UseDevice(InputDevice.KeyboardMouse);
        var position = at / _scale;
        var target =
            (FindState(Pointer.Mouse) is { } mouse ? Live(mouse.Captor) : null) ?? HitAt(position);
        if (target is null)
            return PressDismissesAny(position, null);
        if ((target._states & InputStates.Disabled) != 0)
            return PressDismissesAny(position, null) || !IsViewRoot(target);

        var e = new WheelEvent(notches, m, position, target);
        for (var node = target; node is not null && !e.Stopped; node = node._parent)
        {
            if (node.Interaction?.Props.OnWheel is { IsEmpty: false } handler)
            {
                e.Position = LocalPosition(node, position);
                handler.Invoke(ref e);
            }
            if (KeepsPans(node))
                break;
        }

        var taken =
            e.Stopped || e.Prevented || PressDismissesAny(position, null) || !IsViewRoot(target);
        if (!e.Prevented && WheelScroll(target, notches))
            taken = true;
        return taken;
    }

    internal bool WheelScroll(Node target, Vector2 notches)
    {
        if (WheelPick(target, notches, out var to) is not { Scroller: { } cell } node)
            return false;
        cell.ToEnd = false;
        MoveTo(cell, to, Context.SmoothScrolling);
        Scrolled(node, cell);
        return true;
    }

    internal bool WheelScrollsWithin(Node scroller, in WheelEvent e) =>
        !e.Prevented
        && e.Target is { } target
        && WheelPick(target, e.Notches, out _) is { } picked
        && scroller.IsAncestorOrSelfOf(picked);

    Node? WheelPick(Node target, Vector2 notches, out Vector2 to)
    {
        var delta = new Vector2(notches.X * NotchLength, -notches.Y * NotchLength);
        var x = MathF.Abs(delta.X);
        var y = MathF.Abs(delta.Y);
        if (x > y && WheelPick(target, delta, leadX: true, leadY: false, out to) is { } across)
            return across;
        if (y > x && WheelPick(target, delta, leadX: false, leadY: true, out to) is { } down)
            return down;
        return WheelPick(target, delta, leadX: true, leadY: true, out to);
    }

    Node? WheelPick(Node target, Vector2 delta, bool leadX, bool leadY, out Vector2 to)
    {
        for (var node = target; node is not null; node = node._parent)
        {
            if (node.ActiveScroller is { } cell)
            {
                var max = MaxOffset(node, cell);
                var from = cell.Motion == ScrollMotion.Glide ? cell.GlideTo : cell.Current;
                var alongX = CanMove(node.ScrollsX, delta.X, from.X, max.X);
                var alongY = CanMove(node.ScrollsY, delta.Y, from.Y, max.Y);
                if (leadX && alongX || leadY && alongY)
                {
                    to = Clamp(
                        from + new Vector2(alongX ? delta.X : 0f, alongY ? delta.Y : 0f),
                        max
                    );
                    return node;
                }
            }
            if (KeepsPans(node))
                break;
        }
        to = default;
        return null;
    }

    static bool CanMove(bool scrolls, float delta, float from, float max) =>
        scrolls && delta != 0f && (delta > 0f ? from < max : from > 0f);

    void Scrolled(Node node, ScrollCell cell)
    {
        SyncLead(node, cell, cell.Motion == ScrollMotion.Glide ? cell.GlideTo.X : cell.Current.X);
        InvalidateArrange(node);
    }

    internal void RequestReveal(Node node, ScrollAlign align, bool animate) =>
        _reveals.Add(new Reveal(new Held<Node>(node), align, animate));

    void SettleScroll()
    {
        for (var i = 0; i < _reveals.Count; i++)
        {
            var reveal = _reveals[i];
            if (reveal.Node.Item is { IsMounted: true } node)
                RevealNow(node, reveal.Align, reveal.Animate);
        }
        _reveals.Clear();
        for (var round = 0; round < 4 && LayoutPending(); round++)
        {
            Layout();
            PlaceLayers(beforePaint: false);
        }
    }

    bool LayoutPending()
    {
        if ((_root.Dirty & Dirty.Layout) != 0)
            return true;
        for (var i = 0; i < _layers.Count; i++)
        {
            if ((_layers[i].Dirty & Dirty.Layout) != 0 && Drawn(_layers[i]))
                return true;
        }
        return false;
    }

    void RevealNow(Node target, ScrollAlign align, bool animate)
    {
        for (var container = target._parent; container is not null; container = container._parent)
        {
            if (container.Kind == NodeKind.Layer)
                break;
            if (container.ActiveScroller is not { } cell || !container.Arranged)
                continue;
            var rect = DrawnIn(target, container);
            var border = container.Layout.Border;
            var viewport = cell.ViewportSize;
            var delta = new Vector2(
                container.ScrollsX
                    ? Reach(rect.X, rect.Right, border.Left, border.Left + viewport.Width, align)
                    : 0f,
                container.ScrollsY
                    ? Reach(rect.Y, rect.Bottom, border.Top, border.Top + viewport.Height, align)
                    : 0f
            );
            if (delta == default)
                continue;
            var to = Clamp(SnapOffset(Heading(cell)) + delta, MaxOffset(container, cell));
            cell.ToEnd = false;
            MoveTo(cell, to, animate && Context.SmoothScrolling);
            Scrolled(container, cell);
        }
    }

    internal static float Reach(
        float start,
        float end,
        float viewStart,
        float viewEnd,
        ScrollAlign align
    ) =>
        align switch
        {
            ScrollAlign.Start => start - viewStart,
            ScrollAlign.End => end - viewEnd,
            ScrollAlign.Center => (start + end - viewStart - viewEnd) / 2f,
            _ => start < viewStart || end - start > viewEnd - viewStart ? start - viewStart
            : end > viewEnd ? end - viewEnd
            : 0f,
        };

    Rect DrawnIn(Node target, Node container)
    {
        var matrix = Matrix3x2.Identity;
        for (var node = target; node is not null && node != container; node = node._parent)
        {
            if (node.IsTransparent)
                continue;
            matrix *= LocalTransform(node);
            if (node.LayoutParent is { Scroller: { } parentScroll } parent)
                matrix *= Matrix3x2.CreateTranslation(
                    parent.ScrollOrigin - SnapOffset(Heading(parentScroll))
                );
        }
        return new Rect(FrameSize(target)).TransformedBy(matrix);
    }

    static Vector2 Heading(ScrollCell cell) =>
        cell.Motion == ScrollMotion.Glide ? cell.GlideTo : cell.Current;

    readonly record struct Reveal(Held<Node> Node, ScrollAlign Align, bool Animate);
}
