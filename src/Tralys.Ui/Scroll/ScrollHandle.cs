using System.Numerics;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

/// <summary>Where a target lands in the viewport when scrolled to. <see cref="Nearest"/> scrolls as little as
/// possible: not at all when the target is wholly shown.</summary>
public enum ScrollAlign : byte
{
    Nearest,
    Start,
    Center,
    End,
}

/// <summary>Which ways a touch pans a scroll container.</summary>
public enum Panning : byte
{
    /// <summary>Claims a move by its dominant axis, then pans both ways.</summary>
    Both,

    /// <summary>Never pans by touch.</summary>
    None,

    /// <summary>Claims a mostly horizontal move and pans only horizontally.</summary>
    HorizontalOnly,

    /// <summary>Claims a mostly vertical move and pans only vertically.</summary>
    VerticalOnly,

    /// <summary>Claims a mostly horizontal move, then pans both ways.</summary>
    HorizontalFirst,

    /// <summary>Claims a mostly vertical move, then pans both ways.</summary>
    VerticalFirst,
}

/// <summary>What one layout changed in a scroll container: the new offset, extent and viewport, each with the change
/// from the last report.</summary>
public readonly record struct ScrollChange(
    Vector2 Offset,
    Vector2 OffsetDelta,
    Size Extent,
    Size ExtentDelta,
    Size Viewport,
    Size ViewportDelta
);

/// <summary>A scroll container's position, and requests to move it, as <c>ui.ScrollHandle</c> returns it. Each container
/// has one, the one it was given as its <c>scroll</c> or its own. Reads are tracked and render again in the next update.
/// The default handle is none, and so is one whose owner has unmounted: it reads zero and ignores requests.</summary>
[FramePath]
public readonly struct ScrollHandle : IEquatable<ScrollHandle>, IHandle
{
    readonly Held<ScrollCell> _cell;

    internal ScrollHandle(ScrollCell cell) => _cell = new Held<ScrollCell>(cell);

    internal ScrollCell? Cell => _cell.Item;

    /// <summary>How far the content is scrolled from its start. Tracked.</summary>
    public Vector2 Offset => Cell?.Offset ?? default;

    /// <summary>The size of the area the content shows through, as of the last layout. Tracked.</summary>
    public Size Viewport => Cell?.Viewport ?? default;

    /// <summary>The size of the content, padding included, as of the last layout. Tracked.</summary>
    public Size Extent => Cell?.Extent ?? default;

    /// <summary>Whether the handle is none: the default, or one whose owner has unmounted.</summary>
    public bool IsNone => Cell is null;

    /// <summary>Scrolls to <paramref name="x"/> and <paramref name="y"/> at the next layout, clamped there; a null axis
    /// stays where it is. With <paramref name="animate"/> it glides there while the context's <c>SmoothScrolling</c>
    /// is on; otherwise it moves at once, stopping any glide or coast.</summary>
    public void ScrollTo(float? x, float? y, bool animate = false) => Cell?.ScrollTo(x, y, animate);

    /// <summary>Scrolls by <paramref name="delta"/> at the next layout, clamped there.</summary>
    public void ScrollBy(Vector2 delta, bool animate = false) => Cell?.ScrollBy(delta, animate);

    /// <summary>Scrolls to the end, as the next layout settles it, and stays at the end while what comes before it
    /// changes size, until scrolled elsewhere.</summary>
    public void ScrollToEnd() => Cell?.ScrollToEnd();

    /// <summary>Scrolls by <paramref name="pages"/> viewports along the scrolling axis, at once.</summary>
    public void PageBy(int pages) => Cell?.PageBy(pages);

    /// <summary>Scrolls a <c>VirtualList</c> to show its item at <paramref name="index"/>, realizing it, at the next
    /// layout. An index out of range is ignored.</summary>
    public void ScrollToIndex(int index, ScrollAlign align = default, bool animate = false) =>
        Cell?.ScrollToIndex(index, align, animate);

    internal void ScrollToShown(int index, ScrollAlign align = default) =>
        Cell?.ScrollToShown(index, align);

    internal bool CanScroll(Vector2 delta)
    {
        var offset = Offset;
        var extent = Extent;
        var viewport = Viewport;
        return Moves(delta.X, offset.X, extent.Width - viewport.Width)
            || Moves(delta.Y, offset.Y, extent.Height - viewport.Height);
    }

    static bool Moves(float delta, float offset, float max) =>
        delta != 0f && (delta > 0f ? offset < max : offset > 0f);

    public bool Equals(ScrollHandle other) => _cell.Equals(other._cell);

    public override bool Equals(object? obj) => obj is ScrollHandle other && Equals(other);

    public override int GetHashCode() => _cell.GetHashCode();

    public static bool operator ==(ScrollHandle left, ScrollHandle right) => left.Equals(right);

    public static bool operator !=(ScrollHandle left, ScrollHandle right) => !left.Equals(right);
}

