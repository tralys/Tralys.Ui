using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Components;

/// <summary>How a <see cref="NumberInput"/> reads and shows its value.</summary>
public enum NumberMode : byte
{
    /// <summary>Whole numbers, grouped by thousands.</summary>
    Integer,

    /// <summary>Numbers with a fraction, shown to <see cref="NumberInputProps.DecimalPlaces"/>.</summary>
    Decimal,
}

/// <summary>What a number field tells its steppers: whether each can step.</summary>
internal readonly record struct NumberSteppers(bool CanDown, bool CanUp);

[FramePath]
internal static class NumberFieldParts
{
    internal const int MaxChars = 128;

    internal static readonly ContextKey<NumberSteppers> Steppers = new(
        "NumberSteppers",
        new NumberSteppers(true, true)
    );

    public static void NumberField<TModel, T, TProps>(
        this Ui ui,
        in TProps props,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
        where TModel : NumberFieldModel<T, TProps>, new()
        where T : struct, INumber<T>
        where TProps : struct, IEquatable<TProps> =>
        ui.Component<NumberField<TModel, T, TProps>, TProps>(props, default, key, file, line);
}

internal sealed class NumberField<TModel, T, TProps> : Component<TProps>
    where TModel : NumberFieldModel<T, TProps>, new()
    where T : struct, INumber<T>
    where TProps : struct, IEquatable<TProps>
{
    protected override void Render(Ui ui, in TProps p)
    {
        var model = ui.Model<TModel>();
        model.Bind(ui.Self(p), ui.Ref(), ui.Ref(), ui.State(0));
        var focused = ui.IsFocusWithin;
        ui.Effect(model, focused, static (m, focused, _) => m.FocusMoved(focused));
        var pad = ui.Density == Density.Touch && model.Padded;
        ref readonly var d = ref model.Data;
        using (
            ui.Box(
                direction: Direction.Column,
                width: model.Width,
                onKeyDown: model.Keys,
                nodeRef: d.Field
            )
        )
            ui.Input(
                model.Field with
                {
                    Text = model.Sync(ui),
                    OnEdit = model.Edit,
                    Kind =
                        pad ? TextInputKind.None
                        : model.Signed ? TextInputKind.SignedNumber
                        : TextInputKind.Number,
                    NodeRef = d.Text,
                }
            );
        if (!pad || !focused)
            return;
        using (ui.Positioner(anchor: d.Field, placement: PlacementMode.Right))
            ui.NumberPad(
                hasScales: model.Scales,
                hasStep: model.Steps,
                hasMax: model.PadMax < long.MaxValue,
                hasSign: model.PadMin < 0 && model.PadMax > 0,
                onKey: model.PadKey
            );
    }
}

/// <summary>The text, keys, pad and settling a <see cref="NumberInput"/> and a <see cref="MoneyInput"/> share. Each
/// edit is read from the field's text as it stands and the number it reads reported, the text standing as typed or
/// regrouped with the caret counted from its end, and the value echoing it leaves the text alone; the field settles as
/// the focus leaves, on Enter or on a step: then the text is read once more, the value it settles to is reported, and
/// the field shows that value again. Nothing is built as a string.</summary>
[FramePath]
internal abstract class NumberFieldModel<T, TProps> : UiModel<NumberFieldModel<T, TProps>.Values>
    where T : struct, INumber<T>
    where TProps : struct, IEquatable<TProps>
{
    internal readonly ObservableText Draft = new(pooled: true);
    char[]? _buffer;
    char[]? _synced;

    internal Handler<KeyEvent> Keys =>
        Handler<KeyEvent>.Of(this, static (m, ref e) => m.KeyDown(ref e));

    internal Callback<NumberPadKeyKind> PadKey =>
        Callback<NumberPadKeyKind>.Of(this, static (m, key) => m.Pad(key));

    internal Callback Edit => Callback.Of(this, static m => m.Typed());

    protected static CultureInfo Culture => CultureInfo.CurrentCulture;

    protected ref readonly TProps Props => ref Data.Host.Props;

    internal void Bind(Host<TProps> host, NodeRef own, NodeRef field, State<int> rewrites)
    {
        ref var d = ref Data;
        d.Host = host;
        d.Text = NodeRef.IsNone ? own : NodeRef;
        d.Field = field;
        d.Rewrites = rewrites;
    }

    internal abstract InputProps Field { get; }

    internal abstract Length Width { get; }

    internal abstract bool Padded { get; }

    internal abstract bool Signed { get; }

    internal virtual bool Scales => false;

    internal virtual bool Steps => false;

    protected abstract NodeRef NodeRef { get; }

    protected abstract bool ReadOnly { get; }

    protected abstract T Value { get; }

    protected abstract Callback<T> OnValueChange { get; }

    protected abstract Callback<T> OnSubmit { get; }

    /// <summary>The value the pad types, read saturated to a whole number.</summary>
    protected abstract long PadValue { get; }

    /// <summary>The field's largest whole value, <see cref="long.MaxValue"/> when it has no bound of its own.</summary>
    internal abstract long PadMax { get; }

    /// <summary>The field's smallest whole value.</summary>
    internal abstract long PadMin { get; }

    /// <summary>Reports the pad's value, which may lie between zero and the field's range, so a value typed digit by
    /// digit can pass outside it on the way.</summary>
    protected abstract void ReportPad(long value);

    protected abstract void Read(ReadOnlySpan<char> text, int trailing);

    /// <summary>Reads <paramref name="text"/> when <paramref name="edited"/>, else the value, settles it into the
    /// field's bounds and kind of number, and reports it if it differs from the value; what doesn't read as a number
    /// settles the value as it is.</summary>
    protected abstract void Settle(ReadOnlySpan<char> text, bool edited);

    /// <summary>Steps the value from <paramref name="text"/> when <paramref name="edited"/> and it reads, else from the
    /// value; false when the field doesn't step.</summary>
    protected virtual bool Step(
        ReadOnlySpan<char> text,
        bool edited,
        int direction,
        bool tenfold
    ) => false;

    /// <summary>Called by an effect as the focus comes into the field or leaves it.</summary>
    internal void FocusMoved(bool focused)
    {
        ref var d = ref Data;
        if (d.Focused == focused)
            return;
        d.Focused = focused;
        if (focused)
        {
            d.HasTyped = false;
            d.Negative = false;
            FocusArrived();
            return;
        }
        if (!ReadOnly)
            SettleText();
        FocusLeft();
    }

    protected virtual void FocusArrived() { }

    protected virtual void FocusLeft() { }

    internal void SettleText(bool caretToEnd = false)
    {
        StopEcho();
        var text = Draft.Span;
        Settle(text, Edited(text));
        Take(caretToEnd ? Index.End : null);
    }

    protected void Live(T value)
    {
        ref var d = ref Data;
        d.Echo = value;
        d.Typed = long.CreateSaturating(value);
        d.HasTyped = true;
        if (value != Value)
            OnValueChange.Invoke(value);
    }

    protected void Settled(T value)
    {
        Data.Settled = value;
        if (value != Value)
            OnValueChange.Invoke(value);
    }

    void Typed()
    {
        ref var d = ref Data;
        var minus = Culture.NumberFormat.NegativeSign;
        var text = Draft.Span;
        d.Typed = 0;
        d.HasTyped = text.SequenceEqual(minus);
        Read(text, text.Length - d.Text.EditedSelection().Caret);
        d.Negative = Draft.Span.Contains(minus, StringComparison.Ordinal);
    }

    internal ObservableText Sync(Ui ui)
    {
        ref var d = ref Data;
        var shown = Shown(ui).Span;
        var changed = !d.Synced || !shown.SequenceEqual(_synced.AsSpan(0, d.SyncedLength));
        if (changed)
        {
            SharedArrays<char>.Grow(ref _synced, shown.Length, 0);
            shown.CopyTo(_synced);
            d.SyncedLength = shown.Length;
            d.Synced = true;
        }
        if (d.Take)
        {
            d.Take = false;
            if (d.TakeCaret is { } caret)
                Draft.Set(shown, caret);
            else
                Draft.Set(shown);
            d.TakeCaret = null;
        }
        else if (changed)
            Draft.Set(shown);
        return Draft;
    }

    protected void Take(Index? caret)
    {
        ref var d = ref Data;
        d.Take = true;
        d.TakeCaret = caret;
        d.Rewrites.Value++;
    }

    protected bool Edited(ReadOnlySpan<char> text) =>
        !text.SequenceEqual(_buffer.AsSpan(0, Data.Shown));

    TextValue Shown(Ui ui)
    {
        ref var d = ref Data;
        if (d.Echoing && Value == d.Echo)
            return ui.Format($"{_buffer.AsSpan(0, d.Shown)}");
        d.Echoing = false;
        return Show(ui);
    }

    protected abstract TextValue Show(Ui ui);

    protected void Echo(ReadOnlySpan<char> typed)
    {
        ref var d = ref Data;
        d.Echoing = true;
        SharedArrays<char>.Grow(ref _buffer, typed.Length, 0);
        typed.CopyTo(_buffer);
        d.Shown = typed.Length;
    }

    protected void StopEcho()
    {
        ref var d = ref Data;
        if (!d.Echoing)
            return;
        d.Echoing = false;
        d.Rewrites.Value++;
    }

    protected void EchoGrouped(T value, ReadOnlySpan<char> typed, int trailing, bool blank = false)
    {
        ref var d = ref Data;
        d.Echoing = true;
        d.Shown = blank ? 0 : Format(value, NumberText.Grouped);
        var grouped = _buffer.AsSpan(0, d.Shown);
        if (!typed.SequenceEqual(grouped))
            Draft.Set(grouped, ^trailing);
    }

    protected TextValue Empty()
    {
        Data.Shown = 0;
        return "";
    }

    /// <summary>The field's text for <paramref name="value"/> in <paramref name="format"/>, through a buffer that grows
    /// to hold it.</summary>
    protected TextValue Write(Ui ui, T value, scoped ReadOnlySpan<char> format)
    {
        var shown = Data.Shown = Format(value, format);
        return ui.Format($"{_buffer.AsSpan(0, shown)}");
    }

    int Format(T value, scoped ReadOnlySpan<char> format)
    {
        SharedArrays<char>.Grow(ref _buffer, NumberFieldParts.MaxChars, 0);
        int written;
        while (!value.TryFormat(_buffer, out written, format, Culture))
            SharedArrays<char>.Grow(ref _buffer, _buffer.Length * 2, 0);
        return written;
    }

    void KeyDown(ref KeyEvent e)
    {
        if (
            (e.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Gui)) != 0
            || ReadOnly
        )
            return;
        if (e.Key == Key.Enter)
        {
            SettleText(caretToEnd: true);
            if (Submit())
                e.Take();
            return;
        }
        if (e.Key is not (Key.Up or Key.Down))
            return;
        StopEcho();
        var tenfold = (e.Modifiers & ModifierKeys.Shift) != 0;
        var text = Draft.Span;
        if (Step(text, Edited(text), e.Key == Key.Up ? 1 : -1, tenfold))
        {
            Take(Index.End);
            e.Take();
        }
    }

