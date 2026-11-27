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
public abstract record DockNode
{
    private protected DockNode(DockNodeId id) => Id = id;

    /// <summary>Stays the same as the manager changes this part, so a view keyed on it keeps its state.</summary>
    public DockNodeId Id { get; }
}

/// <summary>A group of tabbed elements. Which one it shows lives with the manager, as
/// <see cref="DockManager.ActiveTabOf"/>, so selecting a tab changes no part of the layout.</summary>
public sealed record DockTabs : DockNode
{
    internal DockTabs(DockNodeId id, ImmutableArray<DockElement> elements)
        : base(id)
    {
        if (elements.IsDefaultOrEmpty)
            throw new ArgumentException("A group of tabs holds a tab.", nameof(elements));
        Elements = elements;
    }

    public ImmutableArray<DockElement> Elements { get; }

    public bool Equals(DockTabs? other) =>
        other is not null
        && Id == other.Id
        && Elements.AsSpan().SequenceEqual(other.Elements.AsSpan());

    public override int GetHashCode() => Id.GetHashCode();
}

/// <summary>Two parts beside each other, <see cref="SplitOrientation.Horizontal"/>, or one above the other. The share
/// each takes lives with the manager, as <see cref="DockManager.ShareOf"/>.</summary>
public sealed record DockSplit : DockNode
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

    public bool Equals(DockSplit? other) =>
        other is not null
        && Id == other.Id
        && Orientation == other.Orientation
        && First.Equals(other.First)
        && Second.Equals(other.Second);

    public override int GetHashCode() => Id.GetHashCode();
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
public sealed record DockLayout
{
    internal static readonly DockLayout Empty = new(null, null, null, null, null, []);

    internal DockLayout(
        DockNode? left,
        DockNode? right,
        DockNode? top,
        DockNode? bottom,
        DockNode? center,
        ImmutableArray<DockFloatPart> floats
    )
    {
        Left = left;
        Right = right;
        Top = top;
        Bottom = bottom;
        Center = center;
        Floats = floats;
    }

    public DockNode? Left { get; }

    public DockNode? Right { get; }

    public DockNode? Top { get; }

    public DockNode? Bottom { get; }

    public DockNode? Center { get; }

    public ImmutableArray<DockFloatPart> Floats { get; }

    /// <summary>What a root region holds; none for an empty one or a position that is no root region.</summary>
    public DockNode? Region(DockPosition position) =>
        position switch
        {
            DockPosition.Left => Left,
            DockPosition.Right => Right,
            DockPosition.Top => Top,
            DockPosition.Bottom => Bottom,
            DockPosition.Center => Center,
            _ => null,
        };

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

    public bool Equals(DockLayout? other) =>
        other is not null
        && Equals(Left, other.Left)
        && Equals(Right, other.Right)
        && Equals(Top, other.Top)
        && Equals(Bottom, other.Bottom)
        && Equals(Center, other.Center)
        && Floats.AsSpan().SequenceEqual(other.Floats.AsSpan());

    public override int GetHashCode() => Floats.Length;
}
