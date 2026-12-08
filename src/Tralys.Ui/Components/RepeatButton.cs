using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct RepeatButtonProps
{
    public TextValue Text { get; init; }

    public Slot Content { get; init; }

    public IconGlyph IconLeft { get; init; }

    public ComponentSize? Size { get; init; }

    /// <summary>The scheme; <see cref="ColorScheme.Primary"/> by default.</summary>
    public ColorScheme? Scheme { get; init; }

    public ComponentVariant Variant { get; init; }

    /// <summary>Seconds a held press waits before it clicks again: 0.5 by default, finite, and never
    /// negative.</summary>
    public float? Delay { get; init; }

    /// <summary>Seconds between later clicks: 0.033 by default, finite, and more than 0.</summary>
    public float? Interval { get; init; }

    public bool Disabled { get; init; }

    public Length Width { get; init; }

    /// <summary>Space between the border and the content; the size's padding by default.</summary>
    public Thickness? Padding { get; init; }

    public Callback OnClick { get; init; }
}

/// <summary>A <see cref="Button"/> that clicks as a press lands, then again once <see cref="RepeatButtonProps.Delay"/>
/// has passed and every <see cref="RepeatButtonProps.Interval"/> after, while the press stays over it, on the
/// context's clock. Space held while it has the focus clicks on the same timing, not on the key's repeats, until the
/// key comes up, another key goes down or the focus moves. Each click runs
/// <see cref="RepeatButtonProps.OnClick"/>.</summary>
public sealed class RepeatButton : Component<RepeatButtonProps>
{
    const float DefaultDelay = 0.5f;
    const float DefaultInterval = 0.033f;

    protected override void Render(Ui ui, in RepeatButtonProps p)
    {
        if (p.Delay is { } delay && !(delay >= 0f && float.IsFinite(delay)))
            throw Refused(
                nameof(p.Delay),
                delay,
                "A repeat button's delay is finite and 0 or more."
            );
        if (p.Interval is { } interval && !(interval > 0f && float.IsFinite(interval)))
            throw Refused(
                nameof(p.Interval),
                interval,
                "A repeat button's interval is finite and more than 0."
            );
        var t = ui.Theme;
        var m = t.Metrics(p.Size ?? ComponentSize.Md);
        ui.CanRun(p.OnClick);
        var model = ui.Model<Repeater>();
        ref var d = ref model.Data;
        d.Host = ui.Self(p);
        d.Root = ui.Ref();
        d.Space = ui.State(false);
        var state = ui.ComponentState;
        if (d.Space.Value && state != ComponentState.Disabled)
            state = ComponentState.Pressed;
        var look = ui.Animated(t.Palette(p.Scheme ?? ColorScheme.Primary, p.Variant, state));
        using (
            ui.ButtonFace(
                m: m,
                background: look.Background,
                border: new Border(1f, look.Border),
                padding: p.Padding ?? ButtonParts.Inside(m.PaddingX, 1f),
                width: p.Width,
                onClick: model.Click,
                pressMode: PressMode.Press,
                onPointerDown: model.PointerDown,
                onPointerUp: model.PointerUp,
                onKeyDown: model.KeyDown,
                onKeyUp: model.KeyUp,
                onFocusChange: model.FocusChange,
                nodeRef: d.Root
            )
        )
        {
            ui.Label(
                text: p.Text,
                content: p.Content,
                iconLeft: p.IconLeft,
                iconRight: default,
                iconSize: m.FontSize,
                gap: m.Gap,
                color: look.Foreground
            );
            ui.ButtonFaceRing();
        }
    }

    static ArgumentOutOfRangeException Refused(string prop, float value, string message) =>
        new(prop, value, message);

    [FramePath]
    internal sealed class Repeater : UiModel<Repeater.Values>
    {
        internal Callback Click => Callback.Of(this, static m => m.Run());

        internal Handler<PointerEvent> PointerDown =>
            Handler<PointerEvent>.Of(this, static (m, ref e) => m.Pressed(ref e));

