using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

/// <summary>The edge of the view a <see cref="Sheet"/> slides in from.</summary>
public enum SheetEdge : byte
{
    Left,
    Right,
}

public readonly record struct SheetProps
{
    public bool Open { get; init; }

    public Callback<bool> OnOpenChange { get; init; }

    public SheetEdge Edge { get; init; }

    /// <summary>The panel's width: 320 by default, and never so wide that less than a 56-unit strip of the scrim is
    /// left to press.</summary>
    public float? Width { get; init; }

    /// <summary>How the panel slides in from its edge as the scrim fades in, and back out as it closes; null shows it and
    /// takes it away at once. A default <see cref="Tralys.Ui.Transition"/> takes the theme's.</summary>
    public Transition? Transition { get; init; }
}

internal readonly record struct SheetScrimProps
{
    public SheetEdge Edge { get; init; }

    public float Width { get; init; }

    public Transition? Transition { get; init; }

    public Handler<KeyEvent> OnKeyDown { get; init; }

    public NodeRef Panel { get; init; }
}

/// <summary>A modal panel the full height of the view against its <see cref="SheetProps.Edge"/>, over a scrim that
/// covers the rest, in a layer of its own while <see cref="SheetProps.Open"/>, laying out what is written inside it in a
/// column. Focus moves into it as it opens, Tab and the arrows keep to its panel, and focus goes back to what had it as
/// it closes. Escape and a press on the scrim report <see cref="SheetProps.OnOpenChange"/>(false) while there is one.
/// Closed, it draws nothing and builds nothing written inside it.</summary>
[Children]
public sealed class Sheet : Component<SheetProps>
{
    const float DefaultWidth = 320f;

    protected override void Render(Ui ui, in SheetProps p)
    {
        var modal = ui.Model<Modal>();
        modal.Bind(
            ui.Ref(),
            p.OnOpenChange,
            closesOnEscape: false,
            closesOnScrim: false,
            onSubmit: default,
            submitDisabled: false
        );
        if (!p.Open)
            return;
        using (
            ui.Layer(
                restoreFocus: true,
                content: modal.Panel,
                dismissOn: modal.CanClose ? Dismiss.Escape | Dismiss.OutsidePress : Dismiss.None,
                onDismiss: modal.Close
            )
        )
        using (
            ui.SheetScrim(
                edge: p.Edge,
                width: p.Width ?? DefaultWidth,
                transition: p.Transition,
                onKeyDown: modal.Keys,
                panel: modal.Panel,
                grow: 1f
            )
        )
        using (ui.ActionScope())
            ui.Children();
    }

    // The layer holds it directly, so its presence keeps the layer while the panel slides out.
    [Children]
    internal sealed class Scrim : Component<SheetScrimProps>
    {
        const float Reach = 56f;

        protected override void Render(Ui ui, in SheetScrimProps p)
        {
            float? shown = p.Transition is { } slide ? ui.Presence(slide, slide) : null;
            var t = ui.Theme;
            var left = p.Edge == SheetEdge.Left;
            var laid = p.Panel.Size.Width;
            var hidden = (laid > 0f ? laid : p.Width) * (1f - (shown ?? 1f));
            using (
                ui.Box(
                    justify: left ? Justify.Start : Justify.End,
                    padding: left
                        ? new Thickness(0f, 0f, Reach, 0f)
                        : new Thickness(Reach, 0f, 0f, 0f),
                    background: t.Color(ColorToken.BgScrim).WithOpacity(shown ?? 1f),
                    modal: true,
                    onKeyDown: p.OnKeyDown,
                    onContextMenu: ButtonParts.KeepPress
                )
            )
            using (
                ui.Box(
                    direction: Direction.Column,
                    width: p.Width,
                    maxWidth: Length.Full,
                    minHeight: 0f,
                    focusable: true,
                    tabNavigation: Navigation.Cycle,
                    arrowNavigation: Navigation.Contained,
                    background: t.Color(ColorToken.Bg),
                    border: new Border(
                        left ? new Thickness(0f, 0f, 1f, 0f) : new Thickness(1f, 0f, 0f, 0f),
                        t.Color(ColorToken.Border)
                    ),
                    transform: hidden > 0f
                        ? Transform.Translate(left ? -hidden : hidden, 0f)
                        : default,
                    nodeRef: p.Panel
                )
            )
                ui.Children();
        }
    }
}
