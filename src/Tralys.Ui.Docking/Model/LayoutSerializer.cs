using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tralys.Ui.Docking;

internal static class LayoutSerializer
{
    internal const string FormatVersion = "2";

    public static string Serialize(DockManager manager)
    {
        var tabs = new Dictionary<DockNodeId, ISavedTabs>();
        var current = manager.Current;
        var layout = new SavedLayout
        {
            Version = FormatVersion,
            ActiveElementId = manager.CurrentActive?.Id,
            PanelSizes = manager.CurrentPanelSizes,
        };
        foreach (var position in DockPositionExtensions.RootRegions)
        {
            if (current.Region(position) is { } node)
                layout.SetRegion(position, SerializeNode(manager, node, 1f, tabs));
        }
        layout.FloatingWindows = SerializeFloatingWindows(manager, current.Floats, tabs);
        layout.HiddenElements = SerializeHiddenElements(manager);
        manager.Unplaced.WriteBack(manager, layout, tabs);

        return JsonSerializer.Serialize(layout, DockLayoutJsonContext.Default.SavedLayout);
    }

    // An element named twice keeps its first place; one not registered drops out, and a group left empty with it.
    public static void Restore(DockManager manager, DockEdit edit, SavedLayout layout)
    {
        var unplaced = new SavedPlaces();
        var documents = edit.Clear();
        edit.PanelSizes = layout.PanelSizes;

        var placed = new HashSet<DockElement>();
        foreach (var position in DockPositionExtensions.RootRegions)
        {
            var region = layout.Region(position);
            unplaced.Remember(manager, position, region);
            edit.SetRegion(position, Build(manager, edit, region, placed));
        }

        // A panel since removed drops out rather than the window; a torn-out window comes back as an in-app float.
        foreach (var window in layout.FloatingWindows)
        {
            unplaced.Remember(
                manager,
                DockPosition.Floating,
                window.Elements,
                window.ActiveElementId,
                window
            );
            if (Tabs(manager, edit, window.Elements, window.ActiveElementId, placed) is { } held)
                edit.AddFloat(
                    new FloatingWindow(window.X, window.Y, window.Width, window.Height),
                    held
                );
        }

        // The reset cleared hidden elements' regions, which a later Show docks them back into.
        foreach (var hidden in layout.HiddenElements)
        {
            unplaced.Remember(manager, hidden.Position, [hidden.Id], null, hidden: true);
            if (
                manager.GetElement(hidden.Id) is { } element
                && !placed.Contains(element)
                && hidden.Position.IsRootRegion()
            )
                edit.SetPosition(element, hidden.Position);
        }
        manager.Unplaced = unplaced;

        edit.DockBack(documents);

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
        var share = 0f;
        foreach (var child in saved.Children)
        {
            if (Build(manager, edit, child, placed) is { } node)
                built = built is null
                    ? node
                    : edit.NewSplit(
                        built,
                        node,
                        saved.Orientation,
                        FirstShare(share, child.SizeProportion)
                    );
            if (Names(child))
                share += child.SizeProportion;
        }
        return built;
    }

    static bool Names(SavedGroup saved) =>
        saved.Children.Count == 0 ? saved.Elements.Count > 0 : saved.Children.Exists(Names);

