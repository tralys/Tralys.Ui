using System.Collections.Immutable;

namespace Tralys.Ui.Docking;

/// <summary>Names a part of a dock's layout across the changes its manager makes to it.</summary>
public readonly struct DockNodeId : IEquatable<DockNodeId>
{
    internal DockNodeId(int value) => Value = value;

    internal int Value { get; }

    public bool Equals(DockNodeId other) => Value == other.Value;

    public override bool Equals(object? obj) => obj is DockNodeId other && Equals(other);

    public override int GetHashCode() => Value;

    public static bool operator ==(DockNodeId left, DockNodeId right) => left.Equals(right);

    public static bool operator !=(DockNodeId left, DockNodeId right) => !left.Equals(right);

    public override string ToString() => $"#{Value}";
}

/// <summary>A part of a dock's layout, which never changes once made: a group of tabs, or a split of two parts. Only a
/// <see cref="DockManager"/> makes one, so every part it holds is whole: a group has a tab, and a split two
/// sides.</summary>
public abstract class DockNode : IEquatable<DockNode>
{
    private protected DockNode(DockNodeId id) => Id = id;

    /// <summary>Stays the same as the manager changes this part, so a view keyed on it keeps its state.</summary>
    public DockNodeId Id { get; }

    /// <summary>Whether <paramref name="other"/> is this part as it is now: the same ID holding the same tabs, or the
    /// same sides.</summary>
    public abstract bool Equals(DockNode? other);

    public sealed override bool Equals(object? obj) => obj is DockNode other && Equals(other);

    public sealed override int GetHashCode() => Id.GetHashCode();
}

/// <summary>A group of tabbed elements. Which one it shows lives with the manager, as
/// <see cref="DockManager.ActiveTabOf"/>, so selecting a tab changes no part of the layout.</summary>
public sealed class DockTabs : DockNode
{
    internal DockTabs(DockNodeId id, ImmutableArray<DockElement> elements)
        : base(id)
    {
        if (elements.IsDefaultOrEmpty)
            throw new ArgumentException("A group of tabs holds a tab.", nameof(elements));
        Elements = elements;
    }

    public ImmutableArray<DockElement> Elements { get; }

    public override bool Equals(DockNode? other) =>
        other is DockTabs tabs
        && Id == tabs.Id
        && Elements.AsSpan().SequenceEqual(tabs.Elements.AsSpan());
}

/// <summary>Two parts beside each other, <see cref="SplitOrientation.Horizontal"/>, or one above the other. The share
/// each takes lives with the manager, as <see cref="DockManager.ShareOf"/>.</summary>
public sealed class DockSplit : DockNode
{
    internal DockSplit(DockNodeId id, DockNode first, DockNode second, SplitOrientation orientation)
        : base(id)
    {
        First = first;
        Second = second;
        Orientation = orientation;
    }

    public DockNode First { get; }

    public DockNode Second { get; }

    public SplitOrientation Orientation { get; }

    public override bool Equals(DockNode? other) =>
        other is DockSplit split
        && Id == split.Id
        && Orientation == split.Orientation
        && First.Equals(split.First)
        && Second.Equals(split.Second);
}

public enum SplitOrientation
{
    Horizontal,
    Vertical,
}

/// <summary>A floating window and the tabs it holds.</summary>
public readonly record struct DockFloatPart(FloatingWindow Window, DockTabs Tabs);

/// <summary>Everything a dock shows: what each of its five regions holds, none while empty, and its floating windows,
/// the last opened on top.</summary>
public sealed class DockLayout : IEquatable<DockLayout>
{
    internal static readonly DockLayout Empty = new(
        [.. new DockNode?[DockPositionExtensions.RootRegions.Length]],
        []
    );

    readonly ImmutableArray<DockNode?> _regions;

    internal DockLayout(ImmutableArray<DockNode?> regions, ImmutableArray<DockFloatPart> floats)
    {
        _regions = regions;
        Floats = floats;
    }

    public DockNode? Left => Region(DockPosition.Left);

    public DockNode? Right => Region(DockPosition.Right);

    public DockNode? Top => Region(DockPosition.Top);

    public DockNode? Bottom => Region(DockPosition.Bottom);

    public DockNode? Center => Region(DockPosition.Center);

