using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

public sealed partial class UiView
{
    readonly ScopeActionsSource _scopeActions = new();
    ValueList<ShortcutHook> _shortcuts;
    ValueList<ActionScopeState> _scopes;
    ActionScopeState? _rootScope;
    ValueList<Held<Node>> _actionBoxes;
    ValueList<ActionInfo> _actionInfos;
    ValueList<ActionInfo> _actionsNow;
    ValueList<ActionInfo> _actionsChecked;

    internal void AddShortcut(ShortcutHook hook) => _shortcuts.Add(hook);

    internal void RemoveShortcut(ShortcutHook hook)
    {
        var index = _shortcuts.IndexOf(hook);
        if (index >= 0)
            _shortcuts.RemoveAt(index);
    }

    bool RunShortcuts(Chord chord, bool repeat)
    {
        var target = KeyReceiver();
        var modal = TopmostModal();
        ShortcutHook? best = null;
        var bestDistance = int.MaxValue;
        for (var i = 0; i < _shortcuts.Count; i++)
        {
            var shortcut = _shortcuts[i];
            if (
                shortcut.Disabled
                || (repeat && !shortcut.Repeat)
                || shortcut.Chord.IsEmpty
                || shortcut.Chord != chord
                || shortcut.Host is not { IsMounted: true } host
            )
                continue;
            var distance = Distance(target, host.Node);
            if (shortcut.Scope == ShortcutScope.View)
            {
                if (!Reached(modal, host.Node))
                    continue;
                if (distance < 0)
                    distance = int.MaxValue - 1;
            }
            else if (distance < 0)
                continue;
            if (distance >= bestDistance || !CanRun(shortcut.OnPress))
                continue;
            best = shortcut;
            bestDistance = distance;
        }
        if (best is null)
            return false;
        best.OnPress.Invoke();
        return true;
    }

    static bool Reached(Node? modal, Node? node) => modal is null || modal.IsAncestorOrSelfOf(node);

    static int Distance(Node? from, Node ancestor)
    {
        var steps = 0;
        for (var node = from; node is not null; node = node._parent, steps++)
        {
            if (node == ancestor)
                return steps;
        }
        return -1;
    }

    internal static bool CanRun(Callback callback) =>
        UserCode.Run(callback, static callback => callback.CanRun, false);

    ActionScopeState RootScope =>
        _rootScope ??= new ActionScopeState
        {
            View = this,
            Node = _root,
            Active = true,
        };

    ActionScopeState NewestScope()
    {
        for (var i = _scopes.Count - 1; i >= 0; i--)
        {
            var scope = _scopes[i];
            if (scope.Active && scope.Node is { IsMounted: true })
                return scope;
        }
        return RootScope;
    }

    internal ActionScopeState ScopeOf(Node? node)
    {
        for (var n = node; n is not null; n = n._parent)
        {
            if (n.Kind == NodeKind.ActionScope && n.Payload is ActionScopeState scope)
                return scope;
        }
        return RootScope;
    }

    internal void SetScopeActive(ActionScopeState scope, bool active)
    {
        if (scope.Active == active)
            return;
        scope.Active = active;
        if (active)
            _scopes.Add(scope);
        else if (_scopes.IndexOf(scope) is >= 0 and var index)
            _scopes.RemoveAt(index);
        _scopeActions.Changed();
    }

    internal void ScopeActionsChanged(ActionScopeState scope) => _scopeActions.Changed();

    /// <summary>Runs <paramref name="action"/> as its key or button would, as an action prompt does when clicked: the
    /// newest active scope's first registration of it whose command can run, else the enabled, shown box there that
    /// it presses.</summary>
    /// <returns>Whether anything ran.</returns>
    public bool RunAction(UiAction action)
    {
        using var entered = Context.Enter();
        VerifyAccess();
        return action.Name is not null && RunActions(default, action);
    }

    bool RunActions(Chord chord, UiAction only = default)
    {
        if (!Route(NewestScope(), TopmostModal(), chord, only, out var registered, out var box))
            return false;
        if (registered is not null)
            registered.OnRun.Invoke();
        else if (box is not null)
            Click(box);
        return true;
    }

