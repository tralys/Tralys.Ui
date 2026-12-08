using System.Runtime.CompilerServices;
using Tralys.Ui.Components;

namespace Tralys.Ui.Tests;

/// <summary>A grid of two columns, or rows, with a <see cref="ResizeHandle"/> between them that sizes the first, or,
/// on a left or top edge, the second; a third shares what is left with the second.</summary>
internal sealed class SplitBoard
{
    public float Value;
    public ResizeEdge Edge = ResizeEdge.Right;
    public bool Preview;
    public float? Max;
    public float? Step;
    public float? DragStep;
    public float Size = 306f;
    public bool Third;
    public bool Next;
    public ResizeHandleVariant Variant;
    public int Commits;
    public readonly List<float> Committed = [];
    readonly Callback<float> _commit;

    public SplitBoard() =>
        _commit = Callback<float>.Of(
            this,
            static (b, v) =>
            {
                b.Commits++;
                b.Committed.Add(v);
            }
        );

    [FramePath]
    public void Render(Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (ui.Fragment(file: file, line: line))
        {
            var state = ui.State(Value);
            var across = Edge is ResizeEdge.Left or ResizeEdge.Right;
            var after = Edge is ResizeEdge.Left or ResizeEdge.Top;
            var sized = Track.Px(state.Value);
            var tracks =
                after ? new GridTracks(Track.Fr(1f), Track.Px(6f), sized)
                : Third ? new GridTracks(sized, Track.Px(6f), Track.Fr(1f), Track.Fr(1f))
                : new GridTracks(sized, Track.Px(6f), Track.Fr(1f));
            using (ui.Box(direction: Direction.Column, align: Align.Start))
            {
                using (
                    ui.Grid(
                        columns: across ? tracks : default,
                        rows: across ? default : tracks,
                        width: across ? Size : 400f,
                        height: across ? 100f : Size
                    )
                )
                {
                    using (ui.Box(id: "first")) { }
                    ui.ResizeHandle(
                        edge: Edge,
                        value: state.Value,
                        max: Max,
                        step: Step,
                        dragStep: DragStep,
                        preview: Preview,
                        variant: Variant,
                        onValueChange: state.Setter,
                        onValueCommit: _commit,
                        id: "handle"
                    );
                    using (ui.Box(id: "second")) { }
                    if (Third)
                        using (ui.Box(id: "third")) { }
                }
                if (Next)
                    ui.Button(text: "Next", id: "next");
            }
        }
    }
}

/// <summary>A <see cref="Floating"/> surface in an area, holding its bounds in state: a title bar for a handle with a
/// button at its start, content of a fixed size, or a box scrolling content of a set height.</summary>
internal sealed class FloatBoard
{
    public Rect Bounds;
    public ResizeEdges Edges;
    public float Snap;
    public float? MoveSnap;
    public float AspectRatio;
    public Size AspectInset;
    public bool Pinned;
    public bool Kept;
    public bool Handle = true;
    public bool HandlePinned;
    public bool InnerHandle;
    public bool CornerGrip;
    public bool Scrolled;
    public float AreaWidth = 400f;
    public float AreaHeight = 300f;
    public Size Content;
    public float ScrolledHeight;
    public ScrollHandle ContentScroll;
    public ScrollHandle Area;
    public readonly Counter Clicks = new();
    public readonly List<Rect> Commits = [];
    public readonly List<DragPhase> Drags = [];
    State<Rect> _state;
    readonly Callback<Rect> _change;
    readonly Callback<Rect> _commit;
    readonly Handler<DragEvent> _drag;
    readonly Callback _click;

    public FloatBoard()
    {
        _change = Callback<Rect>.Of(
            this,
            static (b, r) =>
            {
                if (b.Kept)
                    return;
                b.Bounds = r;
                b._state.Value = r;
            }
        );
        _commit = Callback<Rect>.Of(this, static (b, r) => b.Commits.Add(r));
        _drag = Handler<DragEvent>.Of(this, static (b, ref e) => b.Drags.Add(e.Phase));
        _click = Callback.Of(Clicks, static c => c.Value++);
    }

    [FramePath]
    public void Render(Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (ui.Fragment(file: file, line: line))
        {
            var state = _state = ui.State(Bounds);
            var scroll = Area = ui.ScrollHandle();
            using (
                ui.Box(
                    direction: Direction.Column,
                    align: Align.Start,
                    overflow: Scrolled ? Overflow.Scroll : Overflow.Visible,
                    scroll: scroll,
                    width: Scrolled ? 300f : Length.Auto,
                    height: Scrolled ? 200f : Length.Auto
                )
            )
            using (
                ui.Floating(
                    bounds: state.Value,
                    onBoundsChange: _change,
                    onBoundsCommit: _commit,
                    resizeEdges: Edges,
                    snap: Snap,
                    moveSnap: MoveSnap,
                    aspectRatio: AspectRatio,
                    aspectInset: AspectInset,
                    pinned: Pinned,
                    width: AreaWidth,
                    height: AreaHeight
                )
            )
            {
                if (Handle)
                    using (ui.FloatingHandle(onDrag: _drag, pinned: HandlePinned))
                    using (ui.Box(height: 30, id: "title"))
                    {
                        if (InnerHandle)
                            using (ui.FloatingHandle())
                                ui.Button(text: "Key", onClick: _click, id: "key");
                        else
                            ui.Button(text: "Key", onClick: _click, id: "key");
                    }
                if (Content != default)
                    using (ui.Box(width: Content.Width, height: Content.Height)) { }
                if (ScrolledHeight > 0f)
                    using (
                        ui.Box(
                            overflow: Overflow.ScrollY,
                            scroll: ContentScroll = ui.ScrollHandle(),
                            grow: 1,
                            id: "scrolled"
                        )
                    )
                    using (ui.Box(height: ScrolledHeight)) { }
                if (CornerGrip)
                    ui.FloatingGrip(
                        edge: ResizeEdge.BottomRight,
                        ridges: true,
                        width: 16,
                        height: 16,
                        position: Position.Absolute,
                        right: 0,
                        bottom: 0,
                        id: "corner"
                    );
            }
        }
    }
}

internal static class TouchScenes
{
    [FramePath]
    public static void StickAndButton(
        Ui ui,
        Steps steps,
        Counter clicks,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using (ui.Box(gap: 32, align: Align.End, file: file, line: line))
        {
            ui.TouchStick(onStepChange: steps.Report, id: "stick");
            using (
                ui.TouchButton(
                    onClick: Callback.Of(clicks, static c => c.Value++),
                    width: 76,
                    height: 76,
                    id: "button"
                )
            ) { }
        }
    }
}
