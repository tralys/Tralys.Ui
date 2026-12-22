using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct PickerFieldProps
{
    /// <summary>Whether the popup shows; null leaves it to the field, starting at <see cref="DefaultOpen"/>.</summary>
    public bool? Open { get; init; }

    public bool DefaultOpen { get; init; }

    public Callback<bool> OnOpenChange { get; init; }

    /// <summary>What the popup holds.</summary>
    public Slot Content { get; init; }

    /// <summary>The value the field shows; <see cref="Placeholder"/> while null.</summary>
    public TextValue Text { get; init; }

    public TextValue Placeholder { get; init; }

    /// <summary>A muted label before the field's value.</summary>
    public TextValue Sublabel { get; init; }

    /// <summary>Whether the field shows its turning chevron; true when null.</summary>
    public bool? HasArrow { get; init; }

    public FieldVariant Variant { get; init; }

    /// <summary>Where the popup opens against the field; <see cref="PlacementMode.BottomStart"/> by default.</summary>
    public PlacementMode? Placement { get; init; }

    /// <summary>The field's and the popup frame's rung; <see cref="ComponentSize.Md"/> by default.</summary>
    public ComponentSize? Size { get; init; }

    public Length Width { get; init; }

    /// <summary>The narrowest the popup gets, which is otherwise as wide as the field.</summary>
    public float PopupMinWidth { get; init; }

    public bool Disabled { get; init; }
}

/// <summary>A field that opens free content, a grid of tiles or a short form, in a popup where a
/// <see cref="Combobox{TItem}"/> would open a list. It shows <see cref="PickerFieldProps.Text"/>, else its placeholder,
/// and a click, Space or Enter on it toggles <see cref="PickerFieldProps.Open"/>, which reports through
/// <see cref="PickerFieldProps.OnOpenChange"/> and is the field's own when null. The popup is the shared floating frame,
/// padded as a block, as wide as the field or <see cref="PickerFieldProps.PopupMinWidth"/>; Escape or a press outside
/// closes it, and focus inside goes back to what had it. With no content, an open field only lights its border.</summary>
public sealed class PickerField : Component<PickerFieldProps>
{
    protected override void Render(Ui ui, in PickerFieldProps p)
    {
        var disclosure = ui.Model<Disclosure>();
        var open =
            disclosure.Bind(ui.State(p.DefaultOpen), p.Open, p.OnOpenChange) && !ui.IsDisabled;
        ui.Effect(disclosure, ui.IsDisabled, Disclosure.ShutWhenDisabled);
        var field = ui.Ref();
        ui.PickerBox(
            open: open,
            text: p.Text,
            placeholder: p.Placeholder,
            sublabel: p.Sublabel,
            hasArrow: p.HasArrow ?? true,
            variant: p.Variant,
            size: p.Size ?? ComponentSize.Md,
            width: p.Width,
            onClick: disclosure.Toggle,
            field: field
        );
        if (!open || p.Content.IsEmpty)
            return;
        using (
            ui.PickerDropdown(
                field: field,
                minWidth: p.PopupMinWidth,
                onDismiss: disclosure.Close,
                placement: p.Placement,
                closesOnBlur: false
            )
        )
        using (ui.OverlayFrame(size: p.Size, inset: OverlayInset.Block))
            p.Content.Render(ui);
    }
}
