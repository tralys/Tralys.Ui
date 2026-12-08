using System.Numerics;

namespace Tralys.Ui;

public sealed partial class UiView
{
    const float StickDeadZone = 0.25f;
    static readonly TimeSpan DPadDelay = TimeSpan.FromSeconds(0.4);
    static readonly TimeSpan DPadInterval = TimeSpan.FromSeconds(0.08);

    InputDevice _device;
    GamepadStyle _gamepadStyle;
    GamepadButton? _dpadHeld;
    TimeSpan _dpadDue;
    Routes<GamepadButton> _buttonTargets;

    /// <summary>What the player last used: a key down, a mouse or pen moving, pressing or turning the wheel, a touch
    /// landing, a gamepad button, or a stick past its dead zone. A view starts at
    /// <see cref="InputDevice.KeyboardMouse"/>.</summary>
    public InputDevice InputDevice => _device;

    /// <summary>Whose layout the gamepad in hand is labelled in, which the host sets from the pad it reads.</summary>
    public GamepadStyle GamepadStyle
    {
        get => _gamepadStyle;
        set
        {
            VerifyAccess();
            if (_gamepadStyle == value)
                return;
            _gamepadStyle = value;
            InvalidateEnv(_root, EnvReads.Device);
        }
    }

    internal UiView ReadDevice(Builder builder)
    {
        Reads(builder, EnvReads.Device);
        return this;
    }

    internal void UseDevice(InputDevice device)
    {
        if (_device == device)
            return;
        _device = device;
        InvalidateEnv(_root, EnvReads.Device);
    }

    internal Node? KeyReceiver() => (_windowInactive ? null : Focused) ?? ContentRoot();

    bool CancelsDragDrop(Key key)
    {
        if (key != Key.Escape || !_dragDrop.Active)
            return false;
        CancelDragDrop();
        return true;
    }

