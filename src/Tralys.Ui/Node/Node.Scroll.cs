using System.Numerics;

namespace Tralys.Ui;

public sealed partial class Node
{
    internal ScrollCell? Scroller;
    internal ScrollProps ScrollProps;
    internal bool PansFromPressables;
    internal Vector2 ScrollApplied;
    internal ScrollOffset ScrollOrigin;
    internal bool RowFocusable;
    internal bool RowSelected;
    internal bool OwnSelected;
    internal bool SpareRow;

    internal bool ScrollsX => Layout.Overflow is Overflow.ScrollX or Overflow.Scroll;

    internal bool ScrollsY => Layout.Overflow is Overflow.ScrollY or Overflow.Scroll;

    internal bool Scrolls(bool horizontal) => horizontal ? ScrollsX : ScrollsY;

    internal ScrollCell? ActiveScroller => ScrollsX || ScrollsY ? Scroller : null;

    /// <summary>The handle of the container the node scrolls as; none when it scrolls nothing.</summary>
    public ScrollHandle Scroll => ActiveScroller?.Handle ?? default;

    internal bool IsFocusable => RowFocusable || Interaction?.Props.IsFocusable == true;

    internal bool WriteScroll(in ScrollProps props, ScrollCell? cell, bool scrolls)
    {
        var view = MountedView;
        var changed = false;
        if (!scrolls && cell is null)
        {
            if (Scroller is not null)
            {
                view.DropScroller(this);
                changed = true;
            }
        }
        else if (cell is not null ? Scroller != cell : Scroller is not { Implicit: true })
        {
            view.BindScroller(this, cell);
            changed = true;
        }
        if (ScrollProps != props)
        {
            if (ScrollProps.FollowScroll != props.FollowScroll)
            {
                view.Followed(this, !props.FollowScroll.IsNone);
                view.InvalidateArrange(this);
            }
            ScrollProps = props;
            changed = true;
        }
        return changed;
    }

    internal void SetRowSelected(bool selected)
    {
        if (RowSelected == selected)
            return;
        RowSelected = selected;
        ShowSelected();
    }

    void ResetScroll()
    {
        Scroller = null;
        ScrollProps = default;
        PansFromPressables = false;
        ScrollApplied = default;
        ScrollOrigin = default;
        RowFocusable = false;
        RowSelected = false;
        OwnSelected = false;
        SpareRow = false;
    }
}
