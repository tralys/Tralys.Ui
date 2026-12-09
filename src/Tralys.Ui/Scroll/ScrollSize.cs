namespace Tralys.Ui;

/// <summary>A scroll container's extent or viewport, or a change in one, in layout units, beside the
/// <see cref="ScrollOffset"/> it bounds. Its components are doubles, which hold a unit's fractions a million rows down
/// a <c>VirtualList</c>, where a float, past 16,777,216, steps by two.</summary>
public readonly record struct ScrollSize(double Width, double Height)
{
    /// <summary>The size a <see cref="Size"/> holds, exactly.</summary>
    public static implicit operator ScrollSize(Size value) => new(value.Width, value.Height);

    /// <summary>The size in floats, which drop its fractions far from zero.</summary>
    public static explicit operator Size(ScrollSize value) =>
        new((float)value.Width, (float)value.Height);
}
