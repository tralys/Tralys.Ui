using System.Threading.Tasks.Sources;
using Tralys.Ui.Components;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

internal static class MenuButtons
{
    public static readonly Slot Rows = Slot.Of(static ui =>
    {
        ui.MenuItem(text: "Rename", id: "rename");
        ui.MenuItem(text: "Delete", id: "delete");
    });

    public static Transform Chevron(Node root) => Nodes.Glyph(root).Visual.Transform;
}

internal static class ButtonLooks
{
    public static bool IsDisabled(Node root) => (root.States & InputStates.Disabled) != 0;

    public static bool HasRing(Node root, Theme? theme = null)
    {
        var ring = (Paint)(theme ?? Themes.Dark).Color(ColorToken.BorderFocus);
        return root.Any(n => n.Kind == NodeKind.Box && n.Visual.BorderPaint == ring);
    }

    public static int Images(Node root) => root.All(static n => n.Kind == NodeKind.Image).Count;

    public static Paint TextColor(Node root) => Nodes.Find(root, NodeKind.Text).Inherit.Color;

    public static Node Glyph(Node root) =>
        root.All(n =>
                n != root
                && n.Kind == NodeKind.Box
                && !n.Layout.Width.IsAuto
                && Kids.Of(n).Any(static c => c.Kind == NodeKind.Text)
            )
            .FirstOrDefault()
        ?? throw new InvalidOperationException("No glyph.");
}

internal sealed class PendingHandler : IValueTaskSource
{
    ManualResetValueTaskSourceCore<bool> _core;

    public int Runs { get; private set; }

    public ValueTask Run()
    {
        _core.Reset();
        Runs++;
        return new ValueTask(this, _core.Version);
    }

    public void Finish() => _core.SetResult(true);

    public void GetResult(short token) => _core.GetResult(token);

    public ValueTaskSourceStatus GetStatus(short token) => _core.GetStatus(token);

    public void OnCompleted(
        Action<object?> continuation,
        object? state,
        short token,
        ValueTaskSourceOnCompletedFlags flags
    ) => _core.OnCompleted(continuation, state, token, flags);
}