    internal static float FirstShare(float first, float second)
    {
        var total = first + second;
        return first > 0f && second > 0f && float.IsFinite(total)
            ? DockManager.ClampShare(first / total)
            : DockManager.EvenShare;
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
    private static bool HasNullEntry(SavedLayout layout)
    {
        foreach (var position in DockPositionExtensions.RootRegions)
        {
            if (HasNullEntry(layout.Region(position)))
                return true;
        }
        return layout.HiddenElements.Any(hidden => hidden is null)
            || layout.FloatingWindows.Any(w => w is null || w.Elements.Any(id => id is null));
    }

    private static bool HasNullEntry(SavedGroup group) =>
        group.Elements.Any(id => id is null)
        || group.Children.Any(child => child is null || HasNullEntry(child));

    private static SavedGroup SerializeNode(
        DockManager manager,
        DockNode node,
        float proportion,
        Dictionary<DockNodeId, ISavedTabs> tabs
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
        var leaf = new SavedGroup
        {
            SizeProportion = proportion,
            Elements = Ids(group),
            ActiveElementId = manager.CurrentActiveTab(group).Id,
        };
        tabs[group.Id] = leaf;
        return leaf;
    }

    private static List<string> Ids(DockTabs group)
    {
        var ids = new List<string>(group.Elements.Length);
        foreach (var element in group.Elements)
            ids.Add(element.Id);
        return ids;
    }

    private static List<SavedElementPosition> SerializeHiddenElements(DockManager manager)
    {
        var hidden = new List<SavedElementPosition>();
        var elements = manager.Registered;
        for (var i = 0; i < elements.Count; i++)
        {
            var element = elements[i];
            if (SavesHidden(element))
                hidden.Add(
                    new SavedElementPosition { Id = element.Id, Position = element.Position }
                );
        }
        return hidden;
    }

    internal static bool SavesHidden(DockElement element) =>
        element.CurrentState == DockState.Hidden && element.Position.IsRootRegion();

    private static List<SavedFloatingWindow> SerializeFloatingWindows(
        DockManager manager,
        ImmutableArray<DockFloatPart> floats,
        Dictionary<DockNodeId, ISavedTabs> tabs
    )
    {
        var saved = new List<SavedFloatingWindow>(floats.Length);
        foreach (var (window, held) in floats)
        {
            var bounds = window.CurrentBounds;
            var floating = new SavedFloatingWindow
            {
                X = bounds.X,
                Y = bounds.Y,
                Width = bounds.Width,
                Height = bounds.Height,
                Elements = Ids(held),
                ActiveElementId = manager.CurrentActiveTab(held).Id,
            };
            tabs[held.Id] = floating;
            saved.Add(floating);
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
    readonly SavedGroup?[] _regions = new SavedGroup?[DockPositionExtensions.RootRegions.Length];

    public string Version { get; set; } = string.Empty;
    public string? ActiveElementId { get; set; }
    public DockPanelSizes PanelSizes { get; set; }
    public SavedGroup Left
    {
        get => Region(DockPosition.Left);
        set => SetRegion(DockPosition.Left, value);
    }
    public SavedGroup Right
    {
        get => Region(DockPosition.Right);
        set => SetRegion(DockPosition.Right, value);
    }
    public SavedGroup Top
    {
        get => Region(DockPosition.Top);
        set => SetRegion(DockPosition.Top, value);
    }
    public SavedGroup Bottom
    {
        get => Region(DockPosition.Bottom);
        set => SetRegion(DockPosition.Bottom, value);
    }
    public SavedGroup Center
    {
        get => Region(DockPosition.Center);
        set => SetRegion(DockPosition.Center, value);
    }
    public List<SavedFloatingWindow> FloatingWindows { get; set; } = [];

    public List<SavedElementPosition> HiddenElements { get; set; } = [];

    internal SavedGroup Region(DockPosition position) =>
        _regions[DockLayout.RegionIndex(position)] ??= new();

    internal void SetRegion(DockPosition position, SavedGroup group) =>
        _regions[DockLayout.RegionIndex(position)] = group;
}

internal sealed class SavedElementPosition
{
    public string Id { get; set; } = string.Empty;
    public DockPosition Position { get; set; }
}

internal interface ISavedTabs
{
    List<string> Elements { get; }
    string? ActiveElementId { get; set; }
}

internal sealed class SavedGroup : ISavedTabs
{
    public SplitOrientation Orientation { get; set; }
    public float SizeProportion { get; set; } = 1.0f;
    public List<string> Elements { get; set; } = [];
    public List<SavedGroup> Children { get; set; } = [];
    public string? ActiveElementId { get; set; }
}

internal sealed class SavedFloatingWindow : ISavedTabs
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public List<string> Elements { get; set; } = [];
    public string? ActiveElementId { get; set; }
}
