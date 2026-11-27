using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tralys.Ui.Docking;

internal static class LayoutSerializer
{
    internal const string FormatVersion = "2";

    public static string Serialize(DockManager manager)
    {
        var tabs = new Dictionary<DockNodeId, List<string>>();
        var current = manager.Current;
        var layout = new SavedLayout
        {
            Version = FormatVersion,
            ActiveElementId = manager.CurrentActive?.Id,
            PanelSizes = manager.PanelSizes,
            Left = SerializeRegion(manager, current.Left, tabs),
            Right = SerializeRegion(manager, current.Right, tabs),
            Top = SerializeRegion(manager, current.Top, tabs),
            Bottom = SerializeRegion(manager, current.Bottom, tabs),
            Center = SerializeRegion(manager, current.Center, tabs),
            FloatingWindows = SerializeFloatingWindows(manager, current.Floats, tabs),
            HiddenElements = SerializeHiddenElements(manager.Elements),
        };
        manager.Unplaced.WriteBack(manager, layout, tabs);

        return JsonSerializer.Serialize(layout, DockLayoutJsonContext.Default.SavedLayout);
    }

    // An element named twice keeps its first place; one not registered drops out, and a group left empty with it.
    public static void Restore(DockManager manager, DockEdit edit, SavedLayout layout)
    {
        var unplaced = new SavedPlaces();
        RememberGroup(manager, unplaced, DockPosition.Left, layout.Left);
        RememberGroup(manager, unplaced, DockPosition.Right, layout.Right);
        RememberGroup(manager, unplaced, DockPosition.Top, layout.Top);
        RememberGroup(manager, unplaced, DockPosition.Bottom, layout.Bottom);
        RememberGroup(manager, unplaced, DockPosition.Center, layout.Center);
        foreach (var window in layout.FloatingWindows)
            unplaced.Remember(
                manager,
                DockPosition.Floating,
                window.Elements,
                window.ActiveElementId,
                window
            );
        foreach (var hidden in layout.HiddenElements)
            unplaced.Remember(manager, hidden.Position, [hidden.Id], null, hidden: true);
        manager.Unplaced = unplaced;

        var documents = manager.Clear(edit);
        edit.PanelSizes = layout.PanelSizes;

        var placed = new HashSet<DockElement>();
        edit.SetRegion(DockPosition.Left, Build(manager, edit, layout.Left, placed));
        edit.SetRegion(DockPosition.Right, Build(manager, edit, layout.Right, placed));
        edit.SetRegion(DockPosition.Top, Build(manager, edit, layout.Top, placed));
        edit.SetRegion(DockPosition.Bottom, Build(manager, edit, layout.Bottom, placed));
        edit.SetRegion(DockPosition.Center, Build(manager, edit, layout.Center, placed));

        // A panel since removed drops out rather than the window; a torn-out window comes back as an in-app float.
        foreach (var window in layout.FloatingWindows)
        {
            if (Tabs(manager, edit, window.Elements, window.ActiveElementId, placed) is { } held)
                edit.AddFloat(
                    new FloatingWindow(window.X, window.Y, window.Width, window.Height),
                    held
                );
        }

        // The reset cleared hidden elements' regions, which a later Show docks them back into.
        foreach (var hidden in layout.HiddenElements)
        {
            if (
                manager.GetElement(hidden.Id) is { } element
                && !placed.Contains(element)
                && hidden.Position.IsRootRegion()
            )
                edit.SetPosition(element, hidden.Position);
        }

        manager.DockBack(edit, documents);

        if (
            !string.IsNullOrEmpty(layout.ActiveElementId)
            && manager.GetElement(layout.ActiveElementId) is { } active
        )
            edit.Activate(active);
    }

    // A load shows none of a splitting group's own elements, only its children's.
    static DockNode? Build(
        DockManager manager,
        DockEdit edit,
        SavedGroup saved,
        HashSet<DockElement> placed
    )
    {
        if (saved.Children.Count == 0)
            return Tabs(manager, edit, saved.Elements, saved.ActiveElementId, placed);

        DockNode? built = null;
        var share = 1f;
        foreach (var child in saved.Children)
        {
            if (Build(manager, edit, child, placed) is not { } node)
                continue;
            if (built is null)
            {
                built = node;
                share = child.SizeProportion;
                continue;
            }
            var (first, _) = DockSplitSizing.NormalizeProportions(share, child.SizeProportion);
            built = edit.NewSplit(built, node, saved.Orientation, first);
            share += child.SizeProportion;
        }
        return built;
    }

    static DockTabs? Tabs(
        DockManager manager,
        DockEdit edit,
        List<string> ids,
        string? activeId,
        HashSet<DockElement> placed
    )
    {
        var elements = ImmutableArray.CreateBuilder<DockElement>(ids.Count);
        foreach (var id in ids)
        {
            if (manager.GetElement(id) is { } element && placed.Add(element))
                elements.Add(element);
        }
        if (elements.Count == 0)
            return null;
        var active = string.IsNullOrEmpty(activeId) ? null : manager.GetElement(activeId);
        return edit.NewTabs(elements.ToImmutable(), active);
    }

