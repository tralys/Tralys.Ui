using System.Runtime.CompilerServices;
using Tralys.Ui.Components;

namespace Tralys.Ui.Docking;

internal readonly record struct DockSplitViewProps
{
    public DockSplit? Node { get; init; }
}

/// <summary>A split of a dock's layout: its two sides beside or above each other with a handle between them that trades
/// their shares.</summary>
internal sealed class DockSplitView : Component<DockSplitViewProps>
{
    protected override void Render(Ui ui, in DockSplitViewProps p)
    {
        var split = ui.Model<SplitEntry>();
        ref var d = ref split.Data;
        d.Box = ui.Ref();
        d.Live = ui.State(float.NaN);
        d.Host = ui.Self(p);
        d.Dock = ui.Use(Dock.Context).Dock;
        if (p.Node is not { } node)
            return;

        var vertical = node.Orientation == SplitOrientation.Vertical;
        var first = d.Dock?.Manager?.ShareOf(node) ?? DockManager.EvenShare;
        if (d.Live.Value is var live && !float.IsNaN(live))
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
                nodeRef: d.Box
            )
        )
        {
            Part(ui, node.First, key: node.First.Id.Value);
            ui.ResizeHandle(
                edge: vertical ? ResizeEdge.Bottom : ResizeEdge.Right,
                value: first * pair,
                min: Dock.MinPanel,
                max: pair > 2f * Dock.MinPanel ? pair - Dock.MinPanel : null,
                onValueChange: split.Change,
                onValueCommit: split.Commit,
                onDrag: split.Drag,
                variant: ResizeHandleVariant.GhostMuted,
                width: vertical ? Length.Auto : Dock.HandleSize,
                height: vertical ? Dock.HandleSize : Length.Auto,
                alignSelf: vertical ? AlignSelf.Center : default,
                justifySelf: vertical ? default : AlignSelf.Center
            );
            Part(ui, node.Second, key: node.Second.Id.Value);
        }
    }

    [FramePath]
    internal static void Part(
        Ui ui,
        DockNode node,
        int row = 0,
        int column = 0,
        int columnSpan = 0,
        float grow = 0f,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using var fragment = ui.Fragment(key: key, file: file, line: line);
        if (node is DockSplit split)
            ui.DockSplitView(
                node: split,
                grow: grow,
                column: column,
                row: row,
                columnSpan: columnSpan
            );
        else
            ui.DockTabGroup(
                tabs: node as DockTabs,
                grow: grow,
                column: column,
                row: row,
                columnSpan: columnSpan
            );
    }
}

[FramePath]
internal sealed class SplitEntry : UiModel<SplitEntry.Values>
{
    internal Callback<float> Change =>
        Callback<float>.Of(this, static (s, size) => s.Changed(size));

    internal Callback<float> Commit =>
        Callback<float>.Of(this, static (s, size) => s.Committed(size));

    internal Handler<DragEvent> Drag =>
        Handler<DragEvent>.Of(this, static (s, ref e) => s.Dragged(ref e));

    internal float Pair(bool vertical)
    {
        var size = Data.Box.Size;
        return MathF.Max(0f, (vertical ? size.Height : size.Width) - Docking.Dock.SplitterTrack);
    }

    bool Vertical => Data.Host.Props.Node is { Orientation: SplitOrientation.Vertical };

    void Changed(float size)
    {
        var pair = Pair(Vertical);
        if (pair > 0f)
            Data.Live.Value = DockManager.ClampShare(size / pair);
    }

    void Committed(float size)
    {
        var pair = Pair(Vertical);
        Data.Live.Value = float.NaN;
        if (
            pair <= 0f
            || Data.Host.Props.Node is not { } split
            || Data.Dock is not { Manager: { } manager } dock
        )
            return;
        manager.Resize(split, size / pair);
        dock.RaiseResize();
    }

    void Dragged(ref DragEvent e)
    {
        if (e.Phase is DragPhase.End or DragPhase.Cancel)
            Data.Live.Value = float.NaN;
    }

    internal struct Values
    {
        public NodeRef Box;
        public State<float> Live;
        public Host<DockSplitViewProps> Host;
        public DockModel? Dock;
    }
}
