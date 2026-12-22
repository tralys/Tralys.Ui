using System.Numerics;

namespace Tralys.Ui;

public sealed partial class UiView
{
    readonly List<PointerState> _pointers = [];
    readonly SpareStack<PointerState> _spareStates = new();
    ValueList<Notice> _notices;
    ValueList<Node> _scratchChain;
    Routes<Key> _keyTargets;
    ValueList<Key> _heldKeys;
    ValueList<Node> _landed;
    Held<Node> _focus;
    ValueList<Held<Node>> _focusAncestors;
    bool _focusLost;
    bool _keyboardLast;
    Held<Node> _spacePressed;
    Cursor? _cursor;

    /// <summary>The focused node, if any.</summary>
    public Node? Focused => _focus.Item;

    /// <summary>A press landing at <paramref name="at"/>, in view pixels.</summary>
    /// <returns>Whether the UI took it; <see cref="PointerUp"/> reports its release the same way.</returns>
    public bool PointerDown(
        Pointer p,
        Vector2 at,
        MouseButton b,
        ModifierKeys m,
        TimeSpan t,
        int clicks = 1
    )
    {
        using var entered = BeginInput();
        if (p.Kind != PointerKind.Mouse)
            b = MouseButton.Left;
        var state = StateOf(p);
        var bit = 1 << (int)b;
        state.TakenButtons &= ~bit;
        if (!Down(p, state, at, b, m, t, clicks))
        {
            DropPan(p);
            return false;
        }
        state.TakenButtons |= bit;
        return true;
    }

    bool Down(
        Pointer p,
        PointerState state,
        Vector2 at,
        MouseButton b,
        ModifierKeys m,
        TimeSpan t,
        int clicks
    )
    {
        var first = (state.Buttons & ~state.DismissedButtons) == 0;
        state.Position = at / _scale;
        AnchorPointer(state);
        state.Inside = true;
        state.Modifiers = m;
        if (p.Kind != PointerKind.Mouse)
        {
            if (!state.InContact && clicks == 1)
                clicks = CountTap(state, t);
            state.InContact = true;
        }
        state.Buttons |= 1 << (int)b;
        _keyboardLast = false;
        UseDevice(DeviceOf(p));
        HideFocusRing();
        if (DragDropDrives(state))
            return true;
        var primary = b == MouseButton.Left;

        var hit = HitAt(state.Position);
        if (DismissOnPress(state, b, hit))
        {
            UpdateHover(state);
            return true;
        }
        var target = Live(state.Captor) ?? hit;
        if (target is null)
        {
            if (primary)
                MoveFocus(null, FocusCause.Pointer, visible: false);
            UpdateHover(state);
            return false;
        }
        if ((target._states & InputStates.Disabled) != 0)
        {
            UpdateHover(state);
            return !IsViewRoot(target);
        }
        if (primary)
            ArmPan(p, hit ?? target, state.Position, t);
        if (StopCoasts(target))
        {
            state.DismissedButtons |= 1 << (int)b;
            UpdateHover(state);
            return true;
        }

        var e = EventOf(state, PointerPhase.Down, b, t, clicks);
        var focusBefore = Focused;
        RecordLanded(target);
        Preview(state, target, ref e);
        Bubble(state, target, ref e, PointerPhase.Down);
        var taken = e.Stopped || e.Prevented || !IsViewRoot(target) || Scrolls(target);
        if (!e.Prevented)
        {
            if (first)
                BeginGesture(state, target, primary, b);
            if (primary)
            {
                taken |= BeginPress(state, target, b);
                if (Focused == focusBefore)
                    taken |= FocusOnPress();
                if (clicks == 2)
                    taken |= DoubleClick(target);
            }
        }
        UpdateHover(state);
        return taken;
    }

