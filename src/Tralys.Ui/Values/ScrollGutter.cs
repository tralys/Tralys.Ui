namespace Tralys.Ui;

/// <summary>When a scroller keeps room for its bar along an axis.</summary>
public enum GutterMode : byte
{
    /// <summary>While the content, laid out without the room, overflows that way.</summary>
    Auto,

    /// <summary>Always.</summary>
    Always,

    /// <summary>Never.</summary>
    None,
}

/// <summary>The room a scroller keeps inside its border for its bars: <see cref="Size"/> wide down its right edge for
/// a vertical bar and as tall along its bottom for a horizontal one, each on an axis it scrolls, as its mode says. The
/// viewport, its clip and its hits leave the room out, so a bar drawn over it covers no content. An auto room is kept
/// exactly when the content laid out without it overflows, so a bar that narrows content whose height follows its
/// width can't make the content fit and hide itself.</summary>
public readonly record struct ScrollGutter(
    float Size,
    GutterMode Vertical = GutterMode.Auto,
    GutterMode Horizontal = GutterMode.Auto
)
{
    const float Threshold = 1e-3f;

    internal GutterMode Mode(bool vertical) => vertical ? Vertical : Horizontal;

    internal bool Keeps(bool vertical) => Size > 0f && Mode(vertical) != GutterMode.None;

    internal float Room(bool vertical) =>
        Keeps(vertical) && Mode(vertical) == GutterMode.Always ? Size : 0f;

    internal bool Probes(bool vertical) => Keeps(vertical) && Mode(vertical) == GutterMode.Auto;

    internal static bool Overflows(float content, float room) => content > room + Threshold;
}
