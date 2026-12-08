using System.Numerics;
using System.Runtime.CompilerServices;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct TooltipProps
{
    /// <summary>What a worded tooltip says; empty or blank shows nothing.</summary>
    public TextValue Text { get; init; }

    /// <summary>What a rich tooltip shows when it has no <see cref="Text"/>.</summary>
    public Slot Content { get; init; }

    /// <summary>Whether the tooltip shows; null leaves it to hover, a finger's hold and keyboard focus.</summary>
    public bool? Open { get; init; }

    public Callback<bool> OnOpenChange { get; init; }

    /// <summary>Where the tooltip opens against what is written inside it; <see cref="PlacementMode.Top"/> by
    /// default.</summary>
    public PlacementMode? Placement { get; init; }

    /// <summary>Seconds a pointer rests on the trigger before the tooltip shows: 0.3 by default, finite, and never
    /// negative.</summary>
    public float? Delay { get; init; }

    /// <summary>The frame's rung, which sets a worded tooltip's font and the width it wraps at;
    /// <see cref="ComponentSize.Md"/> by default.</summary>
    public ComponentSize? Size { get; init; }

    /// <summary>The node the tip opens against in place of what is written inside it, such as a link inside a rich text
    /// that nothing can be written around; <see cref="Open"/> then shows it, from the link's
    /// <c>onHoverChange</c>.</summary>
    public NodeRef Anchor { get; init; }
}

/// <summary>Shows a tip in a floating frame against what is written inside it, its trigger, above it by default and
/// 4 units off, taking no input. A view shows one at a time: the mouse resting on a trigger shows its tip after
/// <see cref="TooltipProps.Delay"/>, and moving onto another while one shows, or within half a second after, shows that
/// one at once; leaving a trigger nested in another hands the tip back to the outer one still under the pointer. A
/// finger held on a trigger shows its tip after the delay, and it goes as the finger lifts or strays past a tap. A
/// mouse or pen pressing a trigger hides its tip, and the tip stays hidden until the pointer leaves the trigger. No tip
/// shows while a layer that takes input, such as a popover or menu, shows from inside its trigger, though the pointer
/// over that layer or the focus in it is inside the trigger too.
/// Keyboard or gamepad focus moving inside a trigger shows its tip at once. It draws nothing while its trigger is
/// hidden or collapsed, and goes as its trigger is clipped out of view. <see cref="TooltipProps.Open"/> reports through
/// <see cref="TooltipProps.OnOpenChange"/>; null leaves it to the tooltip.</summary>
/// <remarks>A worded tip draws in the theme's strong foreground, padded as text and wrapping at its size's measure;
/// a rich one is padded as a block, at its natural width.</remarks>
[Children]
public sealed class Tooltip : Component<TooltipProps>
{
    protected override void Render(Ui ui, in TooltipProps p)
    {
        if (p.Delay is { } delay && !(delay >= 0f && float.IsFinite(delay)))
            throw Refused(nameof(p.Delay), delay);
        var model = ui.Model<TooltipModel>();
        ref var d = ref model.Data;
        d.Shown = ui.State(false);
        d.Anchor = ui.Ref();
        d.Host = ui.Self(p);
        ui.Effect(model, 0, static (m, _, cx) => m.Attach(cx.View));
        var focused = p.Open is null && ui.IsFocusWithin && model.FocusVisible;
        ui.Effect(model, focused, static (m, f, _) => m.FocusMoved(f));
        using (
            ui.Box(
                onHoverChange: model.Hover,
                onPointerDown: model.Down,
                onPointerMove: model.Move,
                onPointerUp: model.Up,
                onPointerCancel: model.Up,
                nodeRef: d.Anchor
            )
        )
            ui.Children();
        if (!(p.Open ?? d.Shown.Value) || !TooltipModel.Shows(p))
            return;
        var t = ui.Theme;
        var size = p.Size ?? ComponentSize.Md;
        var m = t.Metrics(size);
        var worded = !p.Text.IsNull;
        using (
            ui.Positioner(
                anchor: p.Anchor.IsNone ? d.Anchor : p.Anchor,
                placement: p.Placement ?? PlacementMode.Top,
                sideOffset: 4f,
                hit: LayerHit.PassThrough,
                tier: LayerTier.Tooltip,
                dismissOn: Dismiss.AnchorHidden,
                onDismiss: model.Dismissed,
                maxWidth: worded ? m.Measure : Length.Auto
            )
        )
        using (ui.OverlayFrame(size: size, inset: worded ? OverlayInset.Text : OverlayInset.Block))
        {
            if (worded)
                ui.Text(
                    p.Text,
                    color: t.Color(ColorToken.FgStrong),
                    fontSize: m.FontSize,
                    fontWeight: t.Weight(WeightToken.Interface),
                    wrap: true
                );
            else
                p.Content.Render(ui);
        }
    }

