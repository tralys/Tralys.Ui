using System.Numerics;
using Tralys.Ui.Rendering;

namespace Tralys.Ui.Components;

public readonly record struct ThumbProps
{
    public Callback OnDragStart { get; init; }

    /// <summary>Each move of the dragging pointer: how far it is from where it pressed the thumb, in the thumb's
    /// space as last laid out, so a thumb laid out again under the pointer reports only what is left to move.</summary>
    public Callback<Vector2> OnDragDelta { get; init; }

    /// <summary>The drag's end: true when it was cancelled rather than released.</summary>
    public Callback<bool> OnDragEnd { get; init; }

    public Paint Background { get; init; }

    public Border Border { get; init; }

    public CornerRadius Radius { get; init; }

    public Length Width { get; init; }

    public Length Height { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>A box a pointer drags: a left press, a finger or a pen captures the pointer and starts the drag, leaving
/// the focus where it was, each move reports how far the pointer is from where it pressed, and the release ends it, or
/// a cancel, a lost release or another node taking the pointer ends it cancelled. It moves nothing itself: its owner
/// places it from what it reports. A second pointer on it meanwhile does nothing, and no pan or drag around it takes
/// its pointer. It hits anywhere in its box, and draws its <see cref="ThumbProps.Background"/> and
/// <see cref="ThumbProps.Border"/> under its children.</summary>
[Children]
public sealed class Thumb : Component<ThumbProps>
{
    protected override void Render(Ui ui, in ThumbProps p)
    {
        var drag = ui.Model<ThumbDrag>();
        drag.Bind(p.OnDragStart, p.OnDragDelta, p.OnDragEnd);
        using (
            ui.Box(
                direction: Direction.Column,
                width: p.Width,
                height: p.Height,
                background: p.Background,
                border: p.Border,
                radius: p.Radius,
                onPointerDown: drag.Down,
                onPointerMove: drag.Move,
                onPointerUp: drag.Up,
                onPointerCancel: drag.Cancel
            )
        )
            ui.Children();
    }
}

[FramePath]
internal sealed class ThumbDrag : UiModel<ThumbDrag.Values>
{
    internal Handler<PointerEvent> Down =>
        Handler<PointerEvent>.Of(this, static (d, ref e) => d.Press(ref e));

    internal Handler<PointerEvent> Move =>
        Handler<PointerEvent>.Of(this, static (d, ref e) => d.Moving(ref e));

    internal Handler<PointerEvent> Up =>
        Handler<PointerEvent>.Of(this, static (d, ref e) => d.Released(ref e));

    internal Handler<PointerEvent> Cancel =>
        Handler<PointerEvent>.Of(
            this,
            static (d, ref e) =>
            {
                if (d.Data.Dragging && e.Pointer == d.Data.Pointer)
                    d.Finish(cancelled: true);
            }
        );

    internal void Bind(
        Callback started,
        Callback<Vector2> moved,
        Callback<bool> ended,
        NodeRef focus = default
    )
    {
        ref var d = ref Data;
        d.Started = started;
        d.Moved = moved;
        d.Ended = ended;
        d.Focus = focus;
    }

    internal bool Press(ref PointerEvent e)
    {
        ref var d = ref Data;
        if (d.Dragging || (e.Pointer.Kind == PointerKind.Mouse && e.Button != MouseButton.Left))
            return false;
        e.Capture();
        e.PreventDefault();
        e.StopPropagation();
        d.Pointer = e.Pointer;
        d.Origin = e.Position;
        d.Last = e.ViewPosition;
        d.Dragging = true;
        if (d.Focus.Node is { View: { } view } focus)
            view.Focus(focus, FocusCause.Pointer, visible: false);
        d.Started.Invoke();
        return true;
    }

    void Moving(ref PointerEvent e)
    {
        ref var d = ref Data;
        if (!d.Dragging || e.Pointer != d.Pointer || e.Phase != PointerPhase.Move)
            return;
        e.StopPropagation();
        if (e.ViewPosition == d.Last)
            return;
        d.Last = e.ViewPosition;
        d.Moved.Invoke(e.Position - d.Origin);
    }

    void Released(ref PointerEvent e)
    {
        ref readonly var d = ref Data;
        if (
            !d.Dragging
            || e.Pointer != d.Pointer
            || (e.Pointer.Kind == PointerKind.Mouse && e.Button != MouseButton.Left)
        )
            return;
        e.StopPropagation();
        Finish(cancelled: false);
    }

    void Finish(bool cancelled)
    {
        Data.Dragging = false;
        Data.Ended.Invoke(cancelled);
    }

    internal struct Values
    {
        public Callback Started;
        public Callback<Vector2> Moved;
        public Callback<bool> Ended;
        public NodeRef Focus;
        public Pointer Pointer;
        public Vector2 Origin;
        public Vector2 Last;
        public bool Dragging;
    }
}
