using System.Numerics;

namespace Tralys.Ui;

public sealed partial class UiView
{
    internal const int CornerRoom = 64;

    // Thinner than this, in layout units, a shape is what float error leaves of an edge, and shows nothing.
    const float Sliver = 1e-3f;

    internal static Matrix3x2 DrawnTransform(Node node, out Rect drawn)
    {
        var frame = FrameOf(node, out var local);
        var toView = ToView(frame);
        drawn = local.TransformedBy(toView);
        Matrix3x2.Invert(frame.SnappedToView, out var fromLaidOut);
        return fromLaidOut * toView;
    }

    internal static Rect VisibleOf(Node node)
    {
        Span<Vector2> corners = stackalloc Vector2[CornerRoom];
        var count = VisibleShape(node, corners);
        if (count == 0)
            return default;
        Extent(corners[..count], out var min, out var max);
        return Rect.FromEdges(min.X, min.Y, max.X, max.Y);
    }

    internal static int VisibleShape(Node node, Span<Vector2> corners)
    {
        var frame = FrameOf(node, out var local);
        var shown = Shown(frame, local, corners);
        return Centroid(shown, out _) ? shown.Length : 0;
    }

    internal static bool VisibleCentre(Node node, out Vector2 centre)
    {
        Span<Vector2> corners = stackalloc Vector2[CornerRoom];
        var frame = FrameOf(node, out var local);
        return Centroid(Shown(frame, local, corners), out centre);
    }

    static Span<Vector2> Shown(Node frame, Rect local, Span<Vector2> corners)
    {
        Span<Vector2> spare = stackalloc Vector2[CornerRoom];
        corners[0] = new Vector2(local.X, local.Y);
        corners[1] = new Vector2(local.Right, local.Y);
        corners[2] = new Vector2(local.Right, local.Bottom);
        corners[3] = new Vector2(local.X, local.Bottom);
        var count = 4;
        for (var n = frame; count > 0; )
        {
            Carry(corners[..count], LocalTransform(n));
            if (n.Kind is not (NodeKind.Layer or NodeKind.Root) && n.LayoutParent is { } parent)
            {
                if (parent.ScrollApplied != default)
                    Carry(corners[..count], Matrix3x2.CreateTranslation(-parent.ScrollApplied));
                if (parent.Layout.Overflow != Overflow.Visible)
                    count = CutTo(corners, spare, count, PaddingBox(parent, FrameSize(parent)));
                n = parent;
                continue;
            }
            if (n.Kind != NodeKind.Layer)
                break;
            var layer = PayloadOf(n);
            if (layer.Bounded)
                count = CutTo(corners, spare, count, layer.Area);
            if (layer.Boundary is not { } boundary)
                break;
            // A held layer draws in view space, still under the clips above the box that holds it.
            if (!Matrix3x2.Invert(ToView(boundary), out var fromView))
                return default;
            Carry(corners[..count], fromView);
            n = boundary;
        }
        return corners[..count];
    }

    // Cut only by half-planes, a shown shape stays convex, so its centroid lies inside it.
    static bool Centroid(ReadOnlySpan<Vector2> shape, out Vector2 centroid)
    {
        centroid = default;
        if (shape.Length < 3)
            return false;
        var origin = shape[0];
        double twiceArea = 0d,
            x = 0d,
            y = 0d;
        for (var i = 1; i < shape.Length - 1; i++)
        {
            double ax = shape[i].X - (double)origin.X,
                ay = shape[i].Y - (double)origin.Y,
                bx = shape[i + 1].X - (double)origin.X,
                by = shape[i + 1].Y - (double)origin.Y;
            var cross = ax * by - ay * bx;
            twiceArea += cross;
            x += (ax + bx) * cross;
            y += (ay + by) * cross;
        }
        Extent(shape, out var min, out var max);
        if (Math.Abs(twiceArea) <= 2d * Sliver * MathF.Max(max.X - min.X, max.Y - min.Y))
            return false;
        centroid = new Vector2(
            (float)(origin.X + x / (3d * twiceArea)),
            (float)(origin.Y + y / (3d * twiceArea))
        );
        return true;
    }

    static Node FrameOf(Node node, out Rect local)
    {
        if (node.Kind != NodeKind.Span)
        {
            local = new Rect(FrameSize(node));
            return node;
        }
        local = node._bounds;
        var frame = node;
        while (frame.Payload is not TextPayload && frame._parent is { } up)
            frame = up;
        return frame;
    }

    static void Carry(Span<Vector2> corners, in Matrix3x2 transform)
    {
        for (var i = 0; i < corners.Length; i++)
            corners[i] = Vector2.Transform(corners[i], transform);
    }

    static int CutTo(Span<Vector2> corners, Span<Vector2> spare, int count, Rect box)
    {
        count = CutBy(corners[..count], spare, Vector2.UnitX, box.X);
        count = CutBy(spare[..count], corners, -Vector2.UnitX, -box.Right);
        count = CutBy(corners[..count], spare, Vector2.UnitY, box.Y);
        return CutBy(spare[..count], corners, -Vector2.UnitY, -box.Bottom);
    }

    static int CutBy(Span<Vector2> from, Span<Vector2> to, Vector2 inward, float edge)
    {
        // Past half the room the box around the corners stands in for them: larger, never smaller.
        if (from.Length * 2 > to.Length)
            from = from[..Boxed(from)];
        var count = 0;
        if (from.IsEmpty)
            return 0;
        var last = from[^1];
        var lastDepth = Vector2.Dot(inward, last) - edge;
        foreach (var corner in from)
        {
            var depth = Vector2.Dot(inward, corner) - edge;
            if ((depth >= 0f) != (lastDepth >= 0f))
                Add(to, ref count, Vector2.Lerp(last, corner, lastDepth / (lastDepth - depth)));
            if (depth >= 0f)
                Add(to, ref count, corner);
            last = corner;
            lastDepth = depth;
        }
        if (count > 1 && to[count - 1] == to[0])
            count--;
        return count;
    }

    static void Add(Span<Vector2> corners, ref int count, Vector2 corner)
    {
        if (count == 0 || corners[count - 1] != corner)
            corners[count++] = corner;
    }

    static int Boxed(Span<Vector2> corners)
    {
        Extent(corners, out var min, out var max);
        corners[0] = min;
        corners[1] = new Vector2(max.X, min.Y);
        corners[2] = max;
        corners[3] = new Vector2(min.X, max.Y);
        return 4;
    }

    internal static void Extent(ReadOnlySpan<Vector2> corners, out Vector2 min, out Vector2 max)
    {
        min = max = corners[0];
        for (var i = 1; i < corners.Length; i++)
        {
            min = Vector2.Min(min, corners[i]);
            max = Vector2.Max(max, corners[i]);
        }
    }
}