    /// <summary>A pointer moving to <paramref name="at"/>, in view pixels, holding <paramref name="buttons"/>, and
    /// for a touch or pen touching while <paramref name="inContact"/>. A held button or contact gone missing ends its
    /// press, drag or pan without a click, as its lost release would have.</summary>
    /// <returns>Whether the UI took it.</returns>
    public bool PointerMove(
        Pointer p,
        Vector2 at,
        MouseButtons buttons,
        bool inContact,
        ModifierKeys m,
        TimeSpan t
    )
    {
        using var entered = BeginInput();
        PointerState state;
        if (p.Kind == PointerKind.Touch)
        {
            if (FindState(p) is not { InContact: true } touch)
                return false;
            if (!inContact)
            {
                LoseContact(touch);
                return false;
            }
            state = touch;
        }
        else
        {
            state = StateOf(p);
            if (p.Kind == PointerKind.Pen)
            {
                if (state.InContact && !inContact)
                    LoseContact(state);
            }
            else if ((state.Buttons & ~(int)buttons) is not 0 and var lost)
                LoseButtons(state, lost);
            UseDevice(InputDevice.KeyboardMouse);
        }
        state.Position = at / _scale;
        if (p == _pointerAtBy || !InContact(state))
            AnchorPointer(state);
        state.Inside = true;
        state.Modifiers = m;

        var held = state.Pressing && state.Press.Hold == HoldPhase.Started;
        if (state.Pressing)
        {
            if (
                p.Kind != PointerKind.Mouse
                && Vector2.Distance(state.Position, state.Press.Start) > GestureSlop.Tap
            )
            {
                state.Press.Strayed = true;
                state.Press.Hold = HoldPhase.None;
            }
            UpdatePressed(state);
        }

        if (DragDropDrives(state) || MoveGesture(state, held))
        {
            DragDropMove(state);
            UpdateHover(state);
            return true;
        }
        if (PanMoved(state, t))
        {
            UpdateHover(state);
            return true;
        }

        var target = Live(state.Captor) ?? HitAt(state.Position);
        var taken = false;
        if (target is not null && (target._states & InputStates.Disabled) == 0)
        {
            var e = EventOf(state, PointerPhase.Move, default, t, 0);
            Bubble(state, target, ref e, PointerPhase.Move);
            taken = e.Stopped || e.Prevented;
        }
        UpdateHover(state);
        return taken;
    }

    /// <summary>A press lifting at <paramref name="at"/>, in view pixels.</summary>
    /// <returns>Whether the UI took its press, as <see cref="PointerDown"/> reported it, wherever it lifts and whatever
    /// it runs; a release of a press the view never heard is the host's.</returns>
    public bool PointerUp(Pointer p, Vector2 at, MouseButton b, ModifierKeys m, TimeSpan t)
    {
        using var entered = BeginInput();
        if (p.Kind != PointerKind.Mouse)
            b = MouseButton.Left;
        var state = FindState(p);
        var bit = 1 << (int)b;
        if (state is null || (state.Buttons & bit) == 0)
            return false;
        var taken = (state.TakenButtons & bit) != 0;
        state.Position = at / _scale;
        AnchorPointer(state);
        state.Buttons &= ~bit;
        state.Modifiers = m;

        var dismissed = ReleaseDismissed(state, b);
        if (DragDropDrives(state))
        {
            if (state.Buttons == 0)
                DragDropDrop();
        }
        else if (!dismissed)
        {
            var gestured =
                b == MouseButton.Left && PanClaimed(p)
                || !state.Gesture.Dragging.IsEmpty && state.Gesture.Button == b;
            EndGestureDrag(state, b);
            var hit = HitAt(state.Position);
            var target = Live(state.Captor) ?? hit;
            if (target is not null && (target._states & InputStates.Disabled) == 0)
            {
                var e = new PointerEvent(PointerPhase.Up, p, b, m, t, state.Position, 0)
                {
                    Buttons = HeldButtons(state),
                    IsInContact = p.Kind == PointerKind.Mouse && state.Buttons != 0,
                };
                Bubble(state, target, ref e, PointerPhase.Up);
                if (!e.Prevented)
                {
                    if (!HeldLift(state, b, hit))
                        Release(state, b, hit, overClicks: !gestured);
                    if (b == MouseButton.Right && !e.Stopped)
                        BubbleContextMenu(state, target, MouseButton.Right);
                }
            }
        }
        if (b == MouseButton.Left)
            EndPan(p, t);

        if (LetGo(state, bit, lifted: true) is { } owner)
            LetGoOfPressFocus(owner);
        if (p.Kind != PointerKind.Mouse && state.Buttons == 0)
        {
            state.InContact = false;
            UpdateHover(state);
            Forget(state);
            return taken;
        }
        UpdateHover(state);
        return taken;
    }

    /// <summary>Cancels what <paramref name="p"/> was doing: no release, no click.</summary>
    public void PointerCancel(Pointer p)
    {
        using var entered = BeginInput();
        if (FindState(p) is not { } state)
            return;
        if (Live(state.Captor) is null && state.Pressing && Live(state.Press.Target) is { } target)
            Cancel(state, target);
        var owner = LetGo(state, state.Buttons, lifted: false);
        state.InContact = false;
        state.Inside = false;
        UpdateHover(state);
        if (p.Kind != PointerKind.Mouse)
            Forget(state);
        if (owner is not null)
            LetGoOfPressFocus(owner);
    }

    /// <summary>The pointer left the view: nothing is hovered, and a capture is kept.</summary>
    public void PointerLeave(Pointer p)
    {
        using var entered = BeginInput();
        if (FindState(p) is not { } state)
            return;
        state.Inside = false;
        UpdateHover(state);
    }

    void AnchorPointer(PointerState state)
    {
        _pointerAt = state.Position;
        _pointerAtBy = state.Pointer;
    }