[FramePath]
internal sealed class ScrollCell : Pooled, IObservable, ICell
{
    ObserverSet _observers;
    internal Node? Node;
    internal bool Implicit;
    internal Vector2 Current;
    internal Size ViewportSize;
    internal Size ExtentSize;
    internal Vector2 ReportedOffset;
    internal Size ReportedExtent;
    internal Size ReportedViewport;
    internal bool NoticeQueued;
    internal bool HasRequest;
    internal float? RequestX;
    internal float? RequestY;
    internal Vector2 RequestBy;
    internal bool RequestAnimate;
    internal bool ToEnd;
    internal int ToIndex = -1;
    internal ScrollAlign ToIndexAlign;
    internal bool ToIndexAnimate;
    internal bool ToIndexShown;
    internal ScrollMotion Motion;
    internal bool Moving;
    internal Vector2 GlideFrom;
    internal Vector2 GlideTo;
    internal TimeSpan GlideStart;
    internal Vector2 CoastVelocity;
    internal TimeSpan CoastTime;

    ref ObserverSet IObservable.Observers => ref _observers;

    internal ScrollHandle Handle => new(this);

    public Vector2 Offset
    {
        get
        {
            Observation.Read(this, 0);
            return Current;
        }
    }

    public Size Viewport
    {
        get
        {
            Observation.Read(this, 0);
            return ViewportSize;
        }
    }

    public Size Extent
    {
        get
        {
            Observation.Read(this, 0);
            return ExtentSize;
        }
    }

    public void ScrollTo(float? x, float? y, bool animate)
    {
        if (x is { } toX)
        {
            RequestX = toX;
            RequestBy.X = 0f;
        }
        if (y is { } toY)
        {
            RequestY = toY;
            RequestBy.Y = 0f;
        }
        Request(animate);
    }

    public void ScrollBy(Vector2 delta, bool animate)
    {
        RequestBy += delta;
        Request(animate);
    }

    public void ScrollToEnd()
    {
        ClearRequests();
        ToEnd = true;
        StopMotion();
        Invalidate();
    }

    public void PageBy(int pages)
    {
        var view = ViewportSize;
        RequestBy += ScrollsVertically()
            ? new Vector2(0f, pages * view.Height)
            : new Vector2(pages * view.Width, 0f);
        Request(animate: false);
    }

    public void ScrollToIndex(int index, ScrollAlign align, bool animate)
    {
        if (index >= 0)
            ScrollToIndex(index, align, animate, shown: false);
    }

    internal void ScrollToShown(int index, ScrollAlign align = default)
    {
        if (index >= 0)
            ScrollToIndex(index, align, animate: false, shown: true);
    }

    void ScrollToIndex(int index, ScrollAlign align, bool animate, bool shown)
    {
        ClearRequests();
        ToEnd = false;
        ToIndex = index;
        ToIndexAlign = align;
        ToIndexAnimate = animate;
        ToIndexShown = shown;
        if (!animate)
            StopMotion();
        Invalidate();
    }

    internal void Rewind()
    {
        ClearRequests();
        ToEnd = false;
        StopMotion();
        Current = default;
    }

    internal ScrollMark Mark() =>
        new()
        {
            Current = Current,
            HasRequest = HasRequest,
            RequestX = RequestX,
            RequestY = RequestY,
            RequestBy = RequestBy,
            RequestAnimate = RequestAnimate,
            ToEnd = ToEnd,
            ToIndex = ToIndex,
            ToIndexAlign = ToIndexAlign,
            ToIndexAnimate = ToIndexAnimate,
            ToIndexShown = ToIndexShown,
            Motion = Motion,
            GlideFrom = GlideFrom,
            GlideTo = GlideTo,
            GlideStart = GlideStart,
            CoastVelocity = CoastVelocity,
            CoastTime = CoastTime,
        };

    // Moving stays: it records the cell's place in the view's motion list, which a mark does not undo.
    internal void Restore(in ScrollMark mark)
    {
        Current = mark.Current;
        HasRequest = mark.HasRequest;
        RequestX = mark.RequestX;
        RequestY = mark.RequestY;
        RequestBy = mark.RequestBy;
        RequestAnimate = mark.RequestAnimate;
        ToEnd = mark.ToEnd;
        ToIndex = mark.ToIndex;
        ToIndexAlign = mark.ToIndexAlign;
        ToIndexAnimate = mark.ToIndexAnimate;
        ToIndexShown = mark.ToIndexShown;
        Motion = mark.Motion;
        GlideFrom = mark.GlideFrom;
        GlideTo = mark.GlideTo;
        GlideStart = mark.GlideStart;
        CoastVelocity = mark.CoastVelocity;
        CoastTime = mark.CoastTime;
    }

