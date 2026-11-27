using System.Numerics;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

/// <summary>What moved a <see cref="Scrollbar"/>.</summary>
public enum ScrollbarStep : byte
{
    /// <summary>An arrow's step toward the minimum.</summary>
    LineDecrease,

    /// <summary>An arrow's step toward the maximum.</summary>
    LineIncrease,

    /// <summary>A press on the track before the thumb.</summary>
    PageDecrease,

    /// <summary>A press on the track past the thumb.</summary>
    PageIncrease,

    /// <summary>The thumb dragged.</summary>
    Thumb,
}

/// <summary>A move a <see cref="Scrollbar"/> reports: the value it moves to, within its range, and what moved it.</summary>
public readonly record struct ScrollbarChange(float Value, ScrollbarStep Step);

public readonly record struct ScrollbarProps
{
    public float Value { get; init; }

    public Callback<ScrollbarChange> OnValueChange { get; init; }

    public float Min { get; init; }

    /// <summary>The largest value; one below <see cref="Min"/> counts as it.</summary>
    public float Max { get; init; }

    /// <summary>How much of the range shows at once, in the range's units, which sizes the thumb.</summary>
    public float ViewportSize { get; init; }

    /// <summary>How far an arrow steps: 16 by default.</summary>
    public float? LineStep { get; init; }

    /// <summary>How far a press on the track steps: <see cref="ViewportSize"/> by default.</summary>
    public float? PageStep { get; init; }

    /// <summary>Which way it runs; <see cref="Orientation.Vertical"/> by default.</summary>
    public Orientation? Orientation { get; init; }

    public Length Width { get; init; }

    public Length Height { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>A slim bar showing where <see cref="ScrollbarProps.Value"/> sits in its range, and how much of it
/// <see cref="ScrollbarProps.ViewportSize"/> covers, set 8 off what it scrolls: a track between two arrows, its
/// minimum at the top or the left. It shows the value clamped into the range and reports each move, with what moved
/// it, without changing its own: an arrow steps a line as it is pressed, then every 50 ms after 250 ms while held over
/// it; a press on the track pages toward the pointer, then every 100 ms after 250 ms until the thumb reaches the
/// pointer; and the thumb dragged moves the value by the track's scale, as far as the pointer goes. The thumb is the
/// viewport's share of the track, no shorter than the theme's extra-small control height while the track is longer
/// than that, and with nothing to scroll the track is empty. Pressing it leaves the focus where it was.</summary>
public sealed class Scrollbar : Component<ScrollbarProps>
{
    internal const float Breadth = 8f;
    internal const float Gap = 8f;
    internal const float ArrowLength = 12f;

    static readonly Thickness BeforeVertical = new(Gap, 0f, 0f, 0f);
    static readonly Thickness BeforeHorizontal = new(0f, Gap, 0f, 0f);

    protected override void Render(Ui ui, in ScrollbarProps p)
    {
        var t = ui.Theme;
        var vertical = (p.Orientation ?? Orientation.Vertical) == Orientation.Vertical;
        var min = float.IsFinite(p.Min) ? p.Min : 0f;
        var max = float.IsFinite(p.Max) ? MathF.Max(min, p.Max) : min;
        var value = float.IsFinite(p.Value) ? Math.Clamp(p.Value, min, max) : min;
        var viewport = float.IsFinite(p.ViewportSize) ? MathF.Max(0f, p.ViewportSize) : 0f;
        var range = max - min;
        var bar = ui.Model<ScrollbarModel>();
        ref var d = ref bar.Data;
        d.Track = ui.Ref();
        d.Grip = ui.Ref();
        d.BackArrow = ui.Ref();
        d.ForwardArrow = ui.Ref();
        d.BackPage = ui.Ref();
        d.ForwardPage = ui.Ref();
        d.Host = ui.Self(p);
        d.Shown = value;
        d.Min = min;
        d.Max = max;
        d.Vertical = vertical;
        bar.Drag.Moved = bar.Moved;
        ui.Effect(bar, 0, static (b, _, cx) => b.Data.View = cx.View);
        var shortest = t.Metrics(ComponentSize.Xs).Height;
        var length = vertical ? d.Track.Size.Height : d.Track.Size.Width;
        var direction = vertical ? Direction.Column : Direction.Row;
        using (
            ui.Box(
                direction: direction,
                width: p.Width,
                height: p.Height,
                padding: vertical ? BeforeVertical : BeforeHorizontal,
                cursor: Cursors.Arrow
            )
        )
        {
            ui.ScrollbarArrow(
                side: vertical ? ArrowSide.Up : ArrowSide.Left,
                onStep: bar.LineBack,
                onPress: bar.LineBackDown,
                onRelease: bar.Release,
                nodeRef: d.BackArrow
            );
            using (
                ui.Box(
                    direction: direction,
                    grow: 1f,
                    width: vertical ? Breadth : Length.Auto,
                    height: vertical ? Length.Auto : Breadth,
                    minWidth: vertical ? Length.Auto : 0f,
                    minHeight: vertical ? 0f : Length.Auto,
                    nodeRef: d.Track
                )
            )
            {
                if (range > 0f)
                {
                    var share = (value - min) / range;
                    var grip = MathF.Min(
                        length,
                        MathF.Max(
                            length * viewport / (range + viewport),
                            length > shortest ? shortest : 0f
                        )
                    );
                    var start = (length - grip) * share;
                    var end = start + grip;
                    using (
                        ui.Box(
                            position: Position.Absolute,
                            left: 0f,
                            top: 0f,
                            width: vertical ? Length.Full : start,
                            height: vertical ? start : Length.Full,
                            onClick: bar.PageBack,
                            pressMode: PressMode.Press,
                            focusable: false,
                            onPointerDown: bar.PageBackDown,
                            onPointerUp: bar.Release,
                            onPointerCancel: bar.Release,
                            nodeRef: d.BackPage
                        )
                    ) { }
                    ui.ScrollbarThumb(
                        drag: bar.Drag,
                        vertical: vertical,
                        nodeRef: d.Grip,
                        length: grip,
                        position: Position.Absolute,
                        left: vertical ? 0f : start,
                        top: vertical ? start : 0f
                    );
                    using (
                        ui.Box(
                            position: Position.Absolute,
                            left: vertical ? 0f : end,
                            top: vertical ? end : 0f,
                            width: vertical ? Length.Full : length - end,
                            height: vertical ? length - end : Length.Full,
                            onClick: bar.PageForward,
                            pressMode: PressMode.Press,
                            focusable: false,
                            onPointerDown: bar.PageForwardDown,
                            onPointerUp: bar.Release,
                            onPointerCancel: bar.Release,
                            nodeRef: d.ForwardPage
                        )
                    ) { }
                }
            }
            ui.ScrollbarArrow(
                side: vertical ? ArrowSide.Down : ArrowSide.Right,
                onStep: bar.LineForward,
                onPress: bar.LineForwardDown,
                onRelease: bar.Release,
                nodeRef: d.ForwardArrow
            );
        }
    }
}

internal enum ArrowSide : byte
{
    Up,
    Down,
    Left,
    Right,
}

internal readonly record struct ScrollbarArrowProps
{
    public ArrowSide Side { get; init; }

    public Callback OnStep { get; init; }

    public Handler<PointerEvent> OnPress { get; init; }

    public Handler<PointerEvent> OnRelease { get; init; }

    public NodeRef NodeRef { get; init; }
}

internal sealed class ScrollbarArrow : Component<ScrollbarArrowProps>
{
    protected override void Render(Ui ui, in ScrollbarArrowProps p)
    {
        var t = ui.Theme;
        var color =
            ui.IsDisabled ? t.Color(ColorToken.IconDisabled)
            : ui.IsHovered || ui.IsPressed ? t.Color(ColorToken.IconHover)
            : t.Color(ColorToken.Icon);
        var across = p.Side is ArrowSide.Up or ArrowSide.Down;
        using (
            ui.Box(
                align: Align.Center,
                justify: Justify.Center,
                width: across ? Scrollbar.Breadth : Scrollbar.ArrowLength,
                height: across ? Scrollbar.ArrowLength : Scrollbar.Breadth,
                onClick: p.OnStep,
                pressMode: PressMode.Press,
                focusable: false,
                onPointerDown: p.OnPress,
                onPointerUp: p.OnRelease,
                onPointerCancel: p.OnRelease,
                nodeRef: p.NodeRef
            )
        )
            ui.Canvas(
                state: new ArrowLook(p.Side, ui.Animate(color)),
                draw: ArrowLook.Draw,
                width: across ? 8f : 4f,
                height: across ? 4f : 8f,
                shrink: 0f
            );
    }

    readonly record struct ArrowLook(ArrowSide Side, Color Color)
    {
        public static readonly CanvasDraw<ArrowLook> Draw = static (dc, s, info) =>
        {
            var w = info.Size.Width;
            var h = info.Size.Height;
            var path = info.Path();
            switch (s.Side)
            {
                case ArrowSide.Up:
                    path.MoveTo(new Vector2(0f, h));
                    path.LineTo(new Vector2(w / 2f, 0f));
                    path.LineTo(new Vector2(w, h));
                    break;
                case ArrowSide.Down:
                    path.MoveTo(new Vector2(0f, 0f));
                    path.LineTo(new Vector2(w / 2f, h));
                    path.LineTo(new Vector2(w, 0f));
                    break;
                case ArrowSide.Left:
                    path.MoveTo(new Vector2(w, 0f));
                    path.LineTo(new Vector2(0f, h / 2f));
                    path.LineTo(new Vector2(w, h));
                    break;
                default:
                    path.MoveTo(new Vector2(0f, 0f));
                    path.LineTo(new Vector2(w, h / 2f));
                    path.LineTo(new Vector2(0f, h));
                    break;
            }
            path.Close();
            dc.DrawPath(path, s.Color, default);
        };
    }
}

internal readonly record struct ScrollbarThumbProps
{
    public ThumbDrag? Drag { get; init; }

    public bool Vertical { get; init; }

    /// <summary>Its length along the bar; across, it fills the track.</summary>
    public float Length { get; init; }

    public NodeRef NodeRef { get; init; }
}

internal sealed class ScrollbarThumb : Component<ScrollbarThumbProps>
{
    protected override void Render(Ui ui, in ScrollbarThumbProps p)
    {
        var t = ui.Theme;
        var color =
            ui.IsDisabled ? t.Color(ColorToken.IconDisabled)
            : ui.IsHovered || ui.IsCapturing ? t.Color(ColorToken.IconHover)
            : t.Color(ColorToken.Icon);
        var drag = p.Drag;
        using (
            ui.Box(
                width: p.Vertical ? Length.Full : p.Length,
                height: p.Vertical ? p.Length : Length.Full,
                radius: t.Radius(RadiusToken.Md),
                background: ui.Animate(color),
                onPointerDown: drag?.Down ?? default,
                onPointerMove: drag?.Move ?? default,
                onPointerUp: drag?.Up ?? default,
                onPointerCancel: drag?.Cancel ?? default,
                nodeRef: p.NodeRef
            )
        ) { }
    }
}

[FramePath]
internal sealed class ScrollbarModel : UiModel<ScrollbarModel.Values>
{
    const float LineStep = 16f;
    const float Delay = 0.25f;
    const float LineInterval = 0.05f;
    const float PageInterval = 0.1f;

    internal readonly ThumbDrag Drag = new();

    internal Callback LineBack => Callback.Of(this, static b => b.Step(ScrollbarStep.LineDecrease));

    internal Callback LineForward =>
        Callback.Of(this, static b => b.Step(ScrollbarStep.LineIncrease));

    internal Callback PageBack => Callback.Of(this, static b => b.Step(ScrollbarStep.PageDecrease));

    internal Callback PageForward =>
        Callback.Of(this, static b => b.Step(ScrollbarStep.PageIncrease));

    internal Handler<PointerEvent> LineBackDown =>
        Handler<PointerEvent>.Of(
            this,
            static (b, ref e) => b.Hold(ScrollbarStep.LineDecrease, ref e)
        );

    internal Handler<PointerEvent> LineForwardDown =>
        Handler<PointerEvent>.Of(
            this,
            static (b, ref e) => b.Hold(ScrollbarStep.LineIncrease, ref e)
        );

    internal Handler<PointerEvent> PageBackDown =>
        Handler<PointerEvent>.Of(
            this,
            static (b, ref e) => b.Hold(ScrollbarStep.PageDecrease, ref e)
        );

    internal Handler<PointerEvent> PageForwardDown =>
        Handler<PointerEvent>.Of(
            this,
            static (b, ref e) => b.Hold(ScrollbarStep.PageIncrease, ref e)
        );

    internal Handler<PointerEvent> Release =>
        Handler<PointerEvent>.Of(this, static (b, ref e) => b.Data.Holding = false);

    internal Callback<Vector2> Moved =>
        Callback<Vector2>.Of(this, static (b, moved) => b.Dragged(moved));

    protected override void Reset() => Drag.Reset();

    void Step(ScrollbarStep step)
    {
        ref readonly var d = ref Data;
        ref readonly var p = ref d.Host.Props;
        var line = p.LineStep ?? LineStep;
        var page = p.PageStep ?? MathF.Max(0f, p.ViewportSize);
        var to = step switch
        {
            ScrollbarStep.LineDecrease => d.Shown - line,
            ScrollbarStep.LineIncrease => d.Shown + line,
            ScrollbarStep.PageDecrease => d.Shown - page,
            _ => d.Shown + page,
        };
        Report(to, step);
    }

    void Dragged(Vector2 moved)
    {
        ref readonly var d = ref Data;
        var track = d.Track.Size;
        var grip = d.Grip.Size;
        var room = d.Vertical ? track.Height - grip.Height : track.Width - grip.Width;
        if (!(room > 0f))
            return;
        var along = d.Vertical ? moved.Y : moved.X;
        Report(d.Shown + along * (d.Max - d.Min) / room, ScrollbarStep.Thumb);
    }

    void Report(float to, ScrollbarStep step)
    {
        ref readonly var d = ref Data;
        var value = float.IsFinite(to) ? Math.Clamp(to, d.Min, d.Max) : d.Min;
        if (step == ScrollbarStep.Thumb && value == d.Shown)
            return;
        d.Host.Props.OnValueChange.Invoke(new ScrollbarChange(value, step));
    }

    void Hold(ScrollbarStep step, ref PointerEvent e)
    {
        if (e.Pointer.Kind == PointerKind.Mouse && e.Button != MouseButton.Left)
            return;
        e.Capture();
        ref var d = ref Data;
        d.Held = step;
        d.Holding = true;
        if (d.View is not { } view)
            return;
        d.Next = view.Context.Now + TimeSpan.FromSeconds(Delay);
        Tick(view);
    }

    void OnTick()
    {
        ref var d = ref Data;
        d.Ticking = false;
        if (!d.Holding || !d.Host.IsMounted || d.View is not { } view)
        {
            d.Holding = false;
            return;
        }
        var part = d.Held switch
        {
            ScrollbarStep.LineDecrease => d.BackArrow.Node,
            ScrollbarStep.LineIncrease => d.ForwardArrow.Node,
            ScrollbarStep.PageDecrease => d.BackPage.Node,
            _ => d.ForwardPage.Node,
        };
        if (part is null || (part.States & InputStates.Disabled) != 0)
        {
            d.Holding = false;
            return;
        }
        var now = view.Context.Now;
        if ((part.States & InputStates.Pressed) != 0 && now >= d.Next)
        {
            var interval = d.Held is ScrollbarStep.LineDecrease or ScrollbarStep.LineIncrease
                ? LineInterval
                : PageInterval;
            d.Next = now + TimeSpan.FromSeconds(interval);
            Step(d.Held);
        }
        Tick(view);
    }

    void Tick(UiView view)
    {
        ref var d = ref Data;
        if (d.Ticking || !d.Holding)
            return;
        d.Ticking = true;
        view.Context.Dispatcher.Post(Callback.Of(this, static b => b.OnTick()));
    }

    internal struct Values
    {
        public Host<ScrollbarProps> Host;
        public NodeRef Track;
        public NodeRef Grip;
        public NodeRef BackArrow;
        public NodeRef ForwardArrow;
        public NodeRef BackPage;
        public NodeRef ForwardPage;
        public UiView? View;
        public float Shown;
        public float Min;
        public float Max;
        public bool Vertical;
        public ScrollbarStep Held;
        public bool Holding;
        public bool Ticking;
        public TimeSpan Next;
    }
}
