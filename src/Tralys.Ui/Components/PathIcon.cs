using Tralys.Ui.Rendering;

namespace Tralys.Ui.Components;

public readonly record struct PathIconProps
{
    public SvgPath? Path { get; init; }

    public Paint Fill { get; init; }
}

/// <summary>A filled <see cref="SvgPath"/>, its bounds stretched uniformly into the box it is given and centred. It
/// takes no input.</summary>
public sealed class PathIcon : Component<PathIconProps>
{
    protected override void Render(Ui ui, in PathIconProps p)
    {
        if (p.Path is null)
            return;
        ui.Canvas(
            state: new Glyph(p.Path, p.Fill),
            draw: static (dc, glyph, info) =>
            {
                var path = info.Path();
                glyph.Path.AddTo(path, glyph.Path.Fit(info.Size));
                dc.DrawPath(path, glyph.Fill, default);
            },
            pointerEvents: PointerEvents.None
        );
    }

    readonly record struct Glyph(SvgPath Path, Paint Fill);
}
