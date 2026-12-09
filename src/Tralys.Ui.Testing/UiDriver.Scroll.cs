using System.Numerics;

namespace Tralys.Ui.Testing;

public sealed partial class UiDriver
{
    /// <summary>Turns the wheel by <paramref name="notches"/> over <paramref name="over"/>'s
    /// <see cref="CentreOf(Node)"/>, whatever is there: positive Y away from the user, positive X to the right.</summary>
    /// <returns>Whether the UI took the turn, so the host would keep it from the scene behind.</returns>
    public bool Wheel(Node over, Vector2 notches, bool settle = true)
    {
        var taken = View.Wheel(Pixels(CentreOf(over)), notches, default);
        if (settle)
            Settle();
        return taken;
    }
}
