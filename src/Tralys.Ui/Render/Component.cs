using System.Diagnostics.CodeAnalysis;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

/// <summary>A component: a function of its props and what it reads, run again when either changes. The core makes one
/// instance per type, so a component holds no fields; its state lives in hooks.</summary>
public abstract class Component<TProps>
    where TProps : struct, IEquatable<TProps>
{
    [FramePath]
    [UserCode]
    protected abstract void Render(Ui ui, in TProps p);

    [FramePath]
    internal void RenderBridge(Ui ui, in TProps p) => Render(ui, in p);
}

/// <summary>Marks a component whose render places its caller's children with <see cref="Ui.Children"/>.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class ChildrenAttribute : Attribute;

/// <summary>A mounted component, for callbacks that need its latest props or its context: the pooled host it ran on
/// and the generation it was taken at. Once the component unmounts, or its row is recycled, the handle is stale: it
/// reads as unmounted with default props and finds every context key's fallback, and a callback or handler made from
/// it does nothing.</summary>
[FramePath]
public readonly struct Host<TProps> : IEquatable<Host<TProps>>, IHandle
    where TProps : struct, IEquatable<TProps>
{
    static readonly TProps Unmounted = default;

    readonly Held<ComponentHost<TProps>> _host;

    internal Host(ComponentHost<TProps> host) => _host = new(host);

    /// <summary>The props as of the latest render; default once the handle is stale.</summary>
    public ref readonly TProps Props =>
        ref _host.Item is { } host ? ref host.PropsRef : ref Unmounted;

    public bool IsMounted => _host.Item is { IsMounted: true };

    internal UiView? View => _host.Item is { IsMounted: true } host ? host.View : null;

    internal Node? Node => _host.Item is { IsMounted: true } host ? host.Node : null;

    /// <summary>The value of the nearest provider of <paramref name="key"/> above the component, as it is now; the
    /// read is not tracked.</summary>
    public T Use<T>(ContextKey<T> key)
        where T : IEquatable<T>? =>
        _host.Item is { IsMounted: true } host
            ? ContextLookup.Find(host.Node, host, key, out _)
            : key.Fallback;

    public bool Equals(Host<TProps> other) => _host.Equals(other._host);

    public override bool Equals(object? obj) => obj is Host<TProps> other && Equals(other);

    public override int GetHashCode() => _host.GetHashCode();

    public static bool operator ==(Host<TProps> left, Host<TProps> right) => left.Equals(right);

    public static bool operator !=(Host<TProps> left, Host<TProps> right) => !left.Equals(right);
}

static class Singleton<T>
    where T : new()
{
    public static readonly T Instance = new();
}

[FramePath]
internal abstract partial class ComponentHost : Pooled, IChangeObserver
{
    internal Dependencies _dependencies;
    internal Node? Node;
    internal Node? Root;
    internal ComponentHost? Caller;
    internal Placement Placement;
    internal Node? Outlet;
    internal Node? PreviousOutlet;
    internal bool Dirty;
    internal bool Faulted;
    internal bool RootAssigned;
    bool _mounted;
    internal bool PassesPlacement;
    internal long MountId;
    internal int RenderStamp;
    internal int Renders;
    internal EnvReads EnvReads;
    internal InputStates StateReads;
    internal SharedList<ProvidedEntry> Provided;
    internal SharedList<object> UsedKeys;
    internal SharedList<Held<Hook>> PendingHooks;
    internal PresenceHook? Presence;
    internal int RenderCount;
    internal long WakeAt = long.MaxValue;
    internal int ClockSlot = -1;
    internal UiView? View;

    static long s_mounts;

    public ref Dependencies Dependencies => ref _dependencies;

    [MemberNotNullWhen(true, nameof(Node), nameof(View))]
    internal bool IsMounted => _mounted;

    internal override bool HandleLive => _mounted;

    internal abstract Type ComponentType { get; }

    internal abstract int TypeId { get; }

    internal abstract void Invoke(Ui ui);

    public void OnChanged(object source, int property) => Invalidate();

    internal void Invalidate()
    {
        if (Dirty || !IsMounted)
            return;
        Dirty = true;
        View.HostDirtied(this);
    }

    internal void Mounted(UiView view, Node node, ComponentHost? caller)
    {
        View = view;
        Node = node;
        Caller = caller;
        _mounted = true;
        MountId = Interlocked.Increment(ref s_mounts);
        UiView.ComponentMounted(node, ComponentType);
        if (!ReferenceEquals(_dependencies.Dispatcher, view.Context.Dispatcher))
            _dependencies = new Dependencies(view.Context.Dispatcher);
    }

    internal virtual void Unmounted()
    {
        _mounted = false;
        Expire();
        Dirty = false;
        _dependencies.Clear();
        View?.Context.Unwatch(this);
        WakeAt = long.MaxValue;
        for (var i = 0; i < Provided.Count; i++)
            Provided[i].Withdraw();
        Provided.Clear();
        UsedKeys.Clear();
        PendingHooks.Release();
        Root = null;
        Caller = null;
        Outlet = PreviousOutlet = null;
        Placement = default;
        Faulted = false;
        RootAssigned = false;
        EnvReads = EnvReads.None;
        StateReads = InputStates.None;
        Renders = 0;
        RenderCount = 0;
    }

    internal virtual void Release()
    {
        Node = null;
        View = null;
        Provided.Release();
        UsedKeys.Release();
        ReleaseKept();
    }
}

[FramePath]
internal sealed partial class ComponentHost<TProps> : ComponentHost, IPropsHost<TProps>
    where TProps : struct, IEquatable<TProps>
{
    internal TProps Value;
    internal Component<TProps> Component;
    internal int Id;

    ComponentHost(Component<TProps> component, int id)
    {
        Component = component;
        Id = id;
    }

    internal static ComponentHost<TProps> Rent<TComponent>()
        where TComponent : Component<TProps>, new()
    {
        var component = Singleton<TComponent>.Instance;
        var id = ComponentType<TComponent>.Id;
        if (Pool<ComponentHost<TProps>>.TryRent() is not { } host)
            return new ComponentHost<TProps>(component, id);
        host.Component = component;
        host.Id = id;
        return host;
    }

    public TProps Props => Value;

    internal ref TProps PropsRef => ref Value;

    internal override Type ComponentType => Component.GetType();

    internal override int TypeId => Id;

    internal Host<TProps> Self => new(this);

    internal override void Invoke(Ui ui) => Component.RenderBridge(ui, in Value);

    internal override void Release()
    {
        base.Release();
        Value = default;
        Pool<ComponentHost<TProps>>.Return(this);
    }
}

internal static class ComponentTypes
{
    static int s_next;

    public static int Next() => Interlocked.Increment(ref s_next);
}

internal static class ComponentType<TComponent>
{
    public static readonly int Id = ComponentTypes.Next();
}

[Flags]
internal enum EnvReads : ushort
{
    None = 0,
    Theme = 1,
    Density = 2,
    Disabled = 4,
    Held = 8,
    Insets = 16,
    Exiting = 32,
    Device = 64,
    SizeClass = 128,
    Shown = 256,
    FocusedWithin = 512,
    ViewSize = 1024,
    ReducedMotion = 2048,
}