    static ArgumentOutOfRangeException Refused(string prop, float value) =>
        new(prop, value, "A tooltip's delay is finite and 0 or more.");
}

[FramePath]
internal sealed class TooltipModel : UiModel<TooltipModel.Values>, IHoverDelayed
{
    const float DefaultDelay = 0.3f;

    internal Callback<bool> Hover => Callback<bool>.Of(this, static (m, on) => m.Hovered(on));

    internal Handler<PointerEvent> Down =>
        Handler<PointerEvent>.Of(this, static (m, ref e) => m.Pressed(ref e));

    internal Handler<PointerEvent> Move =>
        Handler<PointerEvent>.Of(this, static (m, ref e) => m.Moved(ref e));

    internal Handler<PointerEvent> Up =>
        Handler<PointerEvent>.Of(this, static (m, ref e) => m.Lifted(ref e));

    internal Callback Dismissed => Callback.Of(this, static m => m.LostAnchor());

    internal bool Quelled => Data.Quelled;

    internal bool Covered =>
        Data.Anchor.Node is { } trigger && Data.Host.View?.HoldsShownInputLayer(trigger) == true;

    internal bool Holds(Node layer) => Data.Anchor.Node?.IsAncestorOrSelfOf(layer) == true;

    internal bool FocusVisible =>
        Data.Host.View?.Focused is { } focused && (focused.States & InputStates.FocusVisible) != 0;

    internal bool HasTip => Shows(Data.Host.Props);

    internal float Delay => Data.Host.Props.Delay ?? DefaultDelay;

    TimeSpan IHoverDelayed.HoverDelay => HasTip ? TimeSpan.FromSeconds(Delay) : TimeSpan.Zero;

    internal static bool Shows(in TooltipProps p) =>
        p.Text.IsNull ? !p.Content.IsEmpty : !p.Text.Span.IsWhiteSpace();

    internal void Attach(UiView view)
    {
        ref var d = ref Data;
        d.Coordinator = TooltipCoordinator.Of(view);
        if (d.Hovered)
            d.Coordinator.Hovered(this, true);
    }

    internal void Report(bool shown)
    {
        ref readonly var d = ref Data;
        d.Shown.Value = shown;
        d.Host.Props.OnOpenChange.Invoke(shown);
    }

    internal void FocusMoved(bool focused) => Data.Coordinator?.Focused(this, focused);

    protected override void Reset() => Data.Coordinator?.Leave(this);

    void Hovered(bool on)
    {
        ref var d = ref Data;
        d.Hovered = on;
        if (!on && !d.Pressing)
            d.Quelled = false;
        d.Coordinator?.Hovered(this, on);
    }

    void Pressed(ref PointerEvent e)
    {
        ref var d = ref Data;
        if (e.Pointer.Kind == PointerKind.Touch)
        {
            d.Coordinator?.FingerDown(this, e.Pointer, e.ViewPosition);
            return;
        }
        d.Quelled = true;
        d.Pressing = true;
        d.Coordinator?.Quell(this);
    }

    void Moved(ref PointerEvent e)
    {
        ref var d = ref Data;
        if (e.Pointer.Kind == PointerKind.Touch)
        {
            d.Coordinator?.FingerMoved(e.Pointer, e.ViewPosition);
            return;
        }
        if (!d.Pressing || e.Buttons != MouseButtons.None)
            return;
        d.Pressing = false;
        if (!d.Hovered)
            d.Quelled = false;
    }

    void Lifted(ref PointerEvent e)
    {
        ref var d = ref Data;
        if (e.Pointer.Kind == PointerKind.Touch)
        {
            d.Coordinator?.FingerGone(e.Pointer);
            return;
        }
        d.Pressing = false;
        var at = e.Position;
        if (at.X < 0f || at.Y < 0f || at.X >= e.Size.Width || at.Y >= e.Size.Height)
            d.Quelled = false;
    }

    void LostAnchor()
    {
        ref readonly var d = ref Data;
        if (d.Host.Props.Open is null)
            d.Coordinator?.Hide(this);
        else
            d.Host.Props.OnOpenChange.Invoke(false);
    }

    internal struct Values
    {
        public Host<TooltipProps> Host;
        public State<bool> Shown;
        public NodeRef Anchor;
        public TooltipCoordinator? Coordinator;
        public bool Hovered;
        public bool Quelled;
        public bool Pressing;
    }
}

[FramePath]
internal sealed class TooltipCoordinator
{
    static readonly ConditionalWeakTable<UiView, TooltipCoordinator> Views = new();
    static readonly TimeSpan Afterglow = TimeSpan.FromSeconds(0.5);

    readonly UiView _view;
    readonly List<Held<TooltipModel>> _hovered = new(8);
    Held<TooltipModel> _current;
    bool _revealed;
    bool _touch;
    DueTick _tick;
    TimeSpan _revealAt;
    TimeSpan _hiddenAt;
    bool _hasHidden;
    Held<TooltipModel> _fingerOwner;
    Pointer _finger;
    Vector2 _fingerFrom;
    bool _strayed;