    /// <summary>A key going down, sent to the focused node and its ancestors.</summary>
    /// <returns>Whether the UI took it.</returns>
    public bool KeyDown(Key k, ModifierKeys m, bool repeat)
    {
        using var entered = BeginInput();
        UseDevice(InputDevice.KeyboardMouse);
        _keyboardLast = true;
        if (!IsKeyDown(k))
            _heldKeys.Add(k);
        if (CancelsDragDrop(k))
            return true;
        var target = KeyReceiver();
        if (target is null)
            return false;
        if (!repeat)
            _keyTargets.Went(k, target);
        var e = new KeyEvent(k, m, repeat);
        BubbleKey(target, ref e, down: true);
        _textBlocked = e.Prevented;
        if (e.Prevented || e.Typed)
            return true;
        if (PressFocused(k, m, repeat))
            return true;
        return AfterDown(Chord.Of(k, m), repeat) || e.Stopped;
    }

    bool PressFocused(Key k, ModifierKeys m, bool repeat, bool pad = false)
    {
        if (
            m != ModifierKeys.None
            || _windowInactive
            || Focused is not { } focused
            || focused.Interaction?.Props.IsPressable != true
        )
            return false;
        if (k == Key.Enter)
        {
            if (
                pad
                    ? !focused.Interaction.Props.SpacePresses
                    : !focused.Interaction.Props.EnterPresses
            )
                return false;
            Click(focused);
            return true;
        }
        if (k == Key.Space)
        {
            if (!focused.Interaction.Props.SpacePresses)
                return false;
            if (!repeat && _spacePressed.Item is null)
            {
                _spacePressed = new Held<Node>(focused);
                SetPressed(focused, 1);
            }
            return _spacePressed.Is(focused);
        }
        return false;
    }

    /// <summary>Whether <paramref name="key"/> is held: it went down and hasn't come up, and the window hasn't lost
    /// the keyboard focus since, whichever node it went to or none. Untracked: read it as input arrives.</summary>
    public bool IsKeyDown(Key key)
    {
        for (var i = 0; i < _heldKeys.Count; i++)
        {
            if (_heldKeys[i] == key)
                return true;
        }
        return false;
    }

    /// <summary>A key coming up, sent where its key-down went.</summary>
    /// <returns>Whether the UI took it.</returns>
    public bool KeyUp(Key k, ModifierKeys m)
    {
        using var entered = BeginInput();
        _textBlocked = false;
        for (var i = 0; i < _heldKeys.Count; i++)
        {
            if (_heldKeys[i] == k)
            {
                _heldKeys.RemoveAtSwap(i);
                break;
            }
        }
        var target = _keyTargets.Take(k);
        var taken = false;
        if (target is { IsMounted: true })
        {
            var e = new KeyEvent(k, m, false);
            BubbleKey(target, ref e, down: false);
            taken = e.Stopped || e.Prevented;
        }
        if (k == Key.Space && _spacePressed.Item is { } pressed)
        {
            _spacePressed = default;
            SetPressed(pressed, -1);
            if (pressed.IsMounted && pressed == Focused)
                Click(pressed);
            taken = true;
        }
        return taken;
    }

    Node? ContentRoot()
    {
        if (KeyScopeRoot() is { } scope)
            return scope;
        for (var child = _root._first; child is not null; child = child._next)
        {
            if (child.Host?.Root is { } root)
                return root;
        }
        return null;
    }

    void BubbleKey(Node target, ref KeyEvent e, bool down)
    {
        for (var node = target; node is not null && !e.Stopped; node = KeyParent(node, e.Key))
        {
            if (node.Interaction is not { } interaction)
                continue;
            var handler = down ? interaction.Props.OnKeyDown : interaction.Props.OnKeyUp;
            handler.Invoke(ref e);
        }
    }

    internal bool Focus(Node node, FocusCause cause, bool visible)
    {
        VerifyAccess();
        if (!CanFocus(node))
            return false;
        if (cause == FocusCause.Code && DeferFocus(node))
            return true;
        MoveFocus(node, cause, visible || (cause == FocusCause.Code && _keyboardLast));
        return true;
    }

    bool CanFocus(Node node)
    {
        if (!node.IsMounted || node.View != this || !node.IsFocusable)
            return false;
        return TakesInput(node) && !InExiting(node);
    }

    static bool TakesInput(Node node) => (node._states & InputStates.Disabled) == 0 && Drawn(node);

