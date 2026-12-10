using System.Globalization;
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

    /// <summary>A colour as a draw trace writes it.</summary>
    public static string Hex(Color color) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"#{color.R:x2}{color.G:x2}{color.B:x2}{(color.A == 255 ? "" : color.A.ToString("x2", CultureInfo.InvariantCulture))}"
        );
}

internal sealed class Walk(Node target)
{
    public readonly Node Target = target;
    public int Tick;
}

internal sealed class Counter
{
    public int Value;
}

internal sealed class Lease : Pooled
{
    public Switches Switches { get; } = new();
}

/// <summary>A switch nothing tracks, so setting it re-renders and repaints nothing.</summary>
public sealed class Tripwire
{
    public bool Fails;
}

internal static class Injection
{
    public static bool FaultsFirstCall(Action change) => FaultsCall(1, change);

    public static bool FaultsCall(long call, Action change)
    {
        UserCode.Inject(call, 0);
        try
        {
            change();
            return false;
        }
        catch (InjectedFault)
        {
            return true;
        }
        finally
        {
            UserCode.Inject(0, 0);
        }
    }
}

internal sealed class TestTexture(int width, int height) : RenderTexture
{
    public override int Width => width;

    public override int Height => height;
}

internal sealed class TestTextureArray(int width, int height, int layers) : RenderTextureArray
{
    public override int Width => width;

    public override int Height => height;

    public override int LayerCount => layers;
}

/// <summary>A texture living in a layer of <paramref name="array"/> that a host can move to another.</summary>
internal sealed class MovingLayer(RenderTextureArray array) : RenderTexture
{
    public int Layer;

    public override int Width => array.Width;

    public override int Height => array.Height;

    public override RenderTexture Bind(out int layer)
    {
        layer = Layer;
        return array;
    }
}

internal sealed class CountingTextures : ITextureProvider
{
    static readonly TestTexture Icon = new(30, 20);
    static readonly TestTextureArray Icons = new(24, 24, layers: 2);
    static readonly RenderTextureLayer First = new(Icons, 0);
    static readonly RenderTextureLayer Second = new(Icons, 1);

    public int Asked;

    public RenderTexture? Resolve(string source)
    {
        Asked++;
        return source switch
        {
            "icon" => Icon,
            "layer 0" => First,
            "layer 1" => Second,
            _ => null,
        };
    }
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

    public static readonly KeyOf<string> ByName = KeyOf<string>.Of(static name => name);

    public static readonly Query<string, TextValue> Named = Query<string, TextValue>.Of(
        static name => name
    );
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