    internal bool ScrollsVertically() =>
        Node is not { } node || node.Layout.Overflow is not Overflow.ScrollX;

    void Request(bool animate)
    {
        ToEnd = false;
        ToIndex = -1;
        HasRequest = true;
        RequestAnimate = animate;
        if (!animate)
            StopMotion();
        Invalidate();
    }

    internal void ClearRequests()
    {
        HasRequest = false;
        RequestX = RequestY = null;
        RequestBy = default;
        RequestAnimate = false;
        ToIndex = -1;
        ToIndexShown = false;
    }

    internal void Invalidate()
    {
        if (Node is { View: { } view } node)
            view.InvalidateArrange(node);
    }

    internal void StopMotion()
    {
        if (Motion == ScrollMotion.None)
            return;
        Motion = ScrollMotion.None;
        CoastVelocity = default;
    }

    // Without a gutter the bar lies over the content and can't change its overflow, so overflow alone decides.
    internal bool AutoBarShows(bool vertical)
    {
        Observation.Read(this, 0);
        if (Node is not { } node)
            return false;
        if (node.Layout.Gutter.Keeps(vertical))
            return (vertical ? node.Gutter.Width : node.Gutter.Height) > 0f;
        return vertical
            ? ScrollGutter.Overflows(ExtentSize.Height, ViewportSize.Height)
            : ScrollGutter.Overflows(ExtentSize.Width, ViewportSize.Width);
    }

    internal void Notify() => _observers.Notify(this, 0);

    public void Release()
    {
        Node?.View?.UnbindScroller(this);
        _observers.Clear();
        Reset();
        Pool<ScrollCell>.Return(this);
    }

    internal void Reset()
    {
        Node = null;
        Implicit = false;
        Current = default;
        ViewportSize = ExtentSize = default;
        ReportedOffset = default;
        ReportedExtent = ReportedViewport = default;
        NoticeQueued = false;
        ClearRequests();
        ToEnd = false;
        ToIndexAlign = default;
        ToIndexAnimate = false;
        Motion = ScrollMotion.None;
        Moving = false;
        GlideFrom = GlideTo = CoastVelocity = default;
        GlideStart = CoastTime = default;
    }
}

internal enum ScrollMotion : byte
{
    None,
    Glide,
    Coast,
}

/// <summary>A wheel turn as it bubbles from the node under the pointer, or its captor.</summary>
[FramePath]
public ref struct WheelEvent
{
    internal bool Stopped;
    internal bool Prevented;
    internal readonly Node? Target;

    internal WheelEvent(Vector2 notches, ModifierKeys modifiers, Vector2 position, Node target)
    {
        Notches = notches;
        Modifiers = modifiers;
        Position = position;
        Target = target;
    }

    /// <summary>How far the wheel turned: positive Y away from the user, positive X to the right.</summary>
    public Vector2 Notches { get; }

    public ModifierKeys Modifiers { get; }

    /// <summary>Where the pointer is in the current handler node's border-box space.</summary>
    public Vector2 Position { get; internal set; }

    /// <summary>Marks the turn taken and stops it bubbling.</summary>
    public void StopPropagation() => Stopped = true;

    /// <summary>Marks the turn taken and keeps it from scrolling anything.</summary>
    public void PreventDefault() => Prevented = true;
}

[FramePath]
internal record struct ScrollProps
{
    public Panning Panning;
    public bool DragToPan;
    public ScrollHandle FollowScroll;
    public Callback<ScrollChange> OnScrollChange;

    public readonly ScrollCell? Lead => FollowScroll.Cell;
}

internal struct ScrollMark
{
    public Vector2 Current;
    public bool HasRequest;
    public float? RequestX;
    public float? RequestY;
    public Vector2 RequestBy;
    public bool RequestAnimate;
    public bool ToEnd;
    public int ToIndex;
    public ScrollAlign ToIndexAlign;
    public bool ToIndexAnimate;
    public bool ToIndexShown;
    public ScrollMotion Motion;
    public Vector2 GlideFrom;
    public Vector2 GlideTo;
    public TimeSpan GlideStart;
    public Vector2 CoastVelocity;
    public TimeSpan CoastTime;
}