    void MoveFocus(Node? next, FocusCause cause, bool visible)
    {
        var old = Focused;
        if (next is not null && cause is FocusCause.Tab or FocusCause.Arrow)
            RequestReveal(next, ScrollAlign.Nearest, animate: false);
        if (old == next && !_focusLost)
        {
            _focusVisible = visible;
            if (next is not null && !_windowInactive)
                SetFocusVisible(next, visible);
            return;
        }
        if (next is not null)
            RememberFocusInGroups(next);
        var shows = !_windowInactive;
        if (shows)
        {
            CountFocusMove();
            if (old is not null)
                ShowFocus(old, on: false, visible: false, keep: next);
        }

        _focus = new Held<Node>(next);
        _focusVisible = visible;
        _focusLost = false;
        _focusAncestors.Clear();
        for (var a = next?._parent; a is not null; a = a._parent)
        {
            if (a.IsFocusable)
                _focusAncestors.Add(new Held<Node>(a));
        }
        EditStateChanged();
        if (!shows)
        {
            FocusMoved();
            return;
        }
        if (next is not null)
        {
            ShowFocus(next, on: true, visible, keep: null);
            FocusedWithinMoved(next);
        }

        _focusNotifying++;
        var before = FocusedBefore;
        FocusedBefore = old;
        try
        {
            if (old is not null)
                FocusChanged(old, new FocusChange(false, cause));
            if (next is not null && Focused == next)
                FocusChanged(next, new FocusChange(true, cause));
        }
        finally
        {
            FocusedBefore = before;
            _focusNotifying--;
        }
        FocusMoved();
    }

    static void ShowFocus(Node node, bool on, bool visible, Node? keep)
    {
        node.SetStates(
            on
                ? node._states | InputStates.Focused | (visible ? InputStates.FocusVisible : 0)
                : node._states & ~(InputStates.Focused | InputStates.FocusVisible)
        );
        for (var a = node._parent; a is not null; a = a._parent)
        {
            if (!on && keep is not null && a.IsAncestorOrSelfOf(keep))
            {
                if (a == keep)
                    a.SetStates(a._states & ~InputStates.FocusWithin);
                break;
            }
            a.SetStates(
                on ? a._states | InputStates.FocusWithin : a._states & ~InputStates.FocusWithin
            );
        }
    }

    static void SetFocusVisible(Node node, bool visible)
    {
        var states = visible
            ? node._states | InputStates.FocusVisible
            : node._states & ~InputStates.FocusVisible;
        node.SetStates(states);
    }

    void HideFocusRing()
    {
        if (Focused is { } shown)
            SetFocusVisible(shown, false);
        _focusVisible = false;
    }

    bool FocusOnPress()
    {
        for (var i = 0; i < _landed.Count; i++)
        {
            var node = _landed[i];
            if (!node.IsMounted)
                continue;
            if (node.IsFocusable)
            {
                if (!CanFocus(node))
                    return false;
                MoveFocus(node, FocusCause.Pointer, visible: false);
                return true;
            }
            if (node.Interaction?.Props.IsPressable == true)
                return false;
        }
        if (_landed.Count > 0 && InFocusScope(_landed[0]))
            return false;
        MoveFocus(null, FocusCause.Pointer, visible: false);
        return false;
    }

    // The mounted component's root stands in for the view root: a press on it alone is left to the scene.
    bool IsViewRoot(Node node)
    {
        if (node.Kind == NodeKind.Layer)
            return false;
        for (var p = node._parent; p is not null; p = p._parent)
        {
            if (p == _root)
                return true;
            if (!p.IsTransparent || (p.Host is { } host && host.Root != node))
                return false;
        }
        return node == _root;
    }

    void RecordLanded(Node target)
    {
        _landed.Clear();
        for (var node = target; node is not null; node = node._parent)
        {
            if (!node.IsTransparent)
                _landed.Add(node);
            if (KeepsPointer(node))
                break;
        }
    }

    void ValidateFocus()
    {
        if (!_focus.IsEmpty && (Focused is not { } focused || !CanFocus(focused)))
            _focusLost = true;
        if (!_focusLost)
            return;
        if (ReturnDeparted())
            return;
        Node? fallback = null;
        for (var i = 0; i < _focusAncestors.Count; i++)
        {
            if (_focusAncestors[i].Item is { } candidate && CanFocus(candidate))
            {
                fallback = candidate;
                break;
            }
        }
        if (Focused is not { IsMounted: true })
            _focus = default;
        MoveFocus(fallback, FocusCause.Code, visible: false);
    }

    bool BeginPress(PointerState state, Node target, MouseButton button)
    {
        var owner = PressableOf(target);
        if (owner is not null && PressedByAnother(state, owner))
            owner = null;
        if (state.Pressing)
            EndPress(state);
        var press = state.Press;
        state.Pressing = true;
        press.Target = new Held<Node>(target);
        press.Owner = new Held<Node>(owner);
        press.Start = state.Position;
        press.Button = button;
        press.Strayed = false;
        press.Hold = state.Pointer.Kind == PointerKind.Mouse ? HoldPhase.None : HoldPhase.Waiting;
        press.HoldSince = Context.Now;
        press.Chain.Clear();
        press.Pressed.Clear();
        for (var n = target; n is not null; n = n._parent)
        {
            if (n.IsTransparent)
                continue;
            press.Chain.Add(new Held<Node>(n));
            press.Pressed.Add(false);
            if (KeepsPointer(n))
                break;
        }
        UpdatePressed(state);

        if (owner is not { Interaction: { } interaction })
            return false;
        switch (ModeOf(interaction, state))
        {
            case PressMode.Press:
                Click(owner);
                break;
            case PressMode.Release when state.Captor.Item is null:
                SetCaptor(state, owner);
                break;
        }
        return true;
    }

