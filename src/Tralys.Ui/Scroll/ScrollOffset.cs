using System.Numerics;

namespace Tralys.Ui;

/// <summary>A scroll offset, or a move of one, in layout units. Its components are doubles, which hold a unit's fractions
/// a million rows down a <c>VirtualList</c>, where a float, past 16,777,216, steps by two.</summary>
public readonly record struct ScrollOffset(double X, double Y)
{
    /// <summary>The offset a <see cref="Vector2"/> holds, exactly.</summary>
    public static implicit operator ScrollOffset(Vector2 value) => new(value.X, value.Y);

    /// <summary>The offset in floats, which drop its fractions far from zero.</summary>
    public static explicit operator Vector2(ScrollOffset value) =>
        new((float)value.X, (float)value.Y);

    public static ScrollOffset operator +(ScrollOffset left, ScrollOffset right) =>
        new(left.X + right.X, left.Y + right.Y);

    public static ScrollOffset operator -(ScrollOffset left, ScrollOffset right) =>
        new(left.X - right.X, left.Y - right.Y);

    public static ScrollOffset operator *(ScrollOffset value, double scale) =>
        new(value.X * scale, value.Y * scale);
}
