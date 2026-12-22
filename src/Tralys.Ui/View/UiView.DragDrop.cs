using System.Numerics;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui;

// Drag data that moves a row among its list's own, so a disabled row still marks a place for it.
internal interface IRowDrag;

public sealed partial class UiView
{
    const DragEffect AnyEffect = DragEffect.Copy | DragEffect.Move | DragEffect.Link;

    readonly DragDropSession _dragDrop = new();
    Held<Node> _dropRaised;

    /// <summary>Ends a running drag-and-drop without a drop: its target hears it leave, and its source's
    /// <c>onDragEnd</c> gets <see cref="DragEffect.None"/>.</summary>
    public void CancelDrag()
    {
        using var entered = Context.Enter();
        VerifyAccess();
        CancelDragDrop();
    }

    internal bool DragDropActive => _dragDrop.Active;

    internal Vector2 DragDropPosition => _dragDrop.Position;

    internal bool ReadDragPreview(out Slot preview, out Vector2 at)
    {
        var session = _dragDrop;
        Observation.Read(session, 0);
        preview = session.Preview;
        at = session.Position;
        return session.Active && !preview.IsEmpty;
    }

    bool DragDropDrives(PointerState state) =>
        _dragDrop.Active && _dragDrop.Pointer == state.Pointer;

    void BeginDragDrop(
        PointerState state,
        Node source,
        object data,
        DragEffect effects,
        Slot preview,
        Callback<DragEffect> onDragEnd,
        MouseButton button
    )
    {
        var session = _dragDrop;
        session.Active = true;
        session.Button = button;
        session.Pointer = state.Pointer;
        session.Source = new Held<Node>(source);
        session.OnDragEnd = onDragEnd;
        session.Data = data;
        session.Allowed = effects == DragEffect.None ? AnyEffect : effects;
        session.Preview = preview;
        session.Target = default;
        session.Effect = DragEffect.None;
        session.Position = state.Position;
        session.Modifiers = state.Modifiers;
        session.Changed();
    }

    void DragDropMove(PointerState state)
    {
        var session = _dragDrop;
        if (!session.Active)
            return;
        if (session.Position != state.Position && !session.Preview.IsEmpty)
            session.Changed();
        session.Position = state.Position;
        session.Modifiers = state.Modifiers;
        var target = DropTargetAt(state.Position);
        if (!session.Target.Holds(target))
        {
            if (LeaveDropTarget())
                return;
            session.Target = new Held<Node>(target);
        }
        if (target is null)
            return;
        session.TargetBounds = target.ViewBounds;
        var e = DropEventAt(target, session.Allowed);
        target.Interaction?.Props.OnDragOver.Invoke(ref e);
        if (!session.Active || !session.Target.Is(target))
            return;
        session.Effect = e.Effect;
        Light(target, e.Effect != DragEffect.None);
    }

    void DragDropFollow(PointerState state)
    {
        var session = _dragDrop;
        if (!DragDropDrives(state))
            return;
        var target = DropTargetAt(session.Position);
        if (
            !session.Target.Holds(target)
            || (target is not null && target.ViewBounds != session.TargetBounds)
        )
            DragDropMove(state);
    }

    Node? DropTargetAt(Vector2 point)
    {
        for (var node = HitAt(point); node is not null; node = node._parent)
        {
            if (
                node.Interaction?.Props.OnDrop.IsEmpty == false
                && (
                    (node._states & InputStates.Disabled) == 0
                    || (
                        node.RowFocusable
                        && _dragDrop.Data is IRowDrag
                        && ListOf(node) is { } list
                        && (list._states & InputStates.Disabled) == 0
                    )
                )
            )
                return node;
            if (KeepsPointer(node))
                break;
        }
        return null;
    }

    void DragDropDrop()
    {
        var session = _dragDrop;
        if (!session.Active)
            return;
        if (session.Target.Item is not { } target || session.Effect == DragEffect.None)
        {
            if (LeaveDropTarget())
                return;
            EndDragDrop(DragEffect.None);
            return;
        }
        session.Target = default;
        Light(target, false);
        var e = DropEventAt(target, session.Effect);
        target.Interaction?.Props.OnDrop.Invoke(ref e);
        if (session.Active)
            EndDragDrop(e.Effect);
    }