    bool Submit()
    {
        var submit = OnSubmit;
        if (submit.IsEmpty)
            return false;
        submit.Invoke(Data.Settled);
        return true;
    }

    void Pad(NumberPadKeyKind key)
    {
        if (key == NumberPadKeyKind.Done)
        {
            Data.Text.Node?.View?.ClearFocus();
            return;
        }
        if (ReadOnly)
            return;
        StopEcho();
        ref var d = ref Data;
        if (key is NumberPadKeyKind.Down or NumberPadKeyKind.Up)
        {
            var text = Draft.Span;
            if (!Step(text, Edited(text), key == NumberPadKeyKind.Up ? 1 : -1, tenfold: false))
                return;
            d.Typed = long.CreateSaturating(d.Settled);
            d.HasTyped = true;
            d.Negative = false;
            Take(Index.End);
            return;
        }
        d.Typed = NumberPad.Apply(
            key,
            d.HasTyped ? d.Typed : PadValue,
            ref d.Negative,
            PadMin,
            PadMax
        );
        d.HasTyped = true;
        ReportPad(d.Typed);
        if (d.Typed == 0 && d.Negative)
        {
            d.Echo = T.Zero;
            Echo(Culture.NumberFormat.NegativeSign);
        }
        Take(Index.End);
    }

