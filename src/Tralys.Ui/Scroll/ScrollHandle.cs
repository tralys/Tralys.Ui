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
    ScrollOffset Offset,
    ScrollOffset OffsetDelta,
    ScrollSize Extent,
    ScrollSize ExtentDelta,
    ScrollSize Viewport,
    ScrollSize ViewportDelta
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
    public ScrollOffset Offset => Cell?.Offset ?? default;

    /// <summary>The size of the area the content shows through, as of the last layout. Tracked.</summary>
    public ScrollSize Viewport => Cell?.Viewport ?? default;

    /// <summary>The size of the content, padding included, as of the last layout. Tracked.</summary>
    public ScrollSize Extent => Cell?.Extent ?? default;

    /// <summary>Whether the handle is none: the default, or one whose owner has unmounted.</summary>
    public bool IsNone => Cell is null;

    /// <summary>Scrolls to <paramref name="x"/> and <paramref name="y"/> at the next layout, clamped there; a null axis
    /// stays where it is. With <paramref name="animate"/> it glides there while the context's <c>SmoothScrolling</c>
    /// is on; otherwise it moves at once, stopping any glide or coast.</summary>
    public void ScrollTo(double? x, double? y, bool animate = false) =>
        Cell?.ScrollTo(x, y, animate);

    /// <summary>Scrolls by <paramref name="delta"/> at the next layout, clamped there.</summary>
    public void ScrollBy(ScrollOffset delta, bool animate = false) =>
        Cell?.ScrollBy(delta, animate);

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
        var max = Cell?.Max ?? default;
        return Moves(delta.X, offset.X, max.X) || Moves(delta.Y, offset.Y, max.Y);
    }

    static bool Moves(float delta, double offset, double max) =>
        delta != 0f && (delta > 0f ? offset < max : offset > 0d);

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
    internal ScrollOffset Current;
    internal Size ViewportSize;
    internal ScrollSize ExtentSize;
    internal ScrollOffset Max;
    internal ScrollOffset ReportedOffset;
    internal ScrollSize ReportedExtent;
    internal Size ReportedViewport;
    internal bool NoticeQueued;
    internal bool HasRequest;
    internal double? RequestX;
    internal double? RequestY;
    internal ScrollOffset RequestBy;
    internal bool RequestAnimate;
    internal bool ToEnd;
    internal int ToIndex = -1;
    internal ScrollAlign ToIndexAlign;
    internal bool ToIndexAnimate;
    internal bool ToIndexShown;
    internal int ToIndexAsked = -1;
    internal bool ToEndAsked;
    internal ScrollMotion Motion;
    internal bool Moving;
    internal ScrollOffset GlideFrom;
    internal ScrollOffset GlideTo;
    internal TimeSpan GlideStart;
    internal int GlideIndex = -1;
    internal ScrollAlign GlideAlign;
    internal Vector2 CoastVelocity;
    internal TimeSpan CoastTime;

    ref ObserverSet IObservable.Observers => ref _observers;

    internal ScrollHandle Handle => new(this);

    public ScrollOffset Offset
    {
        get
        {
            Observation.Read(this, 0);
            return Current;
        }
    }

    public ScrollSize Viewport
    {
        get
        {
            Observation.Read(this, 0);
            return ViewportSize;
        }
    }

    public ScrollSize Extent
    {
        get
        {
            Observation.Read(this, 0);
            return ExtentSize;
        }
    }

    public void ScrollTo(double? x, double? y, bool animate)
    {
        if (x is { } toX)
        {
            RequestX = toX;
            RequestBy = RequestBy with { X = 0d };
        }
        if (y is { } toY)
        {
            RequestY = toY;
            RequestBy = RequestBy with { Y = 0d };
        }
        Request(animate);
    }

    public void ScrollBy(ScrollOffset delta, bool animate)
    {
        RequestBy += delta;
        Request(animate);
    }

    public void ScrollToEnd()
    {
        ClearRequests();
        ToEnd = ToEndAsked = true;
        StopMotion();
        Invalidate();
    }

    public void PageBy(int pages)
    {
        var view = ViewportSize;
        RequestBy += ScrollsVertically()
            ? new ScrollOffset(0d, pages * (double)view.Height)
            : new ScrollOffset(pages * (double)view.Width, 0d);
        Request(animate: false);
    }

    public void ScrollToIndex(int index, ScrollAlign align, bool animate)
    {
        if (index < 0)
            return;
        // Following the list's changes takes the index it shows the item at now, where it shows it.
        var shown = Node?.Payload is ListPayload list ? list.ShownIndex(index) : -1;
        ScrollToIndex(shown >= 0 ? shown : index, align, animate, shown: shown >= 0);
        ToIndexAsked = index;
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

    // What the app asked since the last layout is asked of the new items, by the index as given; what the list asked for
    // itself was a row of the old ones.
    internal void Restart(bool first)
    {
        if (ToIndex >= 0 && ToIndexAsked >= 0)
        {
            ToIndex = ToIndexAsked;
            ToIndexShown = false;
        }
        else if (!first)
            ToIndex = -1;
        ToEnd &= ToEndAsked;
        StopMotion();
        Current = default;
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
            ToIndexAsked = ToIndexAsked,
            Motion = Motion,
            GlideFrom = GlideFrom,
            GlideTo = GlideTo,
            GlideStart = GlideStart,
            GlideIndex = GlideIndex,
            GlideAlign = GlideAlign,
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
        ToIndexAsked = mark.ToIndexAsked;
        Motion = mark.Motion;
        GlideFrom = mark.GlideFrom;
        GlideTo = mark.GlideTo;
        GlideStart = mark.GlideStart;
        GlideIndex = mark.GlideIndex;
        GlideAlign = mark.GlideAlign;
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
        ToIndexAsked = -1;
        ToEndAsked = false;
    }

    internal void Invalidate()
    {
        if (Node is { View: { } view } node)
            view.InvalidateArrange(node);
    }

    internal void StopMotion()
    {
        GlideIndex = -1;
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
            ? ScrollGutter.Overflows((float)ExtentSize.Height, ViewportSize.Height)
            : ScrollGutter.Overflows((float)ExtentSize.Width, ViewportSize.Width);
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
        ViewportSize = default;
        ExtentSize = default;
        Max = default;
        ReportedOffset = default;
        ReportedExtent = default;
        ReportedViewport = default;
        NoticeQueued = false;
        ClearRequests();
        ToEnd = false;
        ToIndexAlign = default;
        ToIndexAnimate = false;
        Motion = ScrollMotion.None;
        Moving = false;
        GlideFrom = GlideTo = default;
        GlideIndex = -1;
        GlideAlign = default;
        CoastVelocity = default;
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
    public ScrollOffset Current;
    public bool HasRequest;
    public double? RequestX;
    public double? RequestY;
    public ScrollOffset RequestBy;
    public bool RequestAnimate;
    public bool ToEnd;
    public int ToIndex;
    public ScrollAlign ToIndexAlign;
    public bool ToIndexAnimate;
    public bool ToIndexShown;
    public int ToIndexAsked;
    public ScrollMotion Motion;
    public ScrollOffset GlideFrom;
    public ScrollOffset GlideTo;
    public TimeSpan GlideStart;
    public int GlideIndex;
    public ScrollAlign GlideAlign;
    public Vector2 CoastVelocity;
    public TimeSpan CoastTime;
}
