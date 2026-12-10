using System.Numerics;

namespace Tralys.Ui.Mcp;

/// <summary>Where the UI tools send one view's input: straight to the view, or into the host's own input, so whatever
/// else reads it, such as a game's hotkeys, sees it as it sees a player's. Positions are in the view's pixels.</summary>
[Trusted]
public interface IMcpInput
{
    /// <summary>How many of the host's drains pass before input sent now has reached the view and the view has updated
    /// with it.</summary>
    int FramesToLand { get; }

    void Move(Vector2 viewPixel);

    void Press(MouseButton button, ModifierKeys modifiers);

    void Release(MouseButton button, ModifierKeys modifiers);

    /// <summary>Turns the wheel <paramref name="notches"/>, positive Y away from the user.</summary>
    void Wheel(Vector2 notches);

    void Key(Key key, bool down, ModifierKeys modifiers);

    void Text(string text);
}

/// <summary>Input made as calls on the view itself, which takes it in at once; it lands with the next update.</summary>
public sealed class DirectInput(UiView view) : IMcpInput
{
    Vector2 _at;
    MouseButtons _held;

    public int FramesToLand => 1;

    public void Move(Vector2 viewPixel)
    {
        _at = viewPixel;
        view.PointerMove(
            Pointer.Mouse,
            viewPixel,
            _held,
            _held != MouseButtons.None,
            default,
            view.Context.Now
        );
    }

    public void Press(MouseButton button, ModifierKeys modifiers)
    {
        _held |= (MouseButtons)(1 << (int)button);
        view.PointerDown(Pointer.Mouse, _at, button, modifiers, view.Context.Now);
    }

    public void Release(MouseButton button, ModifierKeys modifiers)
    {
        _held &= ~(MouseButtons)(1 << (int)button);
        view.PointerUp(Pointer.Mouse, _at, button, modifiers, view.Context.Now);
    }

    public void Wheel(Vector2 notches) => view.Wheel(_at, notches, default);

    public void Key(Key key, bool down, ModifierKeys modifiers)
    {
        if (down)
            view.KeyDown(key, modifiers, false);
        else
            view.KeyUp(key, modifiers);
    }

    public void Text(string text) => view.TextInput(text);
}
