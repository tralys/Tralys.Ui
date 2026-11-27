using System.Numerics;

namespace Tralys.Ui.Components;

/// <summary>An item a list's row was dragged to move: from <see cref="From"/> to <see cref="To"/>, the index it takes
/// once its own place is vacated.</summary>
public readonly record struct ListReorder(UiKey Value, int From, int To);

/// <summary>Where a list shows the insert line, in its own box's space; <see cref="Shown"/> false while it shows
/// none.</summary>
internal readonly record struct ReorderLine(
    bool Shown,
    float X,
    float Y,
    float Length,
    bool Upright = false
)
{
    internal const float Thickness = 1.5f;
}

internal readonly record struct ReorderLineLook(ReorderLine Line, Color Color)
{
    public static readonly CanvasDraw<ReorderLineLook> Draw = static (dc, s, _) =>
        dc.DrawLine(
            new Vector2(s.Line.X, s.Line.Y),
            s.Line.Upright
                ? new Vector2(s.Line.X, s.Line.Y + s.Line.Length)
                : new Vector2(s.Line.X + s.Line.Length, s.Line.Y),
            ReorderLine.Thickness,
            s.Color
        );
}

/// <summary>A list whose rows drag to new places: the rows are the drag's sources and targets, their list the drag's
/// data, so only its own rows land on it.</summary>
/// <summary>A list whose rows drag to new places, as its rows reach it.</summary>
internal interface IRowReorder
{
    [FramePath]
    Callback Leave { get; }

    [FramePath]
    Callback<DragEffect> End { get; }

    [FramePath]
    void Dragged(RowSpot spot, ref DragEvent e);

    [FramePath]
    void Over(RowSpot spot, ref DropEvent e);

    [FramePath]
    void Dropped(RowSpot spot, ref DropEvent e);
}

internal struct ReorderValues
{
    public NodeRef Frame;
    public State<ReorderLine> Line;
    public bool Sideways;
    public UiKey Carried;
    public bool Carrying;
}

internal struct Reordered<TData>
    where TData : struct
{
    public ReorderValues Reorder;
    public TData Own;
}

[FramePath]
internal abstract class RowReorder<TData> : UiModel<Reordered<TData>>, IRowReorder
    where TData : struct
{
    public Callback Leave => Callback.Of(this, static r => r.Hide());

    public Callback<DragEffect> End => Callback<DragEffect>.Of(this, static (r, _) => r.Ended());

    internal ref ReorderValues Reorder => ref Data.Reorder;

    internal ref TData Own => ref Data.Own;

    internal abstract bool CanMove(in ListReorder move);

    internal abstract int IndexOf(UiKey key);

    /// <summary>Reports the move and the moved item as the selection.</summary>
    internal abstract void Moved(in ListReorder move);

    public void Dragged(RowSpot spot, ref DragEvent e)
    {
        if (e.Phase != DragPhase.Start)
            return;
        if (
            (e.Pointer.Kind != PointerKind.Mouse && !e.IsHeld)
            || !CanMove(new ListReorder(spot.Key, spot.Index, spot.Index))
        )
        {
            e.PreventDefault();
            return;
        }
        Reorder.Carried = spot.Key;
        Reorder.Carrying = true;
    }

    public void Over(RowSpot spot, ref DropEvent e)
    {
        if (
            !Carries(e.Data)
            || spot.Root.Node is not { } row
            || Reorder.Frame.Node is not { } frame
            || Reorder.Line.IsNone
        )
        {
            e.Effect = DragEffect.None;
            Hide();
            return;
        }
        e.Effect = DragEffect.Move;
        var box = frame.ViewBounds;
        var at = row.ViewBounds;
        if (Reorder.Sideways)
        {
            var x = After(row, e.Position) ? at.Right : at.X;
            Reorder.Line.Value = new ReorderLine(
                true,
                Math.Clamp(x - box.X, 0f, box.Width),
                at.Y - box.Y,
                at.Height,
                Upright: true
            );
            return;
        }
        var y = After(row, e.Position) ? at.Bottom : at.Y;
        Reorder.Line.Value = new ReorderLine(
            true,
            at.X - box.X,
            Math.Clamp(y - box.Y, 0f, box.Height),
            at.Width
        );
    }

    public void Dropped(RowSpot spot, ref DropEvent e)
    {
        Hide();
        var from = Carries(e.Data) ? IndexOf(Reorder.Carried) : -1;
        if (from < 0 || spot.Root.Node is not { } row)
        {
            e.Effect = DragEffect.None;
            return;
        }
        var to = After(row, e.Position) ? spot.Index + 1 : spot.Index;
        if (from < to)
            to--;
        var move = new ListReorder(Reorder.Carried, from, to);
        if (to == from || !CanMove(move))
        {
            e.Effect = DragEffect.None;
            return;
        }
        Moved(move);
    }

    void Ended()
    {
        Reorder.Carrying = false;
        Reorder.Carried = default;
        Hide();
    }

    void Hide()
    {
        Reorder.Line.Value = default;
    }

    bool Carries(object? data) => Reorder.Carrying && ReferenceEquals(data, this);

    bool After(Node row, Vector2 position) =>
        Reorder.Sideways ? position.X > row.Bounds.Width / 2f : position.Y > row.Bounds.Height / 2f;
}

/// <summary>A row of an <see cref="IRowReorder"/>: its item's key and index, and the handlers its root drags and takes
/// drops with.</summary>
[FramePath]
internal sealed class RowSpot : UiModel<RowSpot.Values>
{
    internal Handler<DragEvent> Drag =>
        Handler<DragEvent>.Of(this, static (s, ref e) => s.List?.Dragged(s, ref e));

    internal Handler<DropEvent> Over =>
        Handler<DropEvent>.Of(this, static (s, ref e) => s.List?.Over(s, ref e));

    internal Handler<DropEvent> Drop =>
        Handler<DropEvent>.Of(this, static (s, ref e) => s.List?.Dropped(s, ref e));

    internal IRowReorder? List => Data.List;

    internal UiKey Key => Data.Key;

    internal int Index => Data.Index;

    internal NodeRef Root
    {
        get => Data.Root;
        set => Data.Root = value;
    }

    internal void Bind(IRowReorder list, UiKey key, int index)
    {
        ref var d = ref Data;
        d.List = list;
        d.Key = key;
        d.Index = index;
    }

    internal struct Values
    {
        public IRowReorder? List;
        public UiKey Key;
        public int Index;
        public NodeRef Root;
    }
}
