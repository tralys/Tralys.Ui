using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

internal static class Nodes
{
    public static Node Find(Node within, NodeKind kind) =>
        FindOrNull(within, kind)
        ?? throw new InvalidOperationException($"No {kind} in {within.Kind}.");

    static Node? FindOrNull(Node within, NodeKind kind)
    {
        foreach (var child in within.Children)
        {
            if (child.Kind == kind)
                return child;
            if (FindOrNull(child, kind) is { } found)
                return found;
        }
        return null;
    }

    /// <summary>The box the last <see cref="Icon"/> within <paramref name="within"/> draws its glyph in.</summary>
    public static Node Glyph(Node within) =>
        LastIcon(within) ?? throw new InvalidOperationException("No icon.");

    static Node? LastIcon(Node within)
    {
        Node? found = null;
        foreach (var child in within.Children)
        {
            if (child.Component == typeof(Icon))
                foreach (var box in child.Children)
                    found = box;
            if (LastIcon(child) is { } inner)
                found = inner;
        }
        return found;
    }

    public static List<string> Texts(Node within) =>
        [
            .. within
                .All(static n =>
                    n.Kind == NodeKind.Text
                    && n.Above(static a => a.Component == typeof(Icon)) is null
                )
                .Select(static n => n.Text.ToString()),
        ];
}

internal static class Kids
{
    public static Node[] Of(Node node)
    {
        var kids = new List<Node>();
        foreach (var child in node.Children)
            kids.Add(child);
        return [.. kids];
    }
}

internal sealed class Moves(HeldPointer press, Vector2 by)
{
    public readonly HeldPointer Press = press;
    public readonly Vector2 By = by;
    public int Tick;

    public void Swing(int period = 2) =>
        Press.MoveBy(Tick++ % period < period / 2 ? By : -By, settle: false);
}

internal static class Frames
{
    public static readonly Action<UiDriver, Model> Bump = static (d, m) =>
    {
        m.Count++;
        d.Frame();
    };
}

internal static class Paints
{
    public static Paint Dark(ColorToken token) => Themes.Dark.Color(token);

    public static Paint Dark(ComponentColor token) => Themes.Dark.Color(token);
}

internal static class Rects
{
    public static Vector2 Centre(this Rect rect) =>
        new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);
}

/// <summary>An icon set whose every role draws a glyph of its own.</summary>
internal static class TestIcons
{
    public static readonly IconSet Set = Make();

    public static readonly Action<UiContext> Use = static context => context.Icons = Set;

    static IconSet Make()
    {
        var roles = new IconGlyph[Enum.GetValues<IconRole>().Length];
        for (var i = 0; i < roles.Length; i++)
            roles[i] = new IconGlyph(0xE000 + i, "lucide");
        return new IconSet(roles);
    }
}

internal static class Fruits
{
    public static readonly string[] Names =
    [
        "Apple",
        "Banana",
        "Cherry",
        "Grape",
        "Mango",
        "Orange",
    ];

    public static readonly IItemsSource<string> Items = ItemsSource.From(Names);

    public static readonly KeyOf<string> ByName = static name => name;

    public static readonly TextOf<string> Named = static name => name;
}

public sealed partial class Switches : ObservableObject
{
    [ObservableProperty]
    public partial bool A { get; set; }

    [ObservableProperty]
    public partial bool B { get; set; }

    [ObservableProperty]
    public partial bool C { get; set; }
}

/// <summary>A combobox's controlled value, and what it reported.</summary>
public sealed partial class Picked : ObservableObject
{
    public readonly List<string> Values = [];
    public readonly List<bool> Opens = [];

    [ObservableProperty]
    public partial string? Value { get; set; }

    public Callback<UiKey> OnValueChange =>
        Callback<UiKey>.Of(
            this,
            static (p, key) =>
            {
                key.TryGetString(out var name);
                p.Values.Add(name ?? "");
                p.Value = name;
            }
        );

    public Callback<bool> OnOpenChange =>
        Callback<bool>.Of(this, static (p, open) => p.Opens.Add(open));
}

public readonly record struct FaderProps
{
    public Callback OnClick { get; init; }
}

/// <summary>A panel that fades in and out over a second through its presence.</summary>
public sealed class Fader : Component<FaderProps>
{
    protected override void Render(Ui ui, in FaderProps p)
    {
        var shown = ui.Presence(exit: new Transition(1f));
        using (
            ui.Box(
                width: 100,
                height: 100,
                opacity: shown,
                background: ui.Theme.Color(ColorToken.BgOverlay),
                onClick: p.OnClick
            )
        ) { }
    }
}