    static PressMode ModeOf(Interaction interaction, PointerState state) =>
        interaction.Props.PressMode switch
        {
            PressMode.PressOrTap when state.Pointer.Kind == PointerKind.Mouse => PressMode.Press,
            PressMode.PressOrTap => PressMode.Release,
            var mode => mode,
        };

    static Node? PressableOf(Node target)
    {
        for (var n = target; n is not null; n = n._parent)
        {
            if (n.Interaction?.Props.IsPressable == true)
                return n;
            if (KeepsPointer(n))
                return null;
        }
        return null;
    }

    static bool KeepsPointer(Node node) => node.Interaction?.Props.Modal == true;

    void UpdatePressed(PointerState state)
    {
        if (!state.Pressing)
            return;
        var press = state.Press;
        var over = HitAt(state.Position);
        for (var i = 0; i < press.Chain.Count; i++)
        {
            var node = press.Chain[i].Item;
            var now = node is { IsMounted: true } && node.IsAncestorOrSelfOf(over);
            if (now == press.Pressed[i])
                continue;
            press.Pressed[i] = now;
            if (node is not null)
                SetPressed(node, now ? 1 : -1);
        }
    }

    static void SetPressed(Node node, int delta)
    {
        node.PressCount = (byte)Math.Max(0, node.PressCount + delta);
        var states =
            node.PressCount > 0
                ? node._states | InputStates.Pressed
                : node._states & ~InputStates.Pressed;
        node.SetStates(states);
    }

    void EndPress(PointerState state)
    {
        if (!state.Pressing)
            return;
        var press = state.Press;
        for (var i = 0; i < press.Chain.Count; i++)
        {
            if (press.Pressed[i] && press.Chain[i].Item is { } node)
                SetPressed(node, -1);
        }
        press.Chain.Clear();
        press.Pressed.Clear();
        press.Owner = press.Target = default;
        state.Pressing = false;
    }

    void PressDeparted(PointerState state, Node departing)
    {
        var press = state.Press;
        var gone = 0;
        while (gone < press.Chain.Count && departing.IsAncestorOrSelfOf(press.Chain[gone].Item))
            gone++;
        if (gone == press.Chain.Count || departing.IsAncestorOrSelfOf(press.Owner.Item))
        {
            EndPress(state);
            return;
        }
        for (var i = 0; i < gone; i++)
        {
            if (press.Pressed[i] && press.Chain[i].Item is { } node)
                SetPressed(node, -1);
        }
        press.Chain.RemoveFirst(gone);
        press.Pressed.RemoveFirst(gone);
        press.Target = press.Chain[0];
    }

    void Release(PointerState state, MouseButton button, Node? hit, bool overClicks)
    {
        if (
            state.Pressing
            && state.Press is { Owner.Item: { Interaction: { } interaction } owner } press
            && press.Button == button
        )
        {
            var mode = ModeOf(interaction, state);
            var tapped = state.Pointer.Kind == PointerKind.Mouse || !press.Strayed;
            if (
                mode == PressMode.Release
                && tapped
                && owner.IsMounted
                && owner.IsAncestorOrSelfOf(hit)
            )
                Click(owner);
        }
        if (overClicks && button == MouseButton.Left)
        {
            var over = hit is null ? null : PressableOf(hit);
            if (
                over is { Interaction.Props.PressMode: PressMode.ReleaseOver }
                && (over._states & InputStates.Disabled) == 0
            )
                Click(over);
        }
    }

    void Click(Node node)
    {
        if (node.Interaction is not { } interaction || (node._states & InputStates.Disabled) != 0)
            return;
        interaction.Props.OnClick.Invoke();
    }

    // An editor's selection, typing and commit follow the view's focus, so a fault in the app's handler can't skip them.
    void FocusChanged(Node node, FocusChange change)
    {
        if (node.Payload is EditorPayload editor)
            editor.FocusChanged(change);
        node.Interaction?.Props.OnFocusChange.Invoke(change);
    }

    ValueList<Node> _previewChain;