        internal Handler<PointerEvent> PointerUp =>
            Handler<PointerEvent>.Of(this, static (m, ref e) => m.Lifted(ref e));

        internal Handler<KeyEvent> KeyDown =>
            Handler<KeyEvent>.Of(this, static (m, ref e) => m.Down(ref e));

        internal Handler<KeyEvent> KeyUp =>
            Handler<KeyEvent>.Of(this, static (m, ref e) => m.Up(ref e));

        internal Callback<FocusChange> FocusChange =>
            Callback<FocusChange>.Of(
                this,
                static (m, change) =>
                {
                    if (!change.Focused)
                        m.Data.Space.Value = false;
                }
            );

        void Run()
        {
            ref readonly var p = ref Data.Host.Props;
            p.OnClick.Invoke();
        }

        void Pressed(ref PointerEvent e)
        {
            if (e.Button != MouseButton.Left && e.Pointer.Kind == PointerKind.Mouse)
                return;
            e.Capture();
            ref var d = ref Data;
            if (d.Pointer)
                return;
            d.Pointer = true;
            d.PressedBy = e.Pointer;
            if (!d.Space.Peek)
                Start();
        }

        void Lifted(ref PointerEvent e)
        {
            ref var d = ref Data;
            if (
                e.Pointer == d.PressedBy
                && (e.Button == MouseButton.Left || e.Pointer.Kind != PointerKind.Mouse)
            )
                d.Pointer = false;
        }

        void Down(ref KeyEvent e)
        {
            ref var d = ref Data;
            if (e.Key != Key.Space)
            {
                d.Space.Value = false;
                return;
            }
            if (e.Modifiers != ModifierKeys.None)
                return;
            e.PreventDefault();
            if (e.IsRepeat || d.Space.Peek)
                return;
            var repeating = d.Pointer;
            d.Space.Value = true;
            Run();
            if (!repeating)
                Start();
        }

        void Up(ref KeyEvent e)
        {
            if (e.Key == Key.Space)
                Data.Space.Value = false;
        }

        Callback Tick => Callback.Of(this, static m => m.OnTick());

        void Start()
        {
            ref var d = ref Data;
            if (d.Host.View is { } view)
                d.Repeat.Start(view.Context, d.Host.Props.Delay ?? DefaultDelay, Tick);
        }

        void OnTick()
        {
            ref var d = ref Data;
            var root = d.Root.Node;
            if (root is null || (root.States & InputStates.Disabled) != 0)
            {
                d.Pointer = false;
                d.Space.Value = false;
            }
            if (!d.Pointer && !d.Space.Peek)
                d.Repeat.Stop();
            if (
                d.Host.View is { } view
                && d.Repeat.Due(
                    view.Context,
                    d.Space.Peek || (root is not null && (root.States & InputStates.Pressed) != 0),
                    d.Host.Props.Interval ?? DefaultInterval,
                    Tick
                )
            )
                Run();
        }

        internal struct Values
        {
            public Host<RepeatButtonProps> Host;
            public NodeRef Root;
            public HoldRepeat Repeat;
            public State<bool> Space;
            public Pointer PressedBy;
            public bool Pointer;
        }
    }
}

[FramePath]
internal struct HoldRepeat
{
    DueTick _tick;
    TimeSpan _due;
    bool _held;

    public void Start(UiContext context, double delay, in Callback tick)
    {
        _held = true;
        _due = DueTick.After(context.Now, delay);
        _tick.Post(context, _due, tick);
    }

    public void Stop() => _held = false;

    public bool Due(UiContext context, bool pressed, double interval, in Callback tick)
    {
        if (!_tick.Take(context) || !_held)
            return false;
        var now = context.Now;
        var due = pressed && now >= _due;
        if (due)
            _due = DueTick.After(now, interval);
        _tick.Post(context, _due > now ? _due : DueTick.After(now, interval), tick);
        return due;
    }
}
