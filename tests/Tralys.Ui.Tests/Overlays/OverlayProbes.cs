using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

internal static class OverlayProbes
{
    public static bool Within(Node? node, Node ancestor)
    {
        for (var n = node; n is not null; n = n.Parent)
        {
            if (n == ancestor)
                return true;
        }
        return false;
    }

    /// <summary>The text of the one tooltip shown: null while none is, "several" while more than one layer is
    /// open, and empty for a layer with no text.</summary>
    public static string? ShownTip(UiDriver driver)
    {
        var layers = driver.View.Layers;
        if (layers.Length != 1)
            return layers.Length == 0 ? null : "several";
        return FirstOf(layers[0], static n => n.Kind == NodeKind.Text) is { } text
            ? text.Text.ToString()
            : "";
    }

    public static Node? FirstOf(Node within, Func<Node, bool> match)
    {
        foreach (var child in within.Children)
        {
            if (match(child))
                return child;
            if (FirstOf(child, match) is { } found)
                return found;
        }
        return null;
    }

    public static Node RootOf<TComponent>(this UiDriver driver) => BoxOf(driver.Get<TComponent>());

    public static Node BoxOf(Node component) =>
        FirstOf(component, static n => n.Kind == NodeKind.Box)
        ?? throw new InvalidOperationException($"{component.Component?.Name} drew no box.");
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
