using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

/// <summary>A toggle family test's controlled values, fed back through their generated setters.</summary>
public sealed partial class Choices : ObservableObject
{
    [ObservableProperty]
    public partial bool On { get; set; }

    [ObservableProperty]
    public partial CheckState State { get; set; }

    [ObservableProperty]
    public partial UiKey Picked { get; set; }

    [ObservableProperty]
    public partial bool Open { get; set; }

    [ObservableProperty]
    public partial int Count { get; set; }
}

internal static class ToggleLooks
{
    /// <summary>A switch's knob: the box placed absolutely with a fill and no edge.</summary>
    public static Node Knob(Node root) =>
        root.Single(static n =>
            n.Kind == NodeKind.Box
            && n.Placement.Position == Position.Absolute
            && n.Layout.Border.Left == 0f
            && n.Visual.Background.IsVisible
        );

    public static Node Tick(Node root) => root.Single(static n => n.Kind == NodeKind.Canvas);

    public static float Scale(Node node) => node.Visual.Transform.Matrix.M11;
}
