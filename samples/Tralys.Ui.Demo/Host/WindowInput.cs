using System.Numerics;
using Tralys.Ui.Mcp;

namespace Tralys.Ui.Demo;

/// <summary>MCP input sent into a window's own input, so the host's shortcuts see it as they see the user's; a poll
/// at the head of the next frame takes it in.</summary>
sealed class WindowInput(SdlWindow window) : IMcpInput
{
    Vector2 _at;

    public int FramesToLand => 1;

    public void Move(Vector2 viewPixel)
    {
        _at = viewPixel;
        window.Inject(new InjectedInput(InputKind.PointerMove, viewPixel));
    }

    public void Press(MouseButton button, ModifierKeys modifiers) =>
        window.Inject(
            new InjectedInput(InputKind.PointerDown, _at, Button: button, Modifiers: modifiers)
        );

    public void Release(MouseButton button, ModifierKeys modifiers) =>
        window.Inject(
            new InjectedInput(InputKind.PointerUp, _at, Button: button, Modifiers: modifiers)
        );

    public void Wheel(Vector2 notches) =>
        window.Inject(new InjectedInput(InputKind.Wheel, _at, notches));

    public void Key(Key key, bool down, ModifierKeys modifiers) =>
        window.Inject(
            new InjectedInput(
                down ? InputKind.KeyDown : InputKind.KeyUp,
                Key: key,
                Modifiers: modifiers
            )
        );

    public void Text(string text) => window.Inject(new InjectedInput(InputKind.Text, Text: text));
}