    void Bubble(PointerState state, Node target, ref PointerEvent e, PointerPhase phase)
    {
        e.Target = target;
        for (var node = target; node is not null && !e.Stopped; node = node._parent)
        {
            if (node.Interaction is not { } interaction)
                continue;
            var handler = phase switch
            {
                PointerPhase.Down => interaction.Props.OnPointerDown,
                PointerPhase.Move or PointerPhase.Still => interaction.Props.OnPointerMove,
                PointerPhase.Up => interaction.Props.OnPointerUp,
                _ => interaction.Props.OnPointerCancel,
            };
            if (!handler.IsEmpty)
                Handle(state, node, handler, ref e);
            if (KeepsPointer(node))
                break;
        }
    }

    void Preview(PointerState state, Node target, ref PointerEvent e)
    {
        e.Target = target;
        var start = _previewChain.Count;
        for (var node = target; node is not null; node = node._parent)
        {
            if (node.Interaction is { Props.OnPreviewPointerDown.IsEmpty: false })
                _previewChain.Add(node);
            if (KeepsPointer(node))
                break;
        }
        for (var i = _previewChain.Count - 1; i >= start && !e.Stopped; i--)
        {
            var node = _previewChain[i];
            if (node.Interaction is { Props.OnPreviewPointerDown: { IsEmpty: false } handler })
                Handle(state, node, handler, ref e);
        }
        _previewChain.Truncate(start);
    }

    void Handle(PointerState state, Node node, Handler<PointerEvent> handler, ref PointerEvent e)
    {
        AimAt(ref e, node);
        handler.Invoke(ref e);
        if (e.CaptureRequest is { } captor)
        {
            e.CaptureRequest = null;
            SetCaptor(state, captor);
            PanCaptured(state.Pointer);
        }
        if (e.ReleaseRequest)
        {
            e.ReleaseRequest = false;
            SetCaptor(state, null);
        }
    }

    static void AimAt(ref PointerEvent e, Node node)
    {
        e.Position = LocalPosition(node, e.ViewPosition);
        e.Size = FrameSize(node);
        e.Handler = node;
    }

    internal void PressOn(Node node, Handler<PointerEvent> handler, ref PointerEvent e)
    {
        if (
            e.Phase != PointerPhase.Down
            || !node.IsMounted
            || node.View != this
            || !TakesInput(node)
        )
            return;
        var from = e.Handler;
        var position = e.Position;
        var size = e.Size;
        RecordLanded(node);
        AimAt(ref e, node);
        handler.Invoke(ref e);
        e.Handler = from;
        e.Position = position;
        e.Size = size;
    }

    void Cancel(PointerState state, Node target)
    {
        var e = new PointerEvent(
            PointerPhase.Cancel,
            state.Pointer,
            default,
            default,
            Context.Now,
            state.Position,
            0
        );
        Bubble(state, target, ref e, PointerPhase.Cancel);
    }

    void SetCaptor(PointerState state, Node? captor)
    {
        if (captor is not null && !TakesInput(captor))
            return;
        var old = Live(state.Captor);
        if (old == captor)
            return;
        if (captor is not null)
            CaptureTaken(state, captor);
        if (old is not null)
            SetCapturing(old, false);
        state.Captor = new Held<Node>(captor);
        if (captor is not null)
            SetCapturing(captor, true);
        if (old is not null && captor is not null)
            Cancel(state, old);
        UpdateHover(state);
    }

    void DropCaptor(PointerState state)
    {
        if (Live(state.Captor) is { } captor)
        {
            Cancel(state, captor);
            if (Live(state.Captor) is { } still)
                SetCapturing(still, false);
        }
        state.Captor = default;
    }

    static void SetCapturing(Node captor, bool on)
    {
        for (var n = captor; n is not null; n = n._parent)
        {
            n.CaptureCount = (byte)Math.Max(0, n.CaptureCount + (on ? 1 : -1));
            n.SetStates(
                n.CaptureCount > 0
                    ? n._states | InputStates.Capturing
                    : n._states & ~InputStates.Capturing
            );
        }
    }

    static Node? Live(Node? node) => node is { IsMounted: true } ? node : null;

    static Node? Live(Held<Node> held) => Live(held.Item);

