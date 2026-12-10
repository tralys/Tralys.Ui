using Tralys.Ui.Theming;

namespace Tralys.Ui.Gallery;

using BgfxNet;

/// <summary>Clears one bgfx view to a theme's background at the start of each frame, setting the clear again only when
/// the theme changes.</summary>
/// <param name="view">The view it clears.</param>
public sealed class ThemeClear(ushort view)
{
    Theme? _cleared;

    /// <summary>Clears the view to <paramref name="theme"/>'s background, unless it already does.</summary>
    [FramePath]
    public void Apply(Theme theme)
    {
        if (ReferenceEquals(_cleared, theme))
            return;

        _cleared = theme;
        var color = theme.Color(ColorToken.Bg);
        Bgfx.SetViewClear(
            view,
            ClearFlags.Color,
            (uint)(color.R << 24 | color.G << 16 | color.B << 8 | color.A),
            1f,
            0
        );
    }
}
