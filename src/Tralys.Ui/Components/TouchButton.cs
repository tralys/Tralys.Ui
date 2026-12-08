using System.Numerics;

namespace Tralys.Ui.Components;

public enum TouchAimPhase : byte
{
    Move,
    Release,
}

/// <summary>Where a pointer dragging off a <see cref="TouchButton"/> points.</summary>
/// <param name="Phase">A move, or the pointer lifting or being cancelled.</param>
/// <param name="At">Where the pointer is, in the view's pixels.</param>
/// <param name="IsOverButton">Whether the pointer is back over the button, which calls the aim off when it releases
/// there.</param>
public readonly record struct TouchAim(TouchAimPhase Phase, Vector2 At, bool IsOverButton);

public readonly record struct TouchButtonProps
{
    public Callback OnClick { get; init; }

    /// <summary>Makes a pointer dragged off the button past <see cref="GestureSlop.Tap"/> aim instead of clicking:
    /// this takes a <see cref="TouchAim"/> as the pointer moves, and once as it lifts or is cancelled, as it is when
    /// the button unmounts while aiming.</summary>
    public Callback<TouchAim> OnAim { get; init; }

    public Length Width { get; init; }

    public Length Height { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>A button for a touch screen, whose content fills it: the first pointer to press it holds it until it
/// lifts, and clicks as it lifts over the button, however far it wandered meanwhile, while other fingers press other
/// buttons and a second finger on this one does nothing. A press leaves the focus where it is, a scroll area around it
/// never pans its pointer, and the system's edge swipes are kept off it. Each click runs
/// <see cref="TouchButtonProps.OnClick"/>; with <see cref="TouchButtonProps.OnAim"/> set, a pointer dragged off it
/// aims instead.</summary>
[Children]
public sealed class TouchButton : Component<TouchButtonProps>
{
    protected override void Render(Ui ui, in TouchButtonProps p)
    {
        ui.CanRun(p.OnClick);
        var model = ui.Model<Presser>();
        model.Data.Host = ui.Self(p);
        model.Data.OnAim = p.OnAim;
        ui.Effect(model, ui.IsCapturing, static (m, capturing, _) => m.Captured(capturing));
        using (
            ui.Grid(
                width: p.Width,
                height: p.Height,
                excludeSystemGestures: true,
                onPointerDown: model.Down,
                onPointerMove: model.Move,
                onPointerUp: model.Up,
                onPointerCancel: model.Cancel
            )
        )
            ui.Children();
    }

    [FramePath]
    internal sealed class Presser : UiModel<Presser.Values>
    {
        internal Handler<PointerEvent> Down =>
            Handler<PointerEvent>.Of(this, static (m, ref e) => m.Pressed(ref e));

        internal Handler<PointerEvent> Move =>
            Handler<PointerEvent>.Of(this, static (m, ref e) => m.Moved(ref e));

        internal Handler<PointerEvent> Up =>
            Handler<PointerEvent>.Of(this, static (m, ref e) => m.Lifted(ref e));

        internal Handler<PointerEvent> Cancel =>
            Handler<PointerEvent>.Of(this, static (m, ref e) => m.Cancelled(ref e));

        void Pressed(ref PointerEvent e)
        {
            e.PreventDefault();
            ref var d = ref Data;
            if (d.Held || (e.Pointer.Kind == PointerKind.Mouse && e.Button != MouseButton.Left))
                return;
            e.Capture();
            d.Held = true;
            d.Aiming = false;
            d.Pointer = e.Pointer;
            d.DownAt = e.Position;
            d.Origin = InPixels(e.ViewPosition);
        }

        void Moved(ref PointerEvent e)
        {
            ref var d = ref Data;
            if (!d.Held || e.Pointer != d.Pointer)
                return;
            e.StopPropagation();
            if (!d.Aiming)
            {
                if (
                    d.OnAim.IsEmpty
                    || Vector2.DistanceSquared(e.Position, d.DownAt)
                        <= GestureSlop.Tap * GestureSlop.Tap
                )
                    return;
                d.Aiming = true;
            }
            Aim(TouchAimPhase.Move, e.ViewPosition, Over(e.Position, e.Size));
        }

        void Lifted(ref PointerEvent e)
        {
            ref var d = ref Data;
            if (
                !d.Held
                || e.Pointer != d.Pointer
                || (e.Pointer.Kind == PointerKind.Mouse && e.Button != MouseButton.Left)
            )
                return;
            e.StopPropagation();
            d.Held = false;
            if (d.Aiming)
            {
                d.Aiming = false;
                Aim(TouchAimPhase.Release, e.ViewPosition, Over(e.Position, e.Size));
                return;
            }
            if (Over(e.Position, e.Size))
                d.Host.Props.OnClick.Invoke();
        }

        void Cancelled(ref PointerEvent e)
        {
            if (e.Pointer == Data.Pointer)
                Drop();
        }

        internal void Captured(bool capturing)
        {
            if (!capturing)
                Drop();
        }

        void Drop()
        {
            ref var d = ref Data;
            if (!d.Held)
                return;
            d.Held = false;
            if (!d.Aiming)
                return;
            d.Aiming = false;
            d.OnAim.Invoke(new TouchAim(TouchAimPhase.Release, d.Origin, IsOverButton: true));
        }

        protected override void Reset() => Drop();

        void Aim(TouchAimPhase phase, Vector2 inView, bool over) =>
            Data.OnAim.Invoke(new TouchAim(phase, InPixels(inView), over));

        Vector2 InPixels(Vector2 inView) => inView * (Data.Host.View?.Scale ?? 1f);

        static bool Over(Vector2 at, Size size) =>
            at.X >= 0f && at.Y >= 0f && at.X < size.Width && at.Y < size.Height;

        internal struct Values
        {
            public Host<TouchButtonProps> Host;
            public Callback<TouchAim> OnAim;
            public Pointer Pointer;
            public Vector2 DownAt;
            public Vector2 Origin;
            public bool Held;
            public bool Aiming;
        }
    }
}