    public ImmutableArray<DockFloatPart> Floats { get; }

    internal ImmutableArray<DockNode?> Regions => _regions;

    /// <summary>What a root region holds; none for an empty one or a position that is no root region.</summary>
    public DockNode? Region(DockPosition position) =>
        DockPositionExtensions.RootRegions.IndexOf(position) is var index and >= 0
            ? _regions[index]
            : null;

    /// <summary>The tabs <paramref name="window"/> holds; none once it has closed.</summary>
    public DockTabs? TabsOf(FloatingWindow window)
    {
        foreach (var part in Floats)
        {
            if (ReferenceEquals(part.Window, window))
                return part.Tabs;
        }
        return null;
    }

    /// <summary>The group of tabs <paramref name="element"/> sits in; none while it is hidden.</summary>
    public DockTabs? TabsOf(DockElement element) => Locate(element, out _);

    /// <summary>The floating window <paramref name="element"/> sits in; none while it is docked or hidden.</summary>
    public FloatingWindow? WindowOf(DockElement element) =>
        Locate(_regions.AsSpan(), Floats.AsSpan(), element, out _, out var floatAt) is not null
        && floatAt >= 0
            ? Floats[floatAt].Window
            : null;

    internal DockTabs? Locate(DockElement element, out DockPosition position) =>
        Locate(_regions.AsSpan(), Floats.AsSpan(), element, out position, out _);

    internal void Collect(List<DockElement> into)
    {
        foreach (var region in _regions)
            DockTree.Collect(region, into);
        foreach (var part in Floats)
            DockTree.Collect(part.Tabs, into);
    }

    internal void CollectTabs(List<DockTabs> into)
    {
        foreach (var region in _regions)
            DockTree.CollectTabs(region, into);
        foreach (var part in Floats)
            into.Add(part.Tabs);
    }

    internal void CollectSplits(HashSet<DockNodeId> into)
    {
        foreach (var region in _regions)
            DockTree.CollectSplits(region, into);
    }

    internal static int RegionIndex(DockPosition position)
    {
        var index = DockPositionExtensions.RootRegions.IndexOf(position);
        return index >= 0 ? index : throw NotARegion(position);
    }

    static ArgumentOutOfRangeException NotARegion(DockPosition position) =>
        new(
            nameof(position),
            position,
            "A dock has five root regions: left, right, top, bottom and center."
        );

    internal static DockTabs? Locate(
        ReadOnlySpan<DockNode?> regions,
        ReadOnlySpan<DockFloatPart> floats,
        DockElement element,
        out DockPosition position,
        out int floatAt
    )
    {
        floatAt = -1;
        for (var i = 0; i < regions.Length; i++)
        {
            if (DockTree.TabsOf(regions[i], element) is { } tabs)
            {
                position = DockPositionExtensions.RootRegions[i];
                return tabs;
            }
        }
        for (var i = 0; i < floats.Length; i++)
        {
            if (floats[i].Tabs.Elements.Contains(element))
            {
                position = DockPosition.Floating;
                floatAt = i;
                return floats[i].Tabs;
            }
        }
        position = DockPosition.None;
        return null;
    }

    internal static DockTabs? Find(
        ReadOnlySpan<DockNode?> regions,
        ReadOnlySpan<DockFloatPart> floats,
        DockNodeId id,
        out DockPosition position,
        out int floatAt
    )
    {
        floatAt = -1;
        for (var i = 0; i < regions.Length; i++)
        {
            if (DockTree.FindTabs(regions[i], id) is { } tabs)
            {
                position = DockPositionExtensions.RootRegions[i];
                return tabs;
            }
        }
        for (var i = 0; i < floats.Length; i++)
        {
            if (floats[i].Tabs.Id == id)
            {
                position = DockPosition.Floating;
                floatAt = i;
                return floats[i].Tabs;
            }
        }
        position = DockPosition.None;
        return null;
    }

    public bool Equals(DockLayout? other) =>
        other is not null
        && _regions
            .AsSpan()
            .SequenceEqual(other._regions.AsSpan(), EqualityComparer<DockNode?>.Default)
        && Floats.AsSpan().SequenceEqual(other.Floats.AsSpan());

    public override bool Equals(object? obj) => obj is DockLayout other && Equals(other);

    public override int GetHashCode() => Floats.Length;
}