    DropEvent DropEventAt(Node target, DragEffect effect)
    {
        var session = _dragDrop;
        return new DropEvent(
            session.Data,
            session.Allowed,
            effect,
            LocalPosition(target, session.Position),
            session.Modifiers
        )
        {
            Button = session.Button,
        };
    }

    void CancelDragDrop()
    {
        if (!_dragDrop.Active || LeaveDropTarget())
            return;
        EndDragDrop(DragEffect.None);
    }

    // Lets go of the target before telling it, so a handler that cancels the drag isn't told again.
    bool LeaveDropTarget()
    {
        var session = _dragDrop;
        if (session.Target.IsEmpty)
            return false;
        var target = session.Target.Item;
        session.Target = default;
        session.Effect = DragEffect.None;
        if (target is not null)
        {
            Light(target, false);
            if (target.IsMounted)
                target.Interaction?.Props.OnDragLeave.Invoke();
        }
        return !session.Active;
    }

    void EndDragDrop(DragEffect effect)
    {
        var session = _dragDrop;
        var onDragEnd = session.Source.Item is { IsMounted: true, Interaction: { } interaction }
            ? interaction.Props.OnDragEnd
            : session.OnDragEnd;
        session.Active = false;
        session.Source = default;
        session.Data = null;
        session.Preview = default;
        session.OnDragEnd = default;
        session.Target = default;
        session.Changed();
        onDragEnd.Invoke(effect);
    }

    void Light(Node target, bool on)
    {
        target.SetStates(
            on ? target._states | InputStates.DropTarget : target._states & ~InputStates.DropTarget
        );
        var raised = on ? target.LayoutParent : null;
        if (_dropRaised.Holds(raised))
            return;
        _dropRaised = new Held<Node>(raised);
        MarkComposite();
    }

    int ZOf(Node node) => _dropRaised.Is(node) ? int.MaxValue : node.Place.ZIndex;

    void DepartedDragDrop(Node node)
    {
        var session = _dragDrop;
        if (session.Active && session.Target.Item is { } target && node.IsAncestorOrSelfOf(target))
        {
            session.Target = default;
            session.Effect = DragEffect.None;
            Light(target, false);
            if (target.Interaction?.Props.OnDragLeave.IsEmpty == false)
                _notices.Add(new Notice(NoticeKind.DragLeft, new Held<Node>(target), default));
        }
        if (_dropRaised.Item is { } raised && node.IsAncestorOrSelfOf(raised))
        {
            _dropRaised = default;
            MarkComposite();
        }
    }

    sealed class DragDropSession : IObservable
    {
        ObserverSet _observers;

        public ref ObserverSet Observers => ref _observers;

        public void Changed() => _observers.Notify(this, 0);

        public bool Active;
        public Pointer Pointer;
        public Held<Node> Source;
        public Callback<DragEffect> OnDragEnd;
        public object? Data;
        public DragEffect Allowed;
        public Slot Preview;
        public Held<Node> Target;
        public Rect TargetBounds;
        public DragEffect Effect;
        public Vector2 Position;
        public ModifierKeys Modifiers;
        public MouseButton Button;
    }
}

internal readonly record struct DragPreviewProps;

internal sealed class DragPreview : Component<DragPreviewProps>
{
    protected override void Render(Ui ui, in DragPreviewProps p)
    {
        if (!ui.Builder.View.ReadDragPreview(out var preview, out var at))
            return;
        var insets = ui.SafeInsets;
        using (ui.Layer(hit: LayerHit.PassThrough, tier: LayerTier.Tooltip))
        {
            using (
                ui.Box(
                    position: Position.Absolute,
                    left: at.X - insets.Left,
                    top: at.Y - insets.Top,
                    width: 0,
                    height: 0,
                    justify: Justify.Center,
                    align: Align.Center
                )
            )
            {
                using (ui.Box(shrink: 0))
                    preview.Render(ui);
            }
        }
    }
}
