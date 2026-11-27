using System.Numerics;

namespace Tralys.Ui.Components;

public readonly record struct PanZoomProps
{
    /// <summary>How many times their own size the children show at, kept within <see cref="MinZoom"/> and
    /// <see cref="MaxZoom"/>; uncontrolled while null.</summary>
    public float? Zoom { get; init; }

    /// <summary>The zoom an uncontrolled view starts at: 1 by default.</summary>
    public float? DefaultZoom { get; init; }

    public Callback<float> OnZoomChange { get; init; }

    /// <summary>The point in the view, from its top-left, that a change of <see cref="Zoom"/> holds still: the middle
    /// while null. The wheel and fingers zoom about where they are.</summary>
    public Vector2? ZoomAbout { get; init; }

    /// <summary>The smallest zoom: 0.5 by default.</summary>
    public float? MinZoom { get; init; }

    /// <summary>The largest zoom: 2 by default; one below <see cref="MinZoom"/> counts as it.</summary>
    public float? MaxZoom { get; init; }

    /// <summary>How far past each edge of the zoomed children the view may pan.</summary>
    public Thickness BoundaryMargin { get; init; }

    /// <summary>The handle its pan is read and requested through, as a scroll area's: its offset runs from the outer
    /// edge of <see cref="BoundaryMargin"/> around the zoomed children; its own while it is none.</summary>
    public ScrollHandle Scroll { get; init; }

    public Length Width { get; init; }

    public Length Height { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>Shows its children at their own size, zoomed by <see cref="PanZoomProps.Zoom"/> and panned, clipped to its
/// box, with no chrome of its own. Children smaller than the view sit centred; larger ones pan until their edges are
/// <see cref="PanZoomProps.BoundaryMargin"/> inside the view's. A mouse drag or a finger pans it as they pan a scroll
/// container: past the drag threshold, the innermost container that can move the pointer's way claims it, so a scroll
/// area inside or around takes only a move this view can't make, and the pan takes the pointer from what it pressed, a
/// button too, which then clicks nothing. At this view's edge a finger's pan carries on into the next container out,
/// and a finger lifted while moving coasts on. The wheel zooms by 1.1 a notch about the pointer, two fingers zoom about their midpoint and pan
/// with it, the second taking the first from its pan, and, with the focus inside, Ctrl+Plus and Ctrl+Minus, or the
/// gamepad's shoulders, zoom by 1.25 about the middle, while its left stick pans. Keyboard focus moving inside pans it
/// into view. A scroll area inside takes the wheel it can scroll first; a thumb or drag inside keeps its pointer, and a
/// second finger then pans alone. Code pans it through <see cref="PanZoomProps.Scroll"/> and zooms it through
/// <see cref="PanZoomProps.Zoom"/>, about <see cref="PanZoomProps.ZoomAbout"/> or the middle. It reports each zoom and
/// changes its own only while uncontrolled.</summary>
[Children]
public sealed class PanZoom : Component<PanZoomProps>
{
    const float DefaultMin = 0.5f;
    const float DefaultMax = 2f;

    protected override void Render(Ui ui, in PanZoomProps p)
    {
        var own = ui.State(Valid(p.DefaultZoom) ?? 1f);
        var ownScroll = ui.ScrollHandle();
        var model = ui.Model<PanZoomModel>();
        ref var d = ref model.Data;
        d.Host = ui.Self(p);
        d.Own = own;
        d.Handle = p.Scroll.IsNone ? ownScroll : p.Scroll;
        d.Root = ui.Ref();
        d.Content = ui.Ref();
        var (min, max) = Range(p);
        var zoom = Math.Clamp(Valid(p.Zoom) ?? own.Value, min, max);
        model.Shown(zoom, p.BoundaryMargin, p.ZoomAbout);
        var size = d.Content.Size;
        var known = size.Width > 0f || size.Height > 0f;
        using (
            ui.Box(
                direction: Direction.Column,
                width: p.Width,
                height: p.Height,
                padding: p.BoundaryMargin,
                overflow: Overflow.Scroll,
                scroll: d.Handle,
                dragToPan: true,
                onPointerDown: model.Down,
                onPointerMove: model.Move,
                onPointerUp: model.Up,
                onPointerCancel: model.Cancel,
                onWheel: model.Wheel,
                onKeyDown: model.KeyDown,
                onGamepad: model.Gamepad,
                nodeRef: d.Root
            )
        )
        {
            ui.PanFromPressables();
            using (ui.Box(align: Align.Center, justify: Justify.Center, grow: 1f))
            using (
                ui.Box(
                    align: Align.Start,
                    width: known ? size.Width * zoom : Length.Auto,
                    height: known ? size.Height * zoom : Length.Auto,
                    shrink: 0f
                )
            )
            using (
                ui.Box(
                    direction: Direction.Column,
                    shrink: 0f,
                    transform: Transform.Scale(zoom),
                    transformOrigin: Vector2.Zero,
                    nodeRef: d.Content
                )
            )
                ui.Children();
        }
    }

    internal static (float Min, float Max) Range(in PanZoomProps p)
    {
        var min = Valid(p.MinZoom) ?? DefaultMin;
        return (min, MathF.Max(min, Valid(p.MaxZoom) ?? DefaultMax));
    }

    static float? Valid(float? zoom) => zoom is { } z && z > 0f && float.IsFinite(z) ? z : null;
}

[FramePath]
internal sealed class PanZoomModel : UiModel<PanZoomModel.Values>
{
    const float WheelStep = 1.1f;
    const float CommandStep = 1.25f;
    const float StickSpeed = 600f;
    const float StickDeadZone = 0.25f;
    const float CoastFrom = 40f;
    static readonly TimeSpan StillAfter = TimeSpan.FromSeconds(0.1);

    internal Handler<PointerEvent> Down =>
        Handler<PointerEvent>.Of(this, static (m, ref e) => m.Pressed(ref e));

    internal Handler<PointerEvent> Move =>
        Handler<PointerEvent>.Of(this, static (m, ref e) => m.Moved(ref e));

    internal Handler<PointerEvent> Up =>
        Handler<PointerEvent>.Of(this, static (m, ref e) => m.Released(ref e));

    internal Handler<PointerEvent> Cancel =>
        Handler<PointerEvent>.Of(this, static (m, ref e) => m.Lost(e.Pointer));

    internal Handler<WheelEvent> Wheel =>
        Handler<WheelEvent>.Of(this, static (m, ref e) => m.Turned(ref e));

    internal Handler<KeyEvent> KeyDown =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.Keyed(ref e));

    internal Handler<GamepadEvent> Gamepad =>
        Handler<GamepadEvent>.Of(this, static (m, ref e) => m.Padded(ref e));

    ScrollHandle Handle => Data.Handle;

    UiView? View => Data.Host.View;

    internal void Shown(float zoom, Thickness margin, Vector2? about)
    {
        ref var d = ref Data;
        var was = d.Zoom;
        var anchored = d.Anchored;
        var before = d.Margin;
        d.Margin = margin;
        d.Zoom = d.Asked = zoom;
        d.Anchored = false;
        if (was == 0f)
        {
            if (Handle.Cell is not { HasRequest: true })
                Handle.ScrollTo(margin.Left, margin.Top);
            return;
        }
        if (before != margin)
            Handle.ScrollBy(new Vector2(margin.Left - before.Left, margin.Top - before.Top));
        if (was == zoom)
            return;
        var at = anchored ? d.AnchorAt : about ?? Middle;
        Place((anchored ? d.AnchorContent : ContentAt(at, was)) * zoom - at, zoom);
    }

    Vector2 Middle
    {
        get
        {
            var viewport = Handle.Viewport;
            return new Vector2(viewport.Width / 2f, viewport.Height / 2f);
        }
    }

    Vector2 ChildStart(float zoom)
    {
        ref readonly var d = ref Data;
        var viewport = Handle.Viewport;
        var size = d.Content.Size;
        var margin = d.Margin;
        return new Vector2(
            margin.Left
                + MathF.Max(
                    0f,
                    (viewport.Width - margin.Left - margin.Right - size.Width * zoom) / 2f
                ),
            margin.Top
                + MathF.Max(
                    0f,
                    (viewport.Height - margin.Top - margin.Bottom - size.Height * zoom) / 2f
                )
        );
    }

    Vector2 ContentAt(Vector2 at, float zoom) => (at + Handle.Offset - ChildStart(zoom)) / zoom;

    void Place(Vector2 offset, float zoom)
    {
        var to = offset + ChildStart(zoom);
        Handle.ScrollTo(to.X, to.Y);
    }

    void ZoomTo(float zoom, Vector2 at, Vector2 content)
    {
        ref var d = ref Data;
        ref readonly var p = ref d.Host.Props;
        var (min, max) = PanZoom.Range(p);
        var to = Math.Clamp(zoom, min, max);
        if (to == d.Asked)
        {
            if (to == d.Zoom)
                Place(content * d.Zoom - at, d.Zoom);
            return;
        }
        d.Asked = to;
        d.Anchored = true;
        d.AnchorAt = at;
        d.AnchorContent = content;
        if (p.Zoom is null)
            d.Own.Value = to;
        p.OnZoomChange.Invoke(to);
    }

    void ZoomBy(float factor) => ZoomTo(Data.Asked * factor, Middle, ContentAt(Middle, Data.Zoom));

    void Pressed(ref PointerEvent e)
    {
        ref var d = ref Data;
        var mouse = e.Pointer.Kind == PointerKind.Mouse;
        if (mouse && e.Button != MouseButton.Left)
            return;
        d.Taking = false;
        if (mouse)
            return;
        if (d.Armed && e.Pointer != d.Pointer)
        {
            if (!d.Pinching && Joins())
                BeginPinch(ref e);
            else if (!d.Panning)
                Arm(ref e);
            return;
        }
        Arm(ref e);
    }

    bool Joins()
    {
        ref var d = ref Data;
        if (d.Panning)
            return true;
        if (d.Root.Node is not { } root || View is not { } view)
            return false;
        d.Handing = true;
        var taken = view.TakePointer(d.Pointer, root, out var at);
        d.Handing = false;
        if (taken)
            d.At = at;
        return taken;
    }

    void Arm(ref PointerEvent e)
    {
        ref var d = ref Data;
        d.Pointer = e.Pointer;
        d.Armed = true;
        d.Panning = false;
        d.Pinching = false;
        d.Start = d.At = e.ViewPosition;
        d.Sampled = e.ViewPosition;
        d.SampledAt = e.Time;
        d.Velocity = default;
    }

    void Take(ref PointerEvent e)
    {
        Data.Taking = true;
        e.Capture();
    }

    void BeginPinch(ref PointerEvent e)
    {
        Take(ref e);
        e.StopPropagation();
        ref var d = ref Data;
        d.Second = e.Pointer;
        d.SecondAt = e.ViewPosition;
        d.Pinching = true;
        d.PinchDistance = MathF.Max(Vector2.Distance(d.At, d.SecondAt), 1f);
        d.PinchZoom = d.Zoom;
        d.PinchContent = ContentAt(Local((d.At + d.SecondAt) / 2f), d.Zoom);
    }

    void Moved(ref PointerEvent e)
    {
        ref var d = ref Data;
        if (!d.Armed || e.Phase != PointerPhase.Move)
            return;
        d.Taking = false;
        if (d.Pinching && e.Pointer == d.Second)
        {
            d.SecondAt = e.ViewPosition;
            e.StopPropagation();
            Pinch();
            return;
        }
        if (e.Pointer != d.Pointer)
            return;
        d.At = e.ViewPosition;
        if (d.Pinching)
        {
            Take(ref e);
            e.StopPropagation();
            Pinch();
            return;
        }
        if (!d.Panning)
            return;
        e.StopPropagation();
        Sample(e.ViewPosition, e.Time);
        var to = d.Origin - (d.At - d.Start);
        Handle.ScrollTo(to.X, to.Y);
    }

    void Sample(Vector2 at, TimeSpan time)
    {
        ref var d = ref Data;
        var seconds = (float)(time - d.SampledAt).TotalSeconds;
        if (!(seconds > 0f))
            return;
        d.Velocity = (at - d.Sampled) / seconds;
        d.Sampled = at;
        d.SampledAt = time;
    }

    void Pinch()
    {
        ref readonly var d = ref Data;
        var zoom = d.PinchZoom * Vector2.Distance(d.At, d.SecondAt) / d.PinchDistance;
        ZoomTo(zoom, Local((d.At + d.SecondAt) / 2f), d.PinchContent);
    }

    void Released(ref PointerEvent e)
    {
        ref var d = ref Data;
        d.Taking = false;
        if (!d.Armed)
            return;
        if (d.Pinching && (e.Pointer == d.Pointer || e.Pointer == d.Second))
        {
            e.StopPropagation();
            if (e.Pointer == d.Pointer)
            {
                d.Pointer = d.Second;
                d.At = d.SecondAt;
            }
            d.Pinching = false;
            d.Panning = true;
            d.Start = d.At;
            d.Origin = Handle.Offset;
            d.Sampled = d.At;
            d.SampledAt = e.Time;
            d.Velocity = default;
            return;
        }
        if (e.Pointer != d.Pointer)
            return;
        var panned = d.Panning;
        d.Armed = d.Panning = false;
        if (!panned)
            return;
        e.PreventDefault();
        if (
            e.Time - d.SampledAt <= StillAfter
            && d.Velocity.LengthSquared() >= CoastFrom * CoastFrom
            && View is { } view
            && Handle.Cell is { } cell
        )
            view.Coast(cell, -d.Velocity);
    }

    void Lost(Pointer pointer)
    {
        ref var d = ref Data;
        if (d.Taking)
        {
            d.Taking = false;
            return;
        }
        if (d.Handing || (d.Root.Node is { } root && View?.Pans(pointer, root) == true))
            return;
        if (d.Pinching && pointer == d.Second)
        {
            d.Pinching = false;
            return;
        }
        if (d.Armed && pointer == d.Pointer)
            d.Armed = d.Panning = d.Pinching = false;
    }

    void Turned(ref WheelEvent e)
    {
        e.PreventDefault();
        var at = e.Position;
        ZoomTo(Data.Asked * MathF.Pow(WheelStep, e.Notches.Y), at, ContentAt(at, Data.Zoom));
    }

    void Keyed(ref KeyEvent e)
    {
        if (e.Modifiers != ModifierKeys.Control)
            return;
        if (e.Key is Key.OemPlus or Key.Add)
            ZoomBy(CommandStep);
        else if (e.Key is Key.OemMinus or Key.Subtract)
            ZoomBy(1f / CommandStep);
        else
            return;
        e.PreventDefault();
    }

    void Padded(ref GamepadEvent e)
    {
        if (e.Button is GamepadButton.LeftShoulder or GamepadButton.RightShoulder)
        {
            if (e.IsDown)
                ZoomBy(e.Button == GamepadButton.RightShoulder ? CommandStep : 1f / CommandStep);
            e.PreventDefault();
            return;
        }
        if (e.Stick != GamepadStick.Left)
            return;
        e.PreventDefault();
        ref var d = ref Data;
        var was = d.Stick;
        d.Stick = e.Value.LengthSquared() > StickDeadZone * StickDeadZone ? e.Value : default;
        if (was == default && d.Stick != default && View is { } view)
        {
            d.StickTime = view.Context.Now;
            Tick(view);
        }
    }

    Vector2 Local(Vector2 viewPoint) =>
        Data.Root.Node is { } root
            ? viewPoint - new Vector2(root.ViewBounds.X, root.ViewBounds.Y)
            : viewPoint;

    void OnTick()
    {
        ref var d = ref Data;
        d.Ticking = false;
        if (View is not { } view)
        {
            d.Stick = default;
            return;
        }
        if (d.Stick != default)
            StickStep(view.Context.Now);
        Tick(view);
    }

    void StickStep(TimeSpan now)
    {
        ref var d = ref Data;
        if (
            d.Root.Node is not { } root
            || (root.States & (InputStates.Focused | InputStates.FocusWithin)) == 0
        )
        {
            d.Stick = default;
            return;
        }
        var seconds = (float)(now - d.StickTime).TotalSeconds;
        d.StickTime = now;
        if (seconds > 0f)
            Handle.ScrollBy(d.Stick * StickSpeed * seconds);
    }

    void Tick(UiView view)
    {
        ref var d = ref Data;
        if (d.Ticking || d.Stick == default)
            return;
        d.Ticking = true;
        view.Context.Dispatcher.Post(Callback.Of(this, static m => m.OnTick()));
    }

    internal struct Values
    {
        public Host<PanZoomProps> Host;
        public State<float> Own;
        public ScrollHandle Handle;
        public NodeRef Root;
        public NodeRef Content;
        public float Zoom;
        public float Asked;
        public Thickness Margin;
        public bool Anchored;
        public Vector2 AnchorContent;
        public Vector2 AnchorAt;
        public Pointer Pointer;
        public bool Armed;
        public bool Panning;
        public Vector2 Start;
        public Vector2 At;
        public Vector2 Origin;
        public Vector2 Sampled;
        public TimeSpan SampledAt;
        public Vector2 Velocity;
        public bool Pinching;
        public Pointer Second;
        public Vector2 SecondAt;
        public float PinchDistance;
        public float PinchZoom;
        public Vector2 PinchContent;
        public bool Taking;
        public bool Handing;
        public Vector2 Stick;
        public TimeSpan StickTime;
        public bool Ticking;
    }
}