    bool AfterDown(Chord chord, bool repeat)
    {
        var pad = chord.Button is not null;
        var back = pad ? chord.Button == GamepadButton.East : chord.Key == Key.Escape;
        if (back && !pad && DismissTopmostLayer())
            return true;
        if (RunShortcuts(chord, repeat))
            return true;
        if (!repeat && RunActions(chord))
            return true;
        if (back && pad && DismissTopmostLayer())
            return true;
        if (chord.Button is { } button)
            return ArrowOf(button) is { } step
                && Context.DPadNavigates
                && ArrowNavigate(step, pad: true);
        var m = chord.Modifiers;
        if ((m & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Gui)) != 0)
            return false;
        if (chord.Key == Key.Tab)
            return TabNavigate(backward: (m & ModifierKeys.Shift) != 0);
        return ArrowOf(chord.Key) is { } direction
            && Context.ArrowKeysNavigate
            && ArrowNavigate(direction, pad: false);
    }

    static NavDirection? ArrowOf(Key key) =>
        key switch
        {
            Key.Left => NavDirection.Left,
            Key.Up => NavDirection.Up,
            Key.Right => NavDirection.Right,
            Key.Down => NavDirection.Down,
            _ => null,
        };

    static NavDirection? ArrowOf(GamepadButton button) =>
        button switch
        {
            GamepadButton.DPadLeft => NavDirection.Left,
            GamepadButton.DPadUp => NavDirection.Up,
            GamepadButton.DPadRight => NavDirection.Right,
            GamepadButton.DPadDown => NavDirection.Down,
            _ => null,
        };

    static Key KeyOf(GamepadButton button) =>
        button switch
        {
            GamepadButton.South => Key.Enter,
            GamepadButton.East => Key.Escape,
            GamepadButton.DPadUp => Key.Up,
            GamepadButton.DPadDown => Key.Down,
            GamepadButton.DPadLeft => Key.Left,
            GamepadButton.DPadRight => Key.Right,
            _ => Key.None,
        };

    /// <summary>A gamepad button going down or up. <see cref="GamepadButton.East"/> going down cancels a running
    /// drag-and-drop, as Escape does, before anything hears it. Else it bubbles from the focused node as a gamepad
    /// event, then as the key it stands for (the D-pad as arrows, <see cref="GamepadButton.South"/> as Enter and East
    /// as Escape); then shortcuts and actions see the button itself, East dismisses, and the D-pad navigates. A held
    /// D-pad repeats.</summary>
    /// <returns>Whether the UI took it.</returns>
    public bool Gamepad(GamepadButton b, bool down)
    {
        using var entered = BeginInput();
        if (!down)
            return GamepadUp(b);
        UseDevice(InputDevice.Gamepad);
        _keyboardLast = true;
        if (ArrowOf(b) is not null)
        {
            _dpadHeld = b;
            _dpadDue = Context.Now + DPadDelay;
        }
        return GamepadDown(b, repeat: false);
    }

    bool GamepadDown(GamepadButton b, bool repeat)
    {
        if (CancelsDragDrop(KeyOf(b)))
            return true;
        var target = KeyReceiver();
        if (target is null)
            return false;
        if (!repeat)
            _buttonTargets.Went(b, target);
        var pad = new GamepadEvent(b, isDown: true, repeat);
        BubbleGamepad(target, ref pad);
        if (pad.Prevented)
            return true;
        var taken = pad.Stopped;
        if (!pad.Stopped && KeyOf(b) is not Key.None and var key)
        {
            var e = new KeyEvent(key, ModifierKeys.None, repeat) { FromGamepad = true };
            BubbleKey(target, ref e, down: true);
            if (e.Prevented || PressFocused(key, ModifierKeys.None, repeat, pad: true))
                return true;
            taken |= e.Stopped;
        }
        return AfterDown(Chord.Of(b), repeat) || taken;
    }

    bool GamepadUp(GamepadButton b)
    {
        if (_dpadHeld == b)
            _dpadHeld = null;
        return _buttonTargets.Take(b) is { IsMounted: true } target && Lift(b, target);
    }

    bool Lift(GamepadButton b, Node target)
    {
        var pad = new GamepadEvent(b, isDown: false, isRepeat: false);
        BubbleGamepad(target, ref pad);
        if (pad.Stopped || pad.Prevented)
            return true;
        if (KeyOf(b) is Key.None)
            return false;
        var e = new KeyEvent(KeyOf(b), ModifierKeys.None, false);
        BubbleKey(target, ref e, down: false);
        return e.Stopped || e.Prevented;
    }

    /// <summary>A gamepad stick moved to <paramref name="value"/>, -1 to 1 on each axis with Y down; the host sends
    /// every change, the return to centre included. It bubbles from the focused node and never moves focus.</summary>
    /// <returns>Whether the UI took it.</returns>
    public bool Stick(GamepadStick s, Vector2 value)
    {
        using var entered = BeginInput();
        if (value.LengthSquared() > StickDeadZone * StickDeadZone)
            UseDevice(InputDevice.Gamepad);
        if (KeyReceiver() is not { } target)
            return false;
        var e = new GamepadEvent(s, value);
        BubbleGamepad(target, ref e);
        return e.Stopped || e.Prevented;
    }

    void BubbleGamepad(Node target, ref GamepadEvent e)
    {
        for (var node = target; node is not null && !e.Stopped; node = node._parent)
        {
            if (node.Interaction is { } interaction)
                interaction.Props.OnGamepad.Invoke(ref e);
        }
    }

    void RepeatDPad(TimeSpan now)
    {
        if (_dpadHeld is not { } held || now < _dpadDue)
            return;
        _dpadDue += DPadInterval;
        if (_dpadDue <= now)
            _dpadDue = now + DPadInterval;
        Revalidate();
        GamepadDown(held, repeat: true);
    }

    struct Routes<TKey>
        where TKey : struct, Enum
    {
        ValueList<Route> _routes;

        public void Went(TKey key, Node target)
        {
            for (var i = 0; i < _routes.Count; i++)
            {
                if (EqualityComparer<TKey>.Default.Equals(_routes[i].Key, key))
                {
                    _routes[i] = new Route(key, new Held<Node>(target));
                    return;
                }
            }
            _routes.Add(new Route(key, new Held<Node>(target)));
        }

        public Node? Take(TKey key)
        {
            for (var i = 0; i < _routes.Count; i++)
            {
                if (!EqualityComparer<TKey>.Default.Equals(_routes[i].Key, key))
                    continue;
                var target = _routes[i].Target.Item;
                _routes.RemoveAtSwap(i);
                return target;
            }
            return null;
        }

        public bool TakeLast(out TKey key, out Node? target)
        {
            if (_routes.Count == 0)
            {
                key = default;
                target = null;
                return false;
            }
            var route = _routes.Pop();
            key = route.Key;
            target = route.Target.Item;
            return true;
        }

        readonly record struct Route(TKey Key, Held<Node> Target);
    }
}
