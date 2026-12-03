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
    /// <summary>Aims a press at the centre of <paramref name="target"/>'s visible bounds, for a component its laid-out
    /// node's, through real hit testing.</summary>
    /// <returns>False when the target shows nothing to press.</returns>
    public bool TryAim(Node target, out PressAim aim)
    {
        ArgumentNullException.ThrowIfNull(target);
        var node = target.LaidOut ?? target;
        var visible = node.VisibleBounds;
        if (visible.IsEmpty)
        {
            aim = default;
            return false;
        }
        aim = AimAt(
            node,
            new Vector2(visible.X + visible.Width / 2f, visible.Y + visible.Height / 2f)
        );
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
