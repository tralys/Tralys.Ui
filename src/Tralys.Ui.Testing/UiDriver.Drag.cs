using System.Numerics;

namespace Tralys.Ui.Testing;

public sealed partial class UiDriver
{
    /// <summary>Presses at <paramref name="from"/>'s <see cref="CentreOf(Node)"/>, moves by <paramref name="by"/> in 4
    /// equal steps, then releases.</summary>
    /// <exception cref="InvalidOperationException">The press would land on a node unrelated to the target.</exception>
    public void Drag(
        Node from,
        Vector2 by,
        PointerKind kind = PointerKind.Mouse,
        bool settle = true
    ) => Drag(Aim(from), by, kind, settle);

    /// <summary>Presses at <paramref name="from"/>, in layout units, whatever is there, moves by <paramref name="by"/>
    /// in 4 equal steps, then releases. It allocates nothing, so a frame measured with
    /// <see cref="WorstFrameBytes(Action{UiDriver})"/> can drag.</summary>
    public void Drag(
        Vector2 from,
        Vector2 by,
        PointerKind kind = PointerKind.Mouse,
        bool settle = true
    )
    {
        var pointer = Contact(kind);
        if (kind != PointerKind.Touch)
            View.PointerMove(pointer, Pixels(from), MouseButtons.None, false, default, _time);
        View.PointerDown(pointer, Pixels(from), MouseButton.Left, default, _time);
        for (var step = 1; step <= 4; step++)
            View.PointerMove(
                pointer,
                Pixels(from + by * (step / 4f)),
                MouseButtons.Left,
                true,
                default,
                _time
            );
        View.PointerUp(pointer, Pixels(from + by), MouseButton.Left, default, _time);
        if (settle)
            Settle();
    }
}