    protected override void Reset()
    {
        SharedArrays<char>.Release(ref _buffer);
        SharedArrays<char>.Release(ref _synced);
        Draft.Release();
    }

    [FramePath]
    internal static T Clamp(T value, T min, T max) => T.Max(min, T.Min(value, max));

    internal struct Values
    {
        public Host<TProps> Host;
        public NodeRef Text;
        public NodeRef Field;
        public State<int> Rewrites;
        public int Shown;
        public int SyncedLength;
        public bool Synced;
        public bool Take;
        public Index? TakeCaret;
        public bool Echoing;
        public bool Focused;
        public long Typed;
        public bool HasTyped;
        public bool Negative;
        public T Settled;
        public T Echo;
        public T? Committed;
        public bool Shift;
    }
}

internal readonly record struct NumberStepperProps
{
    public bool Up { get; init; }

    public bool Disabled { get; init; }

    public Callback OnStep { get; init; }

    public Handler<PointerEvent> OnPress { get; init; }
}

/// <summary>A number field's − or + button: a ghost secondary icon button at the extra-small rung that never takes
/// the focus, disabled once the value reaches its bound.</summary>
internal sealed class NumberStepper : Component<NumberStepperProps>
{
    protected override void Render(Ui ui, in NumberStepperProps p)
    {
        var t = ui.Theme;
        var m = t.Metrics(ComponentSize.Xs);
        var off = ui.IsDisabled;
        var look = ui.Animated(
            t.Palette(ColorScheme.Secondary, ComponentVariant.Ghost, ui.ComponentState)
        );
        using (
            ui.Box(
                align: Align.Center,
                justify: Justify.Center,
                width: m.Height,
                height: m.Height,
                background: look.Background,
                border: new Border(1f, look.Border),
                radius: t.Radius(RadiusToken.Md),
                opacity: off ? 0.5f : null,
                cursor: Cursors.Hand,
                focusable: false,
                onClick: p.OnStep,
                onPointerDown: p.OnPress
            )
        )
            ui.Icon(
                glyph: IconGlyph.Of(p.Up ? IconRole.Plus : IconRole.Minus),
                size: m.IconSize,
                color: look.Foreground
            );
    }
}

