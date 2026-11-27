using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

/// <summary>A cell of local state, as <c>ui.State</c> returns it: setting a different value re-renders its owner and
/// every host that read it. The default handle is none, and so is one whose owner has unmounted: it reads default and
/// ignores writes.</summary>
[FramePath]
public readonly struct State<T> : IEquatable<State<T>>, IHandle
{
    [AllowNull]
    static readonly T None = default;

    readonly Held<StateCell<T>> _cell;

    internal State(StateCell<T> cell) => _cell = new Held<StateCell<T>>(cell);

    /// <summary>The value; reading it is tracked, and setting it writes only a different value.</summary>
    public T Value
    {
        get => _cell.Item is { } cell ? cell.Value : None;
        set => _cell.Item?.Set(value);
    }

    /// <summary>The value, untracked.</summary>
    public T Peek => _cell.Item is { } cell ? cell.Peek : None;

    /// <summary>A callback that sets the value.</summary>
    public Callback<T> Setter => Callback<T>.Of(this, static (state, value) => state.Value = value);

    /// <summary>Whether the handle is none: the default, or one whose owner has unmounted.</summary>
    public bool IsNone => _cell.Item is null;

    public bool Equals(State<T> other) => _cell.Equals(other._cell);

    public override bool Equals(object? obj) => obj is State<T> other && Equals(other);

    public override int GetHashCode() => _cell.GetHashCode();

    public static bool operator ==(State<T> left, State<T> right) => left.Equals(right);

    public static bool operator !=(State<T> left, State<T> right) => !left.Equals(right);
}

[FramePath]
internal sealed class StateCell<T> : Pooled, IObservable
{
    [AllowNull]
    T _value;
    HeldText _held;
    ObserverSet _observers;
    bool _byReference;
    internal ComponentHost? Owner;

    ref ObserverSet IObservable.Observers => ref _observers;

    public T Value
    {
        get
        {
            Observation.Read(this, 0);
            return _value;
        }
    }

    public T Peek => _value;

    public void Set(T value)
    {
        if (
            _byReference
                ? ReferenceEquals(
                    Unsafe.As<T, object?>(ref _value),
                    Unsafe.As<T, object?>(ref value)
                )
                : EqualityComparer<T>.Default.Equals(_value, value)
        )
            return;
        _value = _held.Hold(value);
        Owner?.Invalidate();
        _observers.Notify(this, 0);
    }

    internal void Init(ComponentHost? owner, T value, bool byReference)
    {
        Owner = owner;
        _value = _held.Hold(value);
        _byReference = byReference;
    }

    internal void Release()
    {
        _observers.Clear();
        Owner = null;
        _value = default;
        Pool<StateCell<T>>.Return(this);
    }
}

public static class StateExtensions
{
    /// <summary>A callback that flips the value.</summary>
    [FramePath]
    public static Callback Toggle(this State<bool> state) =>
        Callback.Of(state, static s => s.Value = !s.Value);
}

/// <summary>A remembered value a recycled row keeps, reset instead of rebuilt.</summary>
public interface IResettable
{
    [FramePath]
    [UserCode]
    void Reset();
}

[FramePath]
public delegate void EffectFn<in TState, in TDep>(TState state, TDep dep, EffectContext cx);

/// <summary>What an effect may read after layout.</summary>
[FramePath]
public readonly ref struct EffectContext
{
    internal EffectContext(UiView view) => View = view;

    public UiView View { get; }

    /// <summary>Where <paramref name="node"/>'s node is in view space, as just laid out.</summary>
    public Rect BoundsOf(NodeRef node) => node.Node?.ViewBounds ?? default;
}

/// <summary>A handle on the node a primitive was given as its <c>nodeRef</c>, as <c>ui.Ref</c> returns it. The default
/// handle is none, and so is one whose owner has unmounted: it finds no node and reads empty bounds.</summary>
[FramePath]
public readonly struct NodeRef : IEquatable<NodeRef>, IHandle
{
    readonly Held<NodeRefCell> _cell;

    internal NodeRef(NodeRefCell cell) => _cell = new Held<NodeRefCell>(cell);

    internal NodeRefCell? Cell => _cell.Item;

    public Node? Node => Cell?.Node;

    /// <summary>The node's bounds in view space, as of the last layout. Tracked; a change renders in the next update.</summary>
    public Rect Bounds => Cell?.Bounds ?? default;

    /// <summary>The node's size, as of the last layout; a collapsed node keeps its last size. Tracked.</summary>
    public Size Size => Cell?.Bounds.Size ?? default;

    /// <summary>Whether the handle is none: the default, or one whose owner has unmounted.</summary>
    public bool IsNone => Cell is null;

    /// <summary>Focuses the node from code.</summary>
    /// <returns>False, leaving focus alone, when it can't take focus.</returns>
    public bool Focus(bool visible = false) =>
        Node is { View: { } view } node && view.Focus(node, FocusCause.Code, visible);

    /// <summary>Scrolls every scroll container around the node, innermost first, as little as
    /// <paramref name="align"/> allows to show it, at the next layout.</summary>
    public void ScrollIntoView(ScrollAlign align = default)
    {
        if (Node is { View: { } view } node)
            view.RequestReveal(node, align, animate: false);
    }

    public bool Equals(NodeRef other) => _cell.Equals(other._cell);

    public override bool Equals(object? obj) => obj is NodeRef other && Equals(other);

    public override int GetHashCode() => _cell.GetHashCode();

    public static bool operator ==(NodeRef left, NodeRef right) => left.Equals(right);

    public static bool operator !=(NodeRef left, NodeRef right) => !left.Equals(right);
}

