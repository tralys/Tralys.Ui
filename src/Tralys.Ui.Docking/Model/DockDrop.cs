using System.Numerics;

namespace Tralys.Ui.Docking;

internal readonly struct DockDrop
{
    DockDrop(
        Target kind,
        DockPosition region,
        DockNodeId tabs,
        DockDirection side,
        int? gap,
        Vector2 at
    )
    {
        Kind = kind;
        Region = region;
        Tabs = tabs;
        Side = side;
        Gap = gap;
        At = at;
    }

    internal Target Kind { get; }

    internal DockPosition Region { get; }

    internal DockNodeId Tabs { get; }

    internal DockDirection Side { get; }

    internal int? Gap { get; }

    internal Vector2 At { get; }

    internal static DockDrop Into(DockPosition region) =>
        new(Target.Region, region, default, default, null, default);

    internal static DockDrop Beside(DockNodeId tabs, DockDirection side, int? gap = null) =>
        new(Target.Tabs, DockPosition.None, tabs, side, gap, default);

    internal static DockDrop Floating(Vector2 at) =>
        new(Target.Float, DockPosition.Floating, default, default, null, at);

    internal enum Target : byte
    {
        Region,
        Tabs,
        Float,
    }
}