    [ColdPath]
    TooltipCoordinator(UiView view)
    {
        _view = view;
        view.OnInputLayerShowing = Callback<Node>.Of(
            this,
            static (c, layer) => c.LayerShowing(layer)
        );
    }

    public static TooltipCoordinator Of(UiView view) =>
        Views.GetValue(view, static v => new TooltipCoordinator(v));

    TimeSpan Now => _view.Context.Now;

    public void Hovered(TooltipModel model, bool on)
    {
        if (!on)
        {
            Left(model);
            return;
        }
        var held = new Held<TooltipModel>(model);
        if (!_hovered.Contains(held))
            _hovered.Add(held);
        if (
            _view.InputDevice != InputDevice.Touch
            && model.HasTip
            && !model.Quelled
            && !model.Covered
        )
            Arm(model, delayed: true, touch: false);
    }

    public void Focused(TooltipModel model, bool on)
    {
        if (on && model.HasTip && !model.Covered)
            Arm(model, delayed: false, touch: false);
        else if (!on && _current.Is(model) && !_hovered.Contains(new Held<TooltipModel>(model)))
            Hide(model);
    }

    public void FingerDown(TooltipModel model, Pointer finger, Vector2 at)
    {
        if (_fingerOwner.Item is not null || !model.HasTip || model.Covered)
            return;
        _fingerOwner = new Held<TooltipModel>(model);
        _finger = finger;
        _fingerFrom = at;
        _strayed = false;
        Arm(model, delayed: true, touch: true);
    }

    public void FingerMoved(Pointer finger, Vector2 at)
    {
        if (_fingerOwner.Item is null || finger != _finger || _strayed)
            return;
        if (Vector2.Distance(at, _fingerFrom) <= GestureSlop.Tap)
            return;
        _strayed = true;
        if (_touch && _current.Item is { } shown)
            Hide(shown);
    }

    public void FingerGone(Pointer finger)
    {
        if (_fingerOwner.Item is null || finger != _finger)
            return;
        _fingerOwner = default;
        if (_touch && _current.Item is { } shown)
            Hide(shown);
    }

    public void Hide(TooltipModel model)
    {
        if (!_current.Is(model))
            return;
        var revealed = _revealed;
        _current = default;
        _revealed = false;
        if (!revealed)
            return;
        _hiddenAt = Now;
        _hasHidden = true;
        model.Report(false);
    }

    public void Quell(TooltipModel model)
    {
        if (!_current.Is(model) || _touch)
            return;
        var revealed = _revealed;
        _current = default;
        _revealed = false;
        if (revealed)
            model.Report(false);
    }

    void LayerShowing(Node layer)
    {
        if (_current.Item is { } model && model.Holds(layer))
            Quell(model);
    }

    public void Leave(TooltipModel model)
    {
        _hovered.Remove(new Held<TooltipModel>(model));
        if (_fingerOwner.Is(model))
            _fingerOwner = default;
        if (!_current.Is(model))
            return;
        if (_revealed)
        {
            _hiddenAt = Now;
            _hasHidden = true;
        }
        _current = default;
        _revealed = false;
    }

    void Left(TooltipModel model)
    {
        _hovered.Remove(new Held<TooltipModel>(model));
        if (_fingerOwner.Is(model))
            FingerGone(_finger);
        if (!_current.Is(model))
            return;
        if (!_touch)
        {
            for (var i = _hovered.Count - 1; i >= 0; i--)
            {
                if (_hovered[i].Item is not { HasTip: true, Quelled: false, Covered: false } outer)
                    continue;
                Arm(outer, delayed: true, touch: false);
                return;
            }
        }
        Hide(model);
    }

    void Arm(TooltipModel model, bool delayed, bool touch)
    {
        if (_current.Is(model) && _touch == touch)
        {
            if (!delayed && !_revealed)
                Reveal(model);
            return;
        }
        var now = Now;
        var hop = !touch && (_revealed || _hasHidden && now - _hiddenAt < Afterglow);
        if (_current.Item is { } shown)
            Hide(shown);
        _current = new Held<TooltipModel>(model);
        _touch = touch;
        if (delayed && !hop)
        {
            _revealAt = DueTick.After(now, model.Delay);
            Tick();
        }
        else
            Reveal(model);
    }

    void Reveal(TooltipModel model)
    {
        _revealed = true;
        model.Report(true);
    }

    void Tick() => _tick.Post(_view.Context, _revealAt, Callback.Of(this, static c => c.OnTick()));

    void OnTick()
    {
        if (!_tick.Take(_view.Context) || _current.Item is not { } current || _revealed)
            return;
        if (Now < _revealAt)
            Tick();
        else if (current.Covered)
            _current = default;
        else
            Reveal(current);
    }
}
