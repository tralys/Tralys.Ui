using Tralys.Ui.Components;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Gallery.Stories;

[Stories<PathIcon>("Media")]
static class PathIconStories
{
    static readonly SvgPath[] Commands =
    [
        SvgPath.Parse("M4 4 L20 4 L20 20 L4 20 Z"),
        SvgPath.Parse("m2 2 h20 v8 l-4 4 -4 -4 h-12 z"),
        SvgPath.Parse("M2 2 22 2 22 22 Z"),
        SvgPath.Parse("M2 12 C2 4 10 4 12 12 S22 20 22 12 V22 H2 Z"),
        SvgPath.Parse("M2 12 Q7 2 12 12 T22 12 V22 H2 Z"),
        SvgPath.Parse("m2 14 c0-6 4-10 10-10 s10 4 10 10 q-5 8-10 0 t-10 0z"),
        SvgPath.Parse("M4 12 A8 8 0 1 1 20 12 A8 4 30 0 0 4 12 Z"),
        SvgPath.Parse("M6 18 a6 6 0 0 1 12 0 a12 6 0 1 0 -12 0 z"),
        SvgPath.Parse("M1e1,2 2.4e1 1.2e1 -0.5e1 2e1 Z"),
    ];

    static readonly SvgPath Star = SvgPath.Parse(
        "M12 2 L15 9 L22 9.5 L16.5 14 L18.5 21 L12 17 L5.5 21 L7.5 14 L2 9.5 L9 9 Z"
    );

    [FramePath]
    public static void Default(Ui ui)
    {
        var fill = (Paint)ui.Theme.Color(ColorToken.Fg);
        using (ui.Box(wrap: FlexWrap.Wrap, gap: 24))
            for (var i = 0; i < Commands.Length; i++)
                using (ui.Box(width: 48, height: 48, key: i))
                    ui.PathIcon(path: Commands[i], fill: fill, grow: 1);
    }

    [FramePath]
    public static void Fits(Ui ui)
    {
        var t = ui.Theme;
        var fill = (Paint)t.Color(ColorToken.Fg);
        var frame = new Border(1, t.Color(ColorToken.Border));
        using (ui.Box(align: Align.Center, gap: 24))
        {
            using (ui.Box(width: 96, height: 32, border: frame))
                ui.PathIcon(path: Star, fill: fill, grow: 1);
            using (ui.Box(width: 32, height: 96, border: frame))
                ui.PathIcon(path: Star, fill: fill, grow: 1);
            using (ui.Box(width: 64, height: 64, border: frame))
                ui.PathIcon(path: Star, fill: fill, grow: 1);
        }
    }
}