    public static SavedLayout Read(string layoutJson)
    {
        SavedLayout? layout;
        try
        {
            layout = JsonSerializer.Deserialize(
                layoutJson,
                DockLayoutJsonContext.Default.SavedLayout
            );
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Saved dock layout is unreadable: {ex.Message}", ex);
        }

        if (layout?.Version != FormatVersion)
            throw new InvalidDataException(
                $"Saved dock layout is format '{layout?.Version}'; this build reads format '{FormatVersion}'."
            );
        if (HasNullEntry(layout))
            throw new InvalidDataException("Saved dock layout has a null list entry.");
        return layout;
    }

    // Nullable annotations stop short of a list's entries.
    private static bool HasNullEntry(SavedLayout layout) =>
        HasNullEntry(layout.Left)
        || HasNullEntry(layout.Right)
        || HasNullEntry(layout.Top)
        || HasNullEntry(layout.Bottom)
        || HasNullEntry(layout.Center)
        || layout.HiddenElements.Any(hidden => hidden is null)
        || layout.FloatingWindows.Any(w => w is null || w.Elements.Any(id => id is null));

    private static bool HasNullEntry(SavedGroup group) =>
        group.Elements.Any(id => id is null)
        || group.Children.Any(child => child is null || HasNullEntry(child));

    // A load shows none of a splitting group's own elements, only its children's.
    private static void RememberGroup(
        DockManager manager,
        SavedPlaces unplaced,
        DockPosition position,
        SavedGroup group
    )
    {
        if (group.Children.Count == 0)
        {
            unplaced.Remember(manager, position, group.Elements, group.ActiveElementId);
            return;
        }
        foreach (var child in group.Children)
            RememberGroup(manager, unplaced, position, child);
    }

    private static SavedGroup SerializeRegion(
        DockManager manager,
        DockNode? node,
        Dictionary<DockNodeId, List<string>> tabs
    ) => node is null ? new SavedGroup() : SerializeNode(manager, node, 1f, tabs);

    private static SavedGroup SerializeNode(
        DockManager manager,
        DockNode node,
        float proportion,
        Dictionary<DockNodeId, List<string>> tabs
    )
    {
        if (node is DockSplit split)
        {
            var share = manager.ShareOfCurrent(split);
            return new SavedGroup
            {
                Orientation = split.Orientation,
                SizeProportion = proportion,
                Children =
                [
                    SerializeNode(manager, split.First, share, tabs),
                    SerializeNode(manager, split.Second, 1f - share, tabs),
                ],
            };
        }
        var group = (DockTabs)node;
        var ids = new List<string>(group.Elements.Length);
        foreach (var element in group.Elements)
            ids.Add(element.Id);
        tabs[group.Id] = ids;
        return new SavedGroup
        {
            SizeProportion = proportion,
            Elements = ids,
            ActiveElementId = manager.CurrentActiveTab(group).Id,
        };
    }

    private static List<SavedElementPosition> SerializeHiddenElements(
        IReadOnlyList<DockElement> elements
    )
    {
        var hidden = new List<SavedElementPosition>();
        foreach (var element in elements)
        {
            if (element.State == DockState.Hidden && element.Position.IsRootRegion())
                hidden.Add(
                    new SavedElementPosition { Id = element.Id, Position = element.Position }
                );
        }
        return hidden;
    }

    private static List<SavedFloatingWindow> SerializeFloatingWindows(
        DockManager manager,
        ImmutableArray<DockFloatPart> floats,
        Dictionary<DockNodeId, List<string>> tabs
    )
    {
        var saved = new List<SavedFloatingWindow>(floats.Length);
        foreach (var (window, held) in floats)
        {
            var ids = new List<string>(held.Elements.Length);
            foreach (var element in held.Elements)
                ids.Add(element.Id);
            tabs[held.Id] = ids;
            saved.Add(
                new SavedFloatingWindow
                {
                    X = window.X,
                    Y = window.Y,
                    Width = window.Width,
                    Height = window.Height,
                    Elements = ids,
                    ActiveElementId = manager.CurrentActiveTab(held).Id,
                }
            );
        }
        return saved;
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    WriteIndented = true
)]
[JsonSerializable(typeof(SavedLayout))]
internal partial class DockLayoutJsonContext : JsonSerializerContext;

internal sealed class SavedLayout
{
    public string Version { get; set; } = string.Empty;
    public string? ActiveElementId { get; set; }
    public DockPanelSizes PanelSizes { get; set; }
    public SavedGroup Left { get; set; } = new();
    public SavedGroup Right { get; set; } = new();
    public SavedGroup Top { get; set; } = new();
    public SavedGroup Bottom { get; set; } = new();
    public SavedGroup Center { get; set; } = new();
    public List<SavedFloatingWindow> FloatingWindows { get; set; } = [];

    public List<SavedElementPosition> HiddenElements { get; set; } = [];
}

internal sealed class SavedElementPosition
{
    public string Id { get; set; } = string.Empty;
    public DockPosition Position { get; set; }
}

internal sealed class SavedGroup
{
    public SplitOrientation Orientation { get; set; }
    public float SizeProportion { get; set; } = 1.0f;
    public List<string> Elements { get; set; } = [];
    public List<SavedGroup> Children { get; set; } = [];
    public string? ActiveElementId { get; set; }
}

internal sealed class SavedFloatingWindow
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public List<string> Elements { get; set; } = [];
    public string? ActiveElementId { get; set; }
}
