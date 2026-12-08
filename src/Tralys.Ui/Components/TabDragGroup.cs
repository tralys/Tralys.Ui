using System.Numerics;

namespace Tralys.Ui.Components;

/// <summary>The tab strips a tab can be dragged between: every <see cref="Tabs"/> whose
/// <see cref="TabsProps.DragGroup"/> this is, while it is mounted, each named by its
/// <see cref="TabsProps.GroupKey"/>.</summary>
/// <remarks>A dragged tab lands on the strip of the group under the pointer, in the dragging strip's view, at the gap
/// the pointer falls in between the tabs' midpoints: over the band of a strip's tab row, across its whole width, or
/// anywhere over a strip with no tabs to show, unless hit testing there reaches something lying over the strip rather
/// than in it or holding it. Where strips overlap, the one hit testing reaches there takes it, else the one later in
/// tree order. One strip at a time shows where the tab would land.</remarks>
[FramePath]
public sealed class TabDragGroup
{
    SharedList<TabsModel> _strips;
    TabsModel? _hinted;

    internal int Count => _strips.Count;

    /// <summary>The name of the strip of the group in <paramref name="view"/> under <paramref name="point"/>, in view
    /// units, and the gap the point falls in there; null over none.</summary>
    public UiKey? HitTest(UiView view, Vector2 point, out int gap) =>
        HitTest(view, point, null, out gap);

    /// <summary>As <see cref="HitTest(UiView, Vector2, out int)"/>, passing over <paramref name="exclude"/> and all
    /// within it, both as strips to land on and in hit testing: what is carried along under the pointer, as a window
    /// torn off with one tab carries its strip.</summary>
    public UiKey? HitTest(UiView view, Vector2 point, Node? exclude, out int gap) =>
        Find(view, point, exclude, out gap) is { } strip ? strip.Props.GroupKey : null;

    /// <summary>Shows where a tab would land on the strip named <paramref name="strip"/>, at <paramref name="gap"/>,
    /// hiding the landing any other strip shows; null hides them all.</summary>
    public void Hint(UiKey? strip, int gap) => Land(strip is { } key ? Named(key) : null, gap);

    internal void Join(TabsModel strip)
    {
        if (_strips.IndexOf(strip) < 0)
            _strips.Add(strip);
    }

    internal void Leave(TabsModel strip)
    {
        var at = _strips.IndexOf(strip);
        if (at >= 0)
            _strips.RemoveAt(at);
        if (_strips.Count == 0)
            _strips.Release();
        if (ReferenceEquals(_hinted, strip))
            _hinted = null;
    }

    internal void Release()
    {
        _strips.Release();
        _hinted = null;
    }

    internal TabsModel? Find(UiView view, Vector2 point, Node? exclude, out int gap)
    {
        ArgumentNullException.ThrowIfNull(view);
        gap = 0;
        if (!AnyCovers(view, point, exclude))
            return null;
        var hit = view.HitTest(point * view.Scale, exclude);
        TabsModel? found = null;
        var reached = false;
        for (var i = 0; i < _strips.Count; i++)
        {
            var strip = _strips[i];
            if (!Covers(strip, view, point, exclude))
                continue;
            var reaches = hit is not null && Within(hit, strip.Root.Node);
            if (!reaches && hit is not null && !Within(strip.Root.Node, hit))
                continue;
            if (
                found is null
                || (reaches && !reached)
                || (reaches == reached && Over(strip, found))
            )
            {
                found = strip;
                reached = reaches;
            }
        }
        if (found is not null)
            gap = found.GapAt(point.X);
        return found;
    }

    bool AnyCovers(UiView view, Vector2 point, Node? exclude)
    {
        for (var i = 0; i < _strips.Count; i++)
        {
            if (Covers(_strips[i], view, point, exclude))
                return true;
        }
        return false;
    }

    internal void Land(TabsModel? strip, int gap)
    {
        if (_hinted is { } shown && !ReferenceEquals(shown, strip))
            shown.HideSeam();
        _hinted = strip;
        strip?.ShowSeam(gap);
    }

    TabsModel? Named(UiKey key)
    {
        for (var i = 0; i < _strips.Count; i++)
        {
            if (_strips[i].Props.GroupKey == key)
                return _strips[i];
        }
        return null;
    }

    static bool Covers(TabsModel strip, UiView view, Vector2 point, Node? exclude) =>
        strip.IsShownIn(view)
        && (exclude is null || !Within(strip.Root.Node, exclude))
        && strip.Covers(point);

    static bool Over(TabsModel over, TabsModel under) =>
        over.Root.Node is { } a && under.Root.Node is { } b && TreeOrder.Before(b, a);

    static bool Within(Node? node, Node? ancestor)
    {
        for (var at = node; at is not null; at = at.Parent)
        {
            if (ReferenceEquals(at, ancestor))
                return true;
        }
        return false;
    }
}
