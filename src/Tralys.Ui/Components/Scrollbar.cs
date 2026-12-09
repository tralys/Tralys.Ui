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
public readonly record struct ScrollbarChange(double Value, ScrollbarStep Step);

public readonly record struct ScrollbarProps
{
    public double Value { get; init; }

    public Callback<ScrollbarChange> OnValueChange { get; init; }

    public double Min { get; init; }

    /// <summary>The largest value; one below <see cref="Min"/> counts as it.</summary>
    public double Max { get; init; }

    /// <summary>How much of the range shows at once, in the range's units, which sizes the thumb.</summary>
    public double ViewportSize { get; init; }

    /// <summary>How far an arrow steps: 16 by default.</summary>
    public double? LineStep { get; init; }

    /// <summary>How far a press on the track steps: <see cref="ViewportSize"/> by default.</summary>
    public double? PageStep { get; init; }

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
    internal const float LineStep = 16f;

    static readonly Thickness BeforeVertical = new(Gap, 0f, 0f, 0f);
    static readonly Thickness BeforeHorizontal = new(0f, Gap, 0f, 0f);

    protected override void Render(Ui ui, in ScrollbarProps p)
    {
        var t = ui.Theme;
        var vertical = (p.Orientation ?? Orientation.Vertical) == Orientation.Vertical;
        var min = double.IsFinite(p.Min) ? p.Min : 0d;
        var max = double.IsFinite(p.Max) ? Math.Max(min, p.Max) : min;
        var value = double.IsFinite(p.Value) ? Math.Clamp(p.Value, min, max) : min;
        var viewport = double.IsFinite(p.ViewportSize) ? Math.Max(0d, p.ViewportSize) : 0d;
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
        var drag = ui.Model<ThumbDrag>();
        drag.Bind(default, bar.Moved, default);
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
                ui.Layout(
                    algorithm: ScrollbarTrackLayout.Instance,
                    state: new ScrollbarTrack(
                        vertical,
                        range > 0d ? (float)((value - min) / range) : 0f,
                        range > 0d ? (float)(viewport / (range + viewport)) : 0f,
                        t.Metrics(ComponentSize.Xs).Height
                    ),
                    grow: 1f,
                    width: vertical ? Breadth : Length.Auto,
                    height: vertical ? Length.Auto : Breadth,
                    minWidth: vertical ? Length.Auto : 0f,
                    minHeight: vertical ? 0f : Length.Auto,
                    nodeRef: d.Track
                )
            )
            {
                if (range > 0d)
                {
                    using (
                        ui.Box(
                            onClick: bar.PageBack,
                            pressMode: PressMode.Press,
                            focusable: false,
                            onPointerDown: bar.PageBackDown,
                            onPointerUp: bar.Release,
                            onPointerCancel: bar.Release,
                            nodeRef: d.BackPage
                        )
                    ) { }
                    ui.ScrollbarThumb(drag: drag, nodeRef: d.Grip);
                    using (
                        ui.Box(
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
    public required ThumbDrag Drag { get; init; }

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
                radius: t.Radius(RadiusToken.Md),
                background: ui.Animate(color),
                onPointerDown: drag.Down,
                onPointerMove: drag.Move,
                onPointerUp: drag.Up,
                onPointerCancel: drag.Cancel,
                nodeRef: p.NodeRef
            )
        ) { }
    }
}

internal readonly record struct ScrollbarTrack(
    bool Vertical,
    float Share,
    float Grip,
    float Shortest
);

[FramePath]
internal sealed class ScrollbarTrackLayout : LayoutAlgorithm<ScrollbarTrack>
{
    public static readonly ScrollbarTrackLayout Instance = new();

    public override Size Measure(
        ref LayoutContext cx,
        ScrollbarTrack track,
        AvailableSpace width,
        AvailableSpace height
    ) => track.Vertical ? new Size(Scrollbar.Breadth, 0f) : new Size(0f, Scrollbar.Breadth);

    public override void Arrange(ref LayoutContext cx, ScrollbarTrack track, Size size)
    {
        if (cx.ChildCount < 3)
            return;
        var length = track.Vertical ? size.Height : size.Width;
        var across = track.Vertical ? size.Width : size.Height;
        var grip = MathF.Min(
            length,
            MathF.Max(length * track.Grip, length > track.Shortest ? track.Shortest : 0f)
        );
        var back = (length - grip) * track.Share;
        Place(ref cx, 0, 0f, back, across, track.Vertical);
        Place(ref cx, 1, back, grip, across, track.Vertical);
        Place(ref cx, 2, back + grip, length - back - grip, across, track.Vertical);
    }

    static void Place(
        ref LayoutContext cx,
        int index,
        float start,
        float length,
        float across,
        bool vertical
    ) =>
        cx.PlaceChild(
            index,
            vertical ? new Rect(0f, start, across, length) : new Rect(start, 0f, length, across)
        );
}

[FramePath]
internal sealed class ScrollbarModel : UiModel<ScrollbarModel.Values>
{
    const double Delay = 0.25;
    const double LineInterval = 0.05;
    const double PageInterval = 0.1;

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
        Handler<PointerEvent>.Of(this, static (b, ref e) => b.Data.Repeat.Stop());

    internal Callback<Vector2> Moved =>
        Callback<Vector2>.Of(this, static (b, moved) => b.Dragged(moved));

    Callback Tick => Callback.Of(this, static b => b.OnTick());

    void Step(ScrollbarStep step)
    {
        ref readonly var d = ref Data;
        ref readonly var p = ref d.Host.Props;
        var line = p.LineStep ?? Scrollbar.LineStep;
        var page = p.PageStep ?? Math.Max(0d, p.ViewportSize);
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

    void Report(double to, ScrollbarStep step)
    {
        ref readonly var d = ref Data;
        var value = double.IsFinite(to) ? Math.Clamp(to, d.Min, d.Max) : d.Min;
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
        if (d.Host.View is { } view)
            d.Repeat.Start(view.Context, Delay, Tick);
    }

    void OnTick()
    {
        ref var d = ref Data;
        var part = d.Held switch
        {
            ScrollbarStep.LineDecrease => d.BackArrow.Node,
            ScrollbarStep.LineIncrease => d.ForwardArrow.Node,
            ScrollbarStep.PageDecrease => d.BackPage.Node,
            _ => d.ForwardPage.Node,
        };
        if (part is null || (part.States & InputStates.Disabled) != 0)
            d.Repeat.Stop();
        var interval = d.Held is ScrollbarStep.LineDecrease or ScrollbarStep.LineIncrease
            ? LineInterval
            : PageInterval;
        if (
            d.Host.View is { } view
            && d.Repeat.Due(
                view.Context,
                part is not null && (part.States & InputStates.Pressed) != 0,
                interval,
                Tick
            )
        )
            Step(d.Held);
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
        public double Shown;
        public double Min;
        public double Max;
        public bool Vertical;
        public ScrollbarStep Held;
        public HoldRepeat Repeat;
    }
}