[FramePath]
internal static class NumberText
{
    internal const string Grouped = "N0";

    internal static bool TryParse(
        ReadOnlySpan<char> text,
        bool integer,
        string? format,
        out double result
    )
    {
        var culture = CultureInfo.CurrentCulture;
        if (format is null)
        {
            var style = integer
                ? NumberStyles.Integer | NumberStyles.AllowThousands
                : NumberStyles.Number;
            return double.TryParse(text, style, culture, out result) && double.IsFinite(result);
        }
        Span<char> sample = stackalloc char[NumberFieldParts.MaxChars];
        if (1.0.TryFormat(sample, out var written, format, culture))
            text = WithoutAffixes(text, sample[..written]);
        if (
            !double.TryParse(
                text,
                integer
                    ? NumberStyles.Integer | NumberStyles.AllowThousands
                    : NumberStyles.Any & ~NumberStyles.AllowExponent,
                culture,
                out result
            )
        )
            return false;
        var scale = Scale(format);
        var ten = Math.Pow(10.0, Math.Abs(scale));
        result = scale > 0 ? result / ten : result * ten;
        return double.IsFinite(result);
    }

    internal static int Places(double value)
    {
        var places = 0;
        while (places < 15 && Math.Round(value, places) != value)
            places++;
        return places;
    }

    static ReadOnlySpan<char> WithoutAffixes(
        ReadOnlySpan<char> text,
        scoped ReadOnlySpan<char> sample
    )
    {
        var first = 0;
        while (first < sample.Length && !char.IsAsciiDigit(sample[first]))
            first++;
        if (first == sample.Length)
            return text;
        var last = sample.Length - 1;
        while (!char.IsAsciiDigit(sample[last]))
            last--;
        var prefix = sample[..first].Trim();
        var suffix = sample[(last + 1)..].Trim();
        text = text.Trim();
        if (!prefix.IsEmpty && text.StartsWith(prefix))
            text = text[prefix.Length..];
        if (!suffix.IsEmpty && text.EndsWith(suffix))
            text = text[..^suffix.Length];
        return text;
    }

    static int Scale(ReadOnlySpan<char> format)
    {
        if (format.Length > 0 && char.IsAsciiLetter(format[0]) && AllDigits(format[1..]))
            return format[0] is 'P' or 'p' ? 2 : 0;
        var scale = 0;
        var digits = 0;
        var point = -1;
        var commasAt = -1;
        var commas = 0;
        var quote = '\0';
        for (var i = 0; i < format.Length; i++)
        {
            var c = format[i];
            if (quote != '\0')
            {
                if (c == quote)
                    quote = '\0';
                continue;
            }
            if (c == ';')
                break;
            switch (c)
            {
                case '\\':
                    i++;
                    break;
                case '\'' or '"':
                    quote = c;
                    break;
                case '0' or '#':
                    digits++;
                    break;
                case '.' when point < 0:
                    point = digits;
                    break;
                case ',' when digits > 0 && point < 0:
                    if (commasAt != digits)
                    {
                        commasAt = digits;
                        commas = 0;
                    }
                    commas++;
                    break;
                case '%':
                    scale += 2;
                    break;
                case '‰':
                    scale += 3;
                    break;
            }
        }
        return commasAt == (point < 0 ? digits : point) ? scale - 3 * commas : scale;
    }

    static bool AllDigits(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (!char.IsAsciiDigit(c))
                return false;
        }
        return true;
    }
}