    bool Route(
        ActionScopeState scope,
        Node? modal,
        Chord chord,
        UiAction only,
        out ActionHook? registered,
        out Node? box
    )
    {
        registered = null;
        box = null;
        var bindings = Context.Actions;
        for (var i = 0; i < scope.Actions.Count && Reached(modal, scope.Node); i++)
        {
            var action = scope.Actions[i];
            if (!Matches(action.Action) || !CanRun(action.OnRun))
                continue;
            registered = action;
            return true;
        }
        for (var i = 0; i < _actionBoxes.Count; )
        {
            if (
                _actionBoxes[i].Item is not { IsMounted: true } node
                || node.Interaction?.Props.Action is not { Name: not null } action
            )
            {
                _actionBoxes.RemoveAt(i);
                continue;
            }
            i++;
            if (
                (node._states & InputStates.Disabled) != 0
                || ScopeOf(node) != scope
                || !Matches(action)
                || !Reached(modal, node)
                || !Drawn(node)
            )
                continue;
            box = node;
            return true;
        }
        return false;

        bool Matches(UiAction action) =>
            only.Name is not null ? action == only : Bound(bindings[action], chord);
    }

    static bool Bound(ActionBinding binding, Chord chord) =>
        chord.Button is { } pressed
            ? binding.Button == pressed
            : binding.Key.Key != Key.None
                && binding.Key.Button is null
                && binding.Key.Key == chord.Key
                && binding.Key.Modifiers == chord.Modifiers;

    internal ReadOnlySpan<ActionInfo> ReadScopeActions()
    {
        Observation.Read(_scopeActions, 0);
        Observation.Read(Context.Actions, 0);
        ListScopeActions(ref _actionInfos);
        return _actionInfos.AsSpan();
    }

    // A box an action presses changes unobserved, and a reader earlier in the frame may have read it before it did.
    void CheckScopeActions()
    {
        if (_scopeActions.Observers.Count == 0)
        {
            _actionsChecked.Clear();
            return;
        }
        ListScopeActions(ref _actionsNow);
        if (_actionsNow.AsSpan().SequenceEqual(_actionsChecked.AsSpan()))
            return;
        (_actionsNow, _actionsChecked) = (_actionsChecked, _actionsNow);
        _scopeActions.Changed();
    }

    void ListScopeActions(ref ValueList<ActionInfo> infos)
    {
        infos.Clear();
        var scope = NewestScope();
        var modal = TopmostModal();
        if (!Reached(modal, scope.Node))
            return;
        var bindings = Context.Actions;
        for (var i = 0; i < scope.Actions.Count; i++)
        {
            var first = scope.Actions[i];
            if (first.Hidden || Listed(infos.AsSpan(), first.Action))
                continue;
            var shown = first;
            for (var j = i; j < scope.Actions.Count; j++)
            {
                var action = scope.Actions[j];
                if (action.Hidden || action.Action != first.Action || !CanRun(action.OnRun))
                    continue;
                shown = action;
                break;
            }
            var enabled =
                first.Action.Name is not null
                && Route(scope, modal, default, first.Action, out _, out _);
            infos.Add(new ActionInfo(shown.Action, shown.Label, bindings[shown.Action], enabled));
        }
    }

    static bool Listed(ReadOnlySpan<ActionInfo> infos, UiAction action)
    {
        foreach (ref readonly var info in infos)
        {
            if (info.Action == action)
                return true;
        }
        return false;
    }

    internal void SetCommandRefused(Node node, bool refused)
    {
        node.CommandRefusals = (byte)Math.Max(0, node.CommandRefusals + (refused ? 1 : -1));
        UpdateDisabled(node);
        InvalidateEnv(node, EnvReads.Disabled);
    }

    sealed class ScopeActionsSource : IObservable
    {
        ObserverSet _observers;

        public ref ObserverSet Observers => ref _observers;

        public void Changed() => _observers.Notify(this, 0);
    }
}
