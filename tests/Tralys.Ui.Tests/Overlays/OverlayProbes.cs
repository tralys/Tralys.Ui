using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

internal static class OverlayProbes
{
    /// <summary>The text of the one tooltip shown: null while none is, "several" while more than one layer is
    /// open, and empty for a layer with no text.</summary>
    public static string? ShownTip(UiDriver driver)
    {
        var layers = driver.View.Layers;
        if (layers.Length != 1)
            return layers.Length == 0 ? null : "several";
        return layers[0].All(static n => n.Kind == NodeKind.Text) is [var text, ..]
            ? text.Text.ToString()
            : "";
    }

    public static Node BoxOf<TComponent>(this UiDriver driver) => BoxOf(driver.Get<TComponent>());

    public static Node BoxOf(Node component) => Nodes.Find(component, NodeKind.Box);
}

internal sealed class Reports
{
    public readonly List<bool> Opens = [];
    public int Submits;
    public int Keys;

    public Callback<bool> OnOpenChange =>
        Callback<bool>.Of(this, static (r, open) => r.Opens.Add(open));

    public Callback OnSubmit => Callback.Of(this, static r => r.Submits++);
}