    void UpdateHover(PointerState state)
    {
        var hovers = state.Pointer.Kind == PointerKind.Mouse ? state.Inside : state.InContact;
        var deepest = hovers ? HitAt(state.Position) : null;
        var captor = Live(state.Captor);
        if (captor is not null && deepest is not null && !captor.IsAncestorOrSelfOf(deepest))
            deepest = null;

        ref var chain = ref _scratchChain;
        chain.Clear();
        for (var n = deepest; n is not null; n = n._parent)
        {
            if (captor is not null && !captor.IsAncestorOrSelfOf(n))
                break;
            if (!n.IsTransparent && (n._states & InputStates.Disabled) == 0)
                chain.Add(n);
            if (KeepsPointer(n))
                break;
        }

        var old = state.Hover;
        var exits = _notices.Count;
        for (var i = 0; i < old.Count; i++)
        {
            if (old[i].Item is { } node && chain.IndexOf(node) < 0)
                Unhover(node, notify: true);
        }
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            var node = chain[i];
            if (old.IndexOf(new Held<Node>(node)) >= 0)
                continue;
            node.HoverCount++;
            if (node.HoverCount == 1)
            {
                node.SetStates(node._states | InputStates.Hovered);
                if (node.Interaction?.Props.OnHoverChange is { IsEmpty: false })
                    _notices.Add(
                        new Notice(NoticeKind.Entered, new Held<Node>(node), state.Pointer)
                    );
            }
        }
        state.Hover.Clear();
        for (var i = 0; i < chain.Count; i++)
            state.Hover.Add(new Held<Node>(chain[i]));
        DeliverHover(exits);
        if (state.Pointer.Kind == PointerKind.Mouse)
            UpdateCursor(state);
    }

    void Unhover(Node node, bool notify)
    {
        if (node.HoverCount == 0)
            return;
        node.HoverCount--;
        if (node.HoverCount > 0)
            return;
        node.SetStates(node._states & ~InputStates.Hovered);
        if (notify && node.Interaction?.Props.OnHoverChange is { IsEmpty: false })
            _notices.Add(new Notice(NoticeKind.Exited, new Held<Node>(node), default));
    }

    // Hover changes of live nodes are told at once, exits before enters.
    void DeliverHover(int from)
    {
        if (_notices.Count == from)
            return;
        for (var pass = 0; pass < 2; pass++)
        {
            var kind = pass == 0 ? NoticeKind.Exited : NoticeKind.Entered;
            for (var i = from; i < _notices.Count; i++)
            {
                var notice = _notices[i];
                if (notice.Kind == kind)
                    notice.OnHoverChange.Invoke(kind == NoticeKind.Entered);
            }
        }
        _notices.Truncate(from);
    }

    void UpdateCursor(PointerState state)
    {
        Cursor? cursor = null;
        if (state.Inside)
        {
            var from = Live(state.Captor) ?? (state.Hover.Count > 0 ? state.Hover[0].Item : null);
            for (var n = from; n is not null && cursor is null; n = n._parent)
            {
                cursor = n.Interaction?.Props.Cursor;
                if (KeepsPointer(n))
                    break;
            }
            if (MousePanning())
                cursor = Cursors.ScrollAll;
        }
        if (cursor == _cursor)
            return;
        _cursor = cursor;
        _host.SetCursor(cursor);
    }

    void Departed(Node node)
    {
        for (var p = 0; p < _pointers.Count; p++)
        {
            var state = _pointers[p];
            if (state.Captor.Item is { } captor && node.IsAncestorOrSelfOf(captor))
            {
                SetCapturing(captor, false);
                state.Captor = default;
                _notices.Add(
                    new Notice(
                        NoticeKind.CaptureLost,
                        new Held<Node>(captor),
                        state.Pointer,
                        state.Position
                    )
                );
            }
            if (
                state.Pressing
                && state.Press.Target.Item is { } target
                && node.IsAncestorOrSelfOf(target)
            )
                PressDeparted(state, node);
            for (var i = state.Hover.Count - 1; i >= 0; i--)
            {
                var hovered = state.Hover[i].Item;
                if (hovered is not null && !node.IsAncestorOrSelfOf(hovered))
                    continue;
                if (hovered is not null)
                    Unhover(hovered, notify: true);
                state.Hover.RemoveAt(i);
            }
        }
        if (_spacePressed.Item is { } pressed && node.IsAncestorOrSelfOf(pressed))
        {
            SetPressed(pressed, -1);
            _spacePressed = default;
        }
        if (Focused is { } focused && node.IsAncestorOrSelfOf(focused))
        {
            FocusDeparting(node, focused);
            ShowFocus(focused, on: false, visible: false, keep: null);
            if (!_windowInactive)
                _notices.Add(new Notice(NoticeKind.FocusLost, new Held<Node>(focused), default));
            _focus = default;
            _focusLost = true;
        }
        DepartedGestures(node);
    }

    void DeliverNotices()
    {
        DeliverEditorNotices();
        if (_notices.Count == 0)
            return;
        for (var kind = NoticeKind.CaptureLost; kind <= NoticeKind.DragLeft; kind++)
        {
            for (var i = 0; i < _notices.Count; i++)
            {
                var notice = _notices[i];
                if (notice.Kind != kind)
                    continue;
                switch (kind)
                {
                    case NoticeKind.CaptureLost when !notice.OnPointerCancel.IsEmpty:
                        var e = new PointerEvent(
                            PointerPhase.Cancel,
                            notice.Pointer,
                            default,
                            default,
                            Context.Now,
                            notice.At,
                            0
                        )
                        {
                            Position = notice.Position,
                            Size = notice.Size,
                        };
                        notice.OnPointerCancel.Invoke(ref e);
                        break;
                    case NoticeKind.Exited:
                        notice.OnHoverChange.Invoke(false);
                        break;
                    case NoticeKind.FocusLost:
                        notice.OnFocusChange.Invoke(new FocusChange(false, FocusCause.Code));
                        break;
                    case NoticeKind.DragLeft:
                        notice.OnDragLeave.Invoke();
                        break;
                }
            }
        }
        _notices.Clear();
    }

    UiContext.Entry BeginInput()
    {
        var entered = Context.Enter();
        try
        {
            VerifyAccess();
            Revalidate();
        }
        catch
        {
            entered.Dispose();
            throw;
        }
        return entered;
    }

    void Revalidate()
    {
        DeliverNotices();
        ValidateFocus();
        ValidateCaptures();
    }

    void ValidateCaptures()
    {
        for (var i = 0; i < _pointers.Count; i++)
        {
            var state = _pointers[i];
            if (state.Captor.Item is { } captor && !TakesInput(captor))
                SetCaptor(state, null);
            ValidateDrag(state);
        }
    }

    void InputStep()
    {
        FollowLayout();
        InputStepGestures();
        RunAutoFocus();
        EnterModals();
        SendSystemGestures();
        DeliverNotices();
    }

    void InputSettle()
    {
        FollowLayout();
        RunAutoFocus();
        EnterModals();
        DeliverNotices();
    }

    void FollowLayout()
    {
        Revalidate();
        for (var i = 0; i < _pointers.Count; i++)
        {
            var state = _pointers[i];
            if (state.Pressing)
                UpdatePressed(state);
            UpdateHover(state);
            DragDropFollow(state);
        }
    }

    PointerState StateOf(Pointer pointer)
    {
        if (FindState(pointer) is { } found)
            return found;
        var state = _spareStates.Rent();
        state.Pointer = pointer;
        _pointers.Add(state);
        return state;
    }

    PointerState? FindState(Pointer pointer)
    {
        for (var i = 0; i < _pointers.Count; i++)
        {
            if (_pointers[i].Pointer == pointer)
                return _pointers[i];
        }
        return null;
    }

    void Forget(PointerState state)
    {
        _pointers.Remove(state);
        state.Hover.Clear();
        state.Captor = default;
        EndPress(state);
        state.Buttons = 0;
        state.Gesture = default;
        state.InContact = state.Inside = false;
        _spareStates.Return(state);
    }

    sealed class PointerState
    {
        public Pointer Pointer;
        public Vector2 Position;
        public bool Inside;
        public bool InContact;
        public int Buttons;
        public int TakenButtons;
        public int DismissedButtons;
        public Held<Node> Captor;
        public bool Pressing;
        public readonly Press Press = new();
        public ValueList<Held<Node>> Hover;
        public ModifierKeys Modifiers;
        public GestureState Gesture;
    }

    sealed class Press
    {
        public Held<Node> Target;
        public Held<Node> Owner;
        public Vector2 Start;
        public MouseButton Button;
        public bool Strayed;
        public HoldPhase Hold;
        public TimeSpan HoldSince;
        public ValueList<Held<Node>> Chain;
        public ValueList<bool> Pressed;
    }

    enum NoticeKind : byte
    {
        CaptureLost,
        Exited,
        FocusLost,
        DragLeft,
        Entered,
    }

    // Takes its handler and aim as queued, so a row retired or reused before delivery still tells the item it showed.
    readonly struct Notice
    {
        public readonly NoticeKind Kind;
        public readonly Held<Node> Node;
        public readonly Pointer Pointer;
        public readonly Vector2 At;
        public readonly Vector2 Position;
        public readonly Size Size;
        public readonly Callback<bool> OnHoverChange;
        public readonly Handler<PointerEvent> OnPointerCancel;
        public readonly Callback<FocusChange> OnFocusChange;
        public readonly Callback OnDragLeave;

        public Notice(NoticeKind kind, Held<Node> node, Pointer pointer, Vector2 at = default)
        {
            Kind = kind;
            Node = node;
            Pointer = pointer;
            At = at;
            if (node.Item is not { Interaction: { } interaction } noticed)
                return;
            switch (kind)
            {
                case NoticeKind.CaptureLost:
                    OnPointerCancel = interaction.Props.OnPointerCancel;
                    Position = LocalPosition(noticed, at);
                    Size = FrameSize(noticed);
                    break;
                case NoticeKind.Exited or NoticeKind.Entered:
                    OnHoverChange = interaction.Props.OnHoverChange;
                    break;
                case NoticeKind.FocusLost:
                    OnFocusChange = interaction.Props.OnFocusChange;
                    break;
                case NoticeKind.DragLeft:
                    OnDragLeave = interaction.Props.OnDragLeave;
                    break;
            }
        }
    }
}
