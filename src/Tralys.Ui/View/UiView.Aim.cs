using System.Numerics;

namespace Tralys.Ui;

/// <summary>Where a press meant for <paramref name="Target"/> lands, in layout units and in view pixels, and the
/// unrelated node that would take it instead, as a popup opened over the target would.</summary>
public readonly record struct PressAim(
    Node Target,
    Vector2 Point,
    Vector2 ViewPixel,
    Node? Covering
)
{
    /// <summary>Whether the press reaches the target, one of its ancestors or one of its descendants.</summary>
    public bool IsClear => Covering is null;
}

public sealed partial class UiView
{
    /// <summary>Aims a press at the centroid of what paint shows of <paramref name="target"/>, for a component its
    /// laid-out node's, through real hit testing: inside the shape the clips above it leave of where it draws, never on
    /// that shape's edge, where the centre of its <see cref="Node.VisibleBounds"/> can fall.</summary>
    /// <returns>False when the target shows nothing to press.</returns>
    public bool TryAim(Node target, out PressAim aim)
    {
        ArgumentNullException.ThrowIfNull(target);
        var node = target.LaidOut ?? target;
        if (!VisibleCentre(node, out var centre))
        {
            aim = default;
            return false;
        }
        aim = AimAt(node, centre);
        return true;
    }

    /// <summary>Aims a press at <paramref name="point"/>, in layout units, as meant for <paramref name="target"/>.</summary>
    public PressAim AimAt(Node target, Vector2 point)
    {
        ArgumentNullException.ThrowIfNull(target);
        var pixel = point * _scale;
        var hit = HitTest(pixel);
        var covering =
            hit is not null && !hit.IsAncestorOrSelfOf(target) && !target.IsAncestorOrSelfOf(hit)
                ? hit
                : null;
        return new PressAim(target, point, pixel, covering);
    }
}
