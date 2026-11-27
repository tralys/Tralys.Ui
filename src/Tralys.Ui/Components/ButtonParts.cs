using System.Runtime.CompilerServices;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

[FramePath]
internal static class ButtonParts
{
    /// <summary>Keeps a press from reaching what holds it: a field, which would take it for its text, or what a menu
    /// floats over.</summary>
    internal static readonly Handler<PointerEvent> KeepPress = Handler<PointerEvent>.Of(
        static (ref e) => e.StopPropagation()
    );

    public static Scope ButtonFace(
        this Ui ui,
        ComponentMetrics m,
        Paint background,
        Border border,
        Thickness padding,
        Justify justify = Justify.Center,
        Length width = default,
        Length height = default,
        Length minWidth = default,
        Callback onClick = default,
        PressMode pressMode = PressMode.Release,
        UiAction action = default,
        Handler<PointerEvent> onPointerDown = default,
        Handler<PointerEvent> onPointerUp = default,
        Handler<KeyEvent> onKeyDown = default,
        Handler<KeyEvent> onKeyUp = default,
        Callback<FocusChange> onFocusChange = default,
        NodeRef nodeRef = default,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        var t = ui.Theme;
        return ui.Box(
            align: Align.Center,
            justify: justify,
            gap: m.Gap,
            width: width,
            height: height,
            minWidth: minWidth,
            minHeight: m.Height,
            padding: padding,
            background: background,
            border: border,
            radius: t.Radius(RadiusToken.Md),
            fontSize: m.FontSize,
            fontWeight: t.Weight(WeightToken.Interface),
            opacity: ui.IsDisabled ? 0.5f : null,
            cursor: Cursors.Hand,
            onClick: onClick,
            pressMode: pressMode,
            onPointerDown: onPointerDown,
            onPointerUp: onPointerUp,
            onPointerCancel: onPointerUp,
            onKeyDown: onKeyDown,
            onKeyUp: onKeyUp,
            onFocusChange: onFocusChange,
            action: action,
            nodeRef: nodeRef,
            key: key,
            file: file,
            line: line
        );
    }

    public static void ButtonFaceRing(
        this Ui ui,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        if (ui.IsFocusVisible)
            ui.FocusRing(radius: ui.Theme.Radius(RadiusToken.Md), key: key, file: file, line: line);
    }

    public static ComponentPalette Animated(
        this Ui ui,
        ComponentPalette look,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using (ui.Fragment(key: key, file: file, line: line))
            return new ComponentPalette(
                ui.Animate(look.Background),
                ui.Animate(look.Foreground),
                ui.Animate(look.Border)
            );
    }

    public static void Label(
        this Ui ui,
        TextValue text,
        Slot content,
        IconGlyph iconLeft,
        IconGlyph iconRight,
        float iconSize,
        float gap,
        Paint color,
        Justify justify = default,
        float grow = 0f,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using (
            ui.Box(
                align: Align.Center,
                justify: justify,
                gap: gap,
                grow: grow,
                key: key,
                file: file,
                line: line
            )
        )
            ui.LabelGlyphs(
                text: text,
                content: content,
                iconLeft: iconLeft,
                iconRight: iconRight,
                iconSize: iconSize,
                color: color
            );
    }

    public static void LabelGlyphs(
        this Ui ui,
        TextValue text,
        Slot content,
        IconGlyph iconLeft,
        IconGlyph iconRight,
        float iconSize,
        Paint color,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        using (ui.Fragment(key: key, file: file, line: line))
        {
            if (!iconLeft.IsEmpty)
                ui.Icon(glyph: iconLeft, size: iconSize, color: color, shrink: 0f);
            if (!text.IsNull)
                ui.Text(text, color: color);
            else
                content.Render(ui);
            if (!iconRight.IsEmpty)
                ui.Icon(glyph: iconRight, size: iconSize, color: color, shrink: 0f);
        }
    }

    public static void Chevron(
        this Ui ui,
        Paint color,
        float size,
        bool open,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    ) =>
        ui.Icon(
            glyph: IconGlyph.Of(IconRole.ChevronDown),
            size: size,
            color: color,
            flipped: open,
            shrink: 0f,
            key: key,
            file: file,
            line: line
        );

    // The theme's padding runs from the outer edge, so a border inside the box takes its share of it.
    public static Thickness Inside(Thickness padding, Thickness border) =>
        new(
            MathF.Max(0f, padding.Left - border.Left),
            MathF.Max(0f, padding.Top - border.Top),
            MathF.Max(0f, padding.Right - border.Right),
            MathF.Max(0f, padding.Bottom - border.Bottom)
        );
}
