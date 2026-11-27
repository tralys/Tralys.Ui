using Tralys.Ui.Components;

namespace Tralys.Ui.Docking;

internal readonly record struct DockSplitViewProps
{
    public DockNode? Node { get; init; }
}

/// <summary>A part of a dock's layout: a group's tab strip, or a split's two sides beside or above each other with a
/// handle between them that trades their shares.</summary>
internal sealed class DockSplitView : Component<DockSplitViewProps>
{
    protected override void Render(Ui ui, in DockSplitViewProps p)
    {
        var boxRef = ui.Ref();
        var liveState = ui.State(float.NaN);
        var split = ui.Remember(
            (boxRef, liveState),
            static h => new SplitEntry(h.boxRef, h.liveState)
        );
        split.Host = ui.Self(p);
        split.Dock = ui.Use(Dock.Context).Dock;
        if (p.Node is DockTabs tabs)
        {
            ui.DockTabGroup(tabs: tabs);
            return;
        }
        if (p.Node is not DockSplit node)
            return;

        var vertical = node.Orientation == SplitOrientation.Vertical;
        var first = split.Dock?.Manager?.ShareOf(node) ?? 0.5f;
        if (split.Live.Value is var live && !float.IsNaN(live))
            first = live;
        var pair = split.Pair(vertical);
        var halves = new GridTracks(
            Track.MinMax(Track.Px(Dock.MinPanel), Track.Fr(first)),
            Track.Px(Dock.SplitterTrack),
            Track.MinMax(Track.Px(Dock.MinPanel), Track.Fr(1f - first))
        );
        var across = new GridTracks(Track.Fr(1f));
        using (
            ui.Grid(
                columns: vertical ? across : halves,
                rows: vertical ? halves : across,
                minWidth: 0f,
                minHeight: 0f,
                nodeRef: split.Box
            )
        )
        {
            ui.DockSplitView(node: node.First, key: node.First.Id.Value);
            ui.ResizeHandle(
                edge: vertical ? ResizeEdge.Bottom : ResizeEdge.Right,
                value: first * pair,
                min: Dock.MinPanel,
                max: pair > 2f * Dock.MinPanel ? pair - Dock.MinPanel : null,
                onValueChange: split.Change,
                onValueCommit: split.Commit,
                variant: ResizeHandleVariant.GhostMuted,
                width: vertical ? Length.Auto : Dock.HandleSize,
                height: vertical ? Dock.HandleSize : Length.Auto,
                alignSelf: vertical ? AlignSelf.Center : default,
                justifySelf: vertical ? default : AlignSelf.Center
            );
            ui.DockSplitView(node: node.Second, key: node.Second.Id.Value);
        }
    }
}

[FramePath]
internal sealed class SplitEntry
{
    internal readonly Callback<float> Change;
    internal readonly Callback<float> Commit;
    internal readonly NodeRef Box;
    internal readonly State<float> Live;
    internal Host<DockSplitViewProps> Host;
    internal DockModel? Dock;

    public SplitEntry(NodeRef box, State<float> live)
    {
        Box = box;
        Live = live;
        Change = Callback<float>.Of(this, static (s, size) => s.Changed(size));
        Commit = Callback<float>.Of(this, static (s, size) => s.Committed(size));
    }

    internal float Pair(bool vertical)
    {
        var size = Box.Size;
        return MathF.Max(0f, (vertical ? size.Height : size.Width) - Docking.Dock.SplitterTrack);
    }

    bool Vertical => Host.Props.Node is DockSplit { Orientation: SplitOrientation.Vertical };

    void Changed(float size)
    {
        var pair = Pair(Vertical);
        if (pair > 0f)
            Live.Value = Math.Clamp(size / pair, 0f, 1f);
    }

    void Committed(float size)
    {
        var pair = Pair(Vertical);
        Live.Value = float.NaN;
        if (
            pair <= 0f
            || Host.Props.Node is not DockSplit split
            || Dock?.Manager is not { } manager
        )
            return;
        manager.Resize(split, Math.Clamp(size / pair, 0f, 1f));
        Dock.RaiseResize();
    }
}
