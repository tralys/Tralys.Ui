using System.Runtime.CompilerServices;
using Tralys.Ui.Components;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Gallery.Stories;

/// <summary>The looks the stories share: a muted caption over a story's content and the raised, outlined cell that
/// stands for a child in the layout stories.</summary>
static class StoryParts
{
    [FramePath]
    public static void Caption(
        this Ui ui,
        TextValue text,
        Thickness margin = default,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    ) =>
        ui.Text(
            text,
            color: ui.Theme.Color(ColorToken.FgMuted),
            fontWeight: ui.Theme.Weight(WeightToken.Interface),
            wrap: true,
            margin: margin,
            key: key,
            file: file,
            line: line
        );

    [FramePath]
    public static Scope Cell(
        this Ui ui,
        Length width = default,
        Length height = default,
        Thickness margin = default,
        int column = 0,
        int row = 0,
        int columnSpan = 0,
        int rowSpan = 0,
        AlignSelf alignSelf = default,
        AlignSelf justifySelf = default,
        bool collapsed = false,
        bool hidden = false,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        var t = ui.Theme;
        return ui.Box(
            direction: Direction.Column,
            padding: new Thickness(8, 6, 8, 6),
            background: t.Color(ColorToken.BgRaised),
            border: new Border(1, t.Color(ColorToken.Border)),
            width: width,
            height: height,
            margin: margin,
            column: column,
            row: row,
            columnSpan: columnSpan,
            rowSpan: rowSpan,
            alignSelf: alignSelf,
            justifySelf: justifySelf,
            collapsed: collapsed,
            hidden: hidden,
            key: key,
            file: file,
            line: line
        );
    }
}

readonly record struct CaptionedProps
{
    public required TextValue Text { get; init; }

    public float? Gap { get; init; }

    public Align Align { get; init; }

    public Length Width { get; init; }

    public Length Height { get; init; }

    public Thickness Padding { get; init; }

    public WeightToken? Weight { get; init; }
}

[Children]
sealed class Captioned : Component<CaptionedProps>
{
    protected override void Render(Ui ui, in CaptionedProps p)
    {
        using (
            ui.Box(
                direction: Direction.Column,
                align: p.Align,
                gap: p.Gap ?? 8f,
                width: p.Width,
                height: p.Height,
                padding: p.Padding,
                fontWeight: p.Weight is { } weight ? ui.Theme.Weight(weight) : default
            )
        )
        {
            ui.Caption(p.Text);
            using (ui.Fragment())
                ui.Children();
        }
    }
}

readonly record struct ScrollFrameProps
{
    public ScrollHandle Scroll { get; init; }

    public bool Vertical { get; init; }

    public Length Width { get; init; }

    public Length Height { get; init; }

    public Paint Background { get; init; }
}

[Children]
sealed class ScrollFrame : Component<ScrollFrameProps>
{
    protected override void Render(Ui ui, in ScrollFrameProps p)
    {
        using (
            ui.Box(
                direction: Direction.Column,
                width: p.Width,
                height: p.Height,
                background: p.Background
            )
        )
        {
            using (ui.Fragment())
                ui.Children();
            Bar(ui, p.Scroll, p.Vertical);
        }
    }

    [FramePath]
    static void Bar(
        Ui ui,
        ScrollHandle scroll,
        bool vertical,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    ) =>
        ui.Component<ScrollAreaBar, ScrollAreaBarProps>(
            new ScrollAreaBarProps
            {
                Handle = scroll,
                Vertical = vertical,
                Shown = ui.IsHovered || ui.IsFocusWithin || ui.IsCapturing,
            },
            ScrollAreaBar.Edge(vertical),
            default,
            file,
            line
        );
}
