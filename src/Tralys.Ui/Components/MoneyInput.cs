using System.Globalization;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

public readonly record struct MoneyInputProps
{
    public long Value { get; init; }

    /// <summary>Reports the amount each edit reads, unsettled, and the amount the field settles to: as the focus leaves
    /// it, on Enter or a pad key.</summary>
    public Callback<long> OnValueChange { get; init; }

    public long Min { get; init; }

    /// <summary>The largest amount it settles to: <see cref="long.MaxValue"/> by default; one below
    /// <see cref="Min"/> counts as it.</summary>
    public long? Max { get; init; }

    public TextValue Placeholder { get; init; }

    public bool ReadOnly { get; init; }

    public bool Invalid { get; init; }

    public FieldVariant Variant { get; init; }

    public ComponentSize? Size { get; init; }

    public Length Width { get; init; }

    public Length Height { get; init; }

    public TextAlign TextAlign { get; init; }

    public bool Disabled { get; init; }

    public bool AutoFocus { get; init; }

    /// <summary>The field Enter moves the focus to, when it can take it, in place of submitting.</summary>
    public NodeRef Next { get; init; }

    /// <summary>Bound to its text, the node that takes the focus.</summary>
    public NodeRef NodeRef { get; init; }

    /// <summary>Runs on Enter with the amount the field settled to.</summary>
    public Callback<long> OnSubmit { get; init; }
}

/// <summary>An <see cref="Input"/> for a whole amount of money, <see cref="MoneyInputProps.Value"/>, grouped by
/// thousands and raising the number soft keyboard. Each edit reports the amount the text reads, a sign dropped and an
/// emptied field reading as zero, and regroups it as it is typed, the caret keeping its place from the end; what
/// doesn't read as a number puts the amount back. As the focus leaves or on Enter the amount settles within its range,
/// is reported and shows again. Zero shows empty. Under touch density it raises no soft keyboard and
/// opens a <see cref="NumberPad"/> with K, M and B beside it while it holds the focus.</summary>
public sealed class MoneyInput : Component<MoneyInputProps>
{
    protected override void Render(Ui ui, in MoneyInputProps p)
    {
        var model = ui.Model<MoneyInputModel>();
        var own = ui.Ref();
        model.Bind(ui.Self(p), p.NodeRef.IsNone ? own : p.NodeRef, ui.Ref(), ui.State(0));
        var focused = ui.IsFocusWithin;
        ui.Effect(model, focused, static (m, focused, _) => m.FocusMoved(focused));
        var pad = ui.Density == Density.Touch && !p.ReadOnly;
        ui.NumberField(
            model: model,
            input: new InputProps
            {
                Text = model.Draft,
                Placeholder = p.Placeholder,
                ReadOnly = p.ReadOnly,
                Invalid = p.Invalid,
                Variant = p.Variant,
                Size = p.Size,
                Height = p.Height,
                TextAlign = p.TextAlign,
                AutoFocus = p.AutoFocus,
                Next = p.Next,
            },
            width: p.Width,
            pad: pad
        );
        if (pad && focused)
            ui.NumberFieldPad(model: model, scales: true);
    }
}

[FramePath]
internal sealed class MoneyInputModel : NumberFieldModel<long, MoneyInputProps>
{
    protected override bool ReadOnly => Props.ReadOnly;

    protected override long Value => Props.Value;

    protected override Callback<long> OnValueChange => Props.OnValueChange;

    protected override Callback<long> OnSubmit => Props.OnSubmit;

    protected override long PadValue => Props.Value;

    internal override long PadMax => Props.Max ?? long.MaxValue;

    internal override long PadStep => 0;

    protected override TextValue Show(Ui ui)
    {
        var value = Props.Value;
        return value == 0 ? Empty() : Write(ui, value, NumberText.Grouped);
    }

    protected override void Read(ReadOnlySpan<char> text, int trailing)
    {
        var amount = Props.Value;
        if (text.IsEmpty)
            amount = 0;
        else if (long.TryParse(text, NumberStyles.Any, Culture, out var parsed))
            amount = Unsigned(parsed);
        Live(amount);
        EchoGrouped(amount, text, trailing, blank: amount == 0);
    }

    static long Unsigned(long amount) => amount == long.MinValue ? long.MaxValue : Math.Abs(amount);

    protected override void ReportPad(long value)
    {
        if (value != Props.Value)
            Props.OnValueChange.Invoke(value);
    }

    protected override void Settle(ReadOnlySpan<char> text, bool edited)
    {
        ref readonly var p = ref Props;
        var amount = p.Value;
        if (edited && text.IsEmpty)
            amount = 0;
        else if (edited && long.TryParse(text, NumberStyles.Any, Culture, out var parsed))
            amount = Unsigned(parsed);
        Settled(Clamp(amount, p.Min, p.Max ?? long.MaxValue));
    }
}