[FramePath]
internal sealed class NodeRefCell : Pooled, IObservable
{
    ObserverSet _observers;
    internal Node? _node;
    internal Rect _bounds;
    internal UiView? _view;

    ref ObserverSet IObservable.Observers => ref _observers;

    public Node? Node => _node;

    public Rect Bounds
    {
        get
        {
            Observation.Read(this, 0);
            return _bounds;
        }
    }

    internal NodeRef Handle => new(this);

    internal void Bind(Node? node)
    {
        if (_node == node)
            return;
        if (_node is not null && _node.Ref == this)
            _node.Ref = null;
        _node = node;
        if (node is not null)
        {
            node.Ref = this;
            _view = node.View;
        }
    }

    internal void LaidOut(Rect bounds)
    {
        if (_bounds == bounds)
            return;
        _bounds = bounds;
        _view?.QueueLayoutNotice(this);
    }

    internal void NotifyLaidOut() => _observers.Notify(this, 0);

    internal void Release()
    {
        Bind(null);
        _observers.Clear();
        _bounds = default;
        _view = null;
        Pool<NodeRefCell>.Return(this);
    }
}

[FramePath]
internal abstract class Hook : Pooled
{
    public string File = "";
    public int Line;
    public UiKey Key;
    public int Occurrence;

    public abstract void Discard();

    public virtual bool SurvivesRecycle => false;

    public virtual void Recycled() { }
}

[FramePath]
internal sealed class StateHook<T> : Hook
{
    public StateCell<T>? Cell;

    public override void Discard()
    {
        Cell?.Release();
        Cell = null;
        Pool<StateHook<T>>.Return(this);
    }
}

[FramePath]
internal sealed class RememberHook : Hook
{
    public object? Value;

    public override bool SurvivesRecycle => Value is IResettable;

    public override void Recycled() => Kept.Reset(Value);

    public override void Discard()
    {
        var value = Value;
        Value = null;
        Pool<RememberHook>.Return(this);
        Kept.Dispose(value);
    }
}

[FramePath]
internal sealed class RememberHook<TDep> : Hook
{
    public TDep? Dep;
    public HeldText Held;
    public object? Value;

    public override bool SurvivesRecycle => Value is IResettable;

    public override void Recycled() => Kept.Reset(Value);

    public override void Discard()
    {
        var value = Value;
        Value = null;
        Dep = default;
        Pool<RememberHook<TDep>>.Return(this);
        Kept.Dispose(value);
    }
}

/// <summary>What a remembered value's owner calls on it, through the user-code seam.</summary>
[FramePath]
internal static class Kept
{
    public static void Reset(object? value)
    {
        if (value is IResettable resettable)
            UserCode.Run(resettable, static r => r.Reset());
    }

    public static void Dispose(object? value)
    {
        if (value is IDisposable disposable)
            UserCode.Run(disposable, static d => d.Dispose());
    }
}

[FramePath]
internal sealed class RefHook : Hook
{
    public NodeRefCell? Ref;

    public override void Discard()
    {
        Ref?.Release();
        Ref = null;
        Pool<RefHook>.Return(this);
    }
}

[FramePath]
internal abstract class EffectHook : Hook
{
    public bool Pending;
    public bool Faulted;
    public ComponentHost? Host;

    public abstract void Run(UiView view);
}

[FramePath]
internal sealed class EffectHook<TState, TDep> : EffectHook
{
    public TState? State;
    public TDep? Dep;
    public HeldText Held;
    public EffectFn<TState, TDep>? Fn;
    bool _live;

    [MemberNotNullWhen(true, nameof(State), nameof(Dep), nameof(Fn))]
    bool Live => _live;

    public void Bind(ComponentHost? host, TState state, TDep dep, EffectFn<TState, TDep> fn)
    {
        _live = true;
        Host = host;
        State = state;
        Dep = Held.Hold(dep);
        Fn = fn;
    }

    [FramePath]
    public override void Run(UiView view)
    {
        Pending = false;
        Faulted = false;
        if (!Live || Host is not { IsMounted: true } || Fn is not { } fn)
            return;
        try
        {
            UserCode.CountRetried();
            fn(State, Dep, new EffectContext(view));
        }
        catch (Exception fault) when (UserCode.Claim(fault))
        {
            Faulted = true;
        }
    }

    public override void Discard()
    {
        _live = false;
        Pending = false;
        Faulted = false;
        Host = null;
        State = default;
        Dep = default;
        Fn = null;
        Pool<EffectHook<TState, TDep>>.Return(this);
    }
}

[FramePath]
internal sealed class HookList
{
    public SharedList<Hook> Items;

    public void DiscardFrom(int index)
    {
        var held = default(HeldFault);
        for (var i = Items.Count - 1; i >= index; i--)
        {
            try
            {
                Items[i].Discard();
            }
            catch (Exception fault)
            {
                held.Hold(fault);
            }
        }
        Items.Truncate(index);
        Items.TrimExcess();
        held.Rethrow();
    }

    public void Release()
    {
        DiscardFrom(0);
        Items.Release();
    }
}
