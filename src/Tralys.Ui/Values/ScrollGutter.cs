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
    internal bool Keeps(GutterMode mode) => Size > 0f && mode != GutterMode.None;
}
