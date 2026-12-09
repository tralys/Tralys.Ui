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
        d.Shown = blank ? 0 : Format(value, 0);
        var grouped = _buffer.AsSpan(0, d.Shown);
        if (!typed.SequenceEqual(grouped))
            Draft.Set(grouped, ^trailing);
    }

    protected TextValue Empty()
    {
        Data.Shown = 0;
        return "";
    }

    protected TextValue Write(Ui ui, T value, int places)
    {
        var shown = Data.Shown = Format(value, places);
        return ui.Format($"{_buffer.AsSpan(0, shown)}");
    }

    /// <summary>The field's text for <paramref name="value"/> in <paramref name="format"/>, through a buffer that grows
    /// to hold it.</summary>
    protected TextValue Write(Ui ui, T value, scoped ReadOnlySpan<char> format)
    {
        var shown = Data.Shown = Format(value, format);
        return ui.Format($"{_buffer.AsSpan(0, shown)}");
    }

    int Format(T value, int places)
    {
        var info = Culture.NumberFormat;
        return typeof(T) == typeof(long)
            ? NumberText.Write(ref _buffer, long.CreateTruncating(value), places, info)
            : NumberText.Write(ref _buffer, double.CreateTruncating(value), places, info);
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

    internal override void LetGo()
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
    const int WholeRoom = 9 * 35;
    const int MaxPlaces = 99;
    const int Limbs = 34;
    const uint Billion = 1_000_000_000;

    [ThreadStatic]
    static NumberFormatInfo? t_sizesOf;

    [ThreadStatic]
    static int[]? t_sizes;

    internal static int Write(ref char[]? buffer, double value, int places, NumberFormatInfo info)
    {
        if (double.IsNaN(value))
            return Copy(ref buffer, info.NaNSymbol);
        if (double.IsInfinity(value))
            return Copy(
                ref buffer,
                value > 0.0 ? info.PositiveInfinitySymbol : info.NegativeInfinitySymbol
            );
        var bits = BitConverter.DoubleToUInt64Bits(value);
        var biased = (int)(bits >> 52) & 0x7FF;
        var mantissa = bits & 0xF_FFFF_FFFF_FFFF;
        if (biased == 0)
            biased = 1;
        else
            mantissa |= 1UL << 52;
        return Write(ref buffer, double.IsNegative(value), mantissa, biased - 1075, places, info);
    }

    internal static int Write(ref char[]? buffer, long value, int places, NumberFormatInfo info) =>
        Write(
            ref buffer,
            value < 0,
            value < 0 ? (ulong)-(value + 1) + 1 : (ulong)value,
            0,
            places,
            info
        );

    static int Write(
        ref char[]? buffer,
        bool negative,
        ulong mantissa,
        int exponent,
        int places,
        NumberFormatInfo info
    )
    {
        if (mantissa != 0)
        {
            var zeros = BitOperations.TrailingZeroCount(mantissa);
            mantissa >>= zeros;
            exponent += zeros;
        }
        var fraction = 0UL;
        var bits = 0;
        if (exponent < 0)
        {
            bits = -exponent;
            fraction = bits >= 64 ? mantissa : mantissa & ((1UL << bits) - 1);
            mantissa = bits >= 64 ? 0 : mantissa >> bits;
            exponent = 0;
        }
        Span<byte> digits = stackalloc byte[1 + WholeRoom + MaxPlaces];
        Span<uint> limbs = stackalloc uint[Limbs];
        var whole = Whole(mantissa, exponent, limbs, digits.Slice(1, WholeRoom));
        var end = 1 + whole + places;
        var fractionDigits = digits[(1 + whole)..end];
        fractionDigits.Clear();
        if (fraction != 0)
        {
            var half = Fraction(fraction, bits, limbs, fractionDigits);
            if (half > 0 || (half == 0 && (digits[end - 1] & 1) != 0))
            {
                var i = end - 1;
                while (digits[i] == 9)
                    digits[i--] = 0;
                digits[i]++;
            }
        }
        var first = digits[0] == 0 ? 1 : 0;
        return Layout(ref buffer, negative, digits[first..end], end - places - first, places, info);
    }

    static int Whole(ulong value, int exponent, Span<uint> limbs, Span<byte> digits)
    {
        var length = (exponent >> 5) + 3;
        var shifted = (UInt128)value << (exponent & 31);
        limbs[..length].Clear();
        limbs[length - 3] = (uint)shifted;
        limbs[length - 2] = (uint)(shifted >> 32);
        limbs[length - 1] = (uint)(shifted >> 64);
        var at = digits.Length;
        while (true)
        {
            while (length > 0 && limbs[length - 1] == 0)
                length--;
            if (length == 0)
                break;
            var rest = 0UL;
            for (var i = length - 1; i >= 0; i--)
            {
                var current = (rest << 32) | limbs[i];
                var quotient = current / Billion;
                limbs[i] = (uint)quotient;
                rest = current - quotient * Billion;
            }
            for (var i = 0; i < 9; i++)
            {
                digits[--at] = (byte)(rest % 10);
                rest /= 10;
            }
        }
        while (at < digits.Length - 1 && digits[at] == 0)
            at++;
        if (at == digits.Length)
            digits[--at] = 0;
        digits[at..].CopyTo(digits);
        return digits.Length - at;
    }

    static int Fraction(ulong fraction, int bits, Span<uint> limbs, Span<byte> digits)
    {
        var count = (bits + 31) >> 5;
        var top = limbs[..count];
        var shifted = (UInt128)fraction << (32 * count - bits);
        for (var i = 0; i < count; i++)
        {
            top[i] = (uint)shifted;
            shifted >>= 32;
        }
        foreach (ref var digit in digits)
        {
            var carry = 0UL;
            for (var i = 0; i < count; i++)
            {
                var product = top[i] * 10UL + carry;
                top[i] = (uint)product;
                carry = product >> 32;
            }
            digit = (byte)carry;
        }
        var high = top[^1];
        if (high != 0x8000_0000)
            return high > 0x8000_0000 ? 1 : -1;
        return top[..^1].ContainsAnyExcept(0u) ? 1 : 0;
    }

    static int Layout(
        ref char[]? buffer,
        bool negative,
        ReadOnlySpan<byte> digits,
        int whole,
        int places,
        NumberFormatInfo info
    )
    {
        var sizes = GroupSizes(info);
        var group = info.NumberGroupSeparator;
        var point = info.NumberDecimalSeparator;
        var minus = info.NegativeSign;
        var pattern = negative ? info.NumberNegativePattern : -1;
        var before = pattern switch
        {
            0 => 1,
            1 => minus.Length,
            2 => minus.Length + 1,
            _ => 0,
        };
        var after = pattern switch
        {
            0 => 1,
            3 => minus.Length,
            4 => minus.Length + 1,
            _ => 0,
        };
        var grouped = whole + Separators(whole, sizes) * group.Length;
        var length = before + grouped + (places > 0 ? point.Length + places : 0) + after;
        SharedArrays<char>.Grow(ref buffer, length, 0);
        var text = buffer.AsSpan(0, length);
        switch (pattern)
        {
            case 0:
                text[0] = '(';
                text[^1] = ')';
                break;
            case 1:
                minus.CopyTo(text);
                break;
            case 2:
                minus.CopyTo(text);
                text[minus.Length] = ' ';
                break;
            case 3:
                minus.CopyTo(text[^minus.Length..]);
                break;
            case 4:
                text[^(minus.Length + 1)] = ' ';
                minus.CopyTo(text[^minus.Length..]);
                break;
        }
        var at = before + grouped;
        var size = sizes.Length == 0 ? 0 : sizes[0];
        var index = 0;
        var run = 0;
        for (var i = whole - 1; i >= 0; i--)
        {
            text[--at] = (char)('0' + digits[i]);
            if (size == 0 || ++run < size || i == 0)
                continue;
            at -= group.Length;
            group.CopyTo(text[at..]);
            if (index < sizes.Length - 1)
                size = sizes[++index];
            run = 0;
        }
        if (places == 0)
            return length;
        at = before + grouped;
        point.CopyTo(text[at..]);
        at += point.Length;
        foreach (var digit in digits[whole..])
            text[at++] = (char)('0' + digit);
        return length;
    }

    static int Separators(int whole, int[] sizes)
    {
        var count = 0;
        var index = 0;
        var size = sizes.Length == 0 ? 0 : sizes[0];
        for (var left = whole - size; size > 0 && left > 0; left -= size)
        {
            count++;
            if (index < sizes.Length - 1)
                size = sizes[++index];
        }
        return count;
    }

    static int[] GroupSizes(NumberFormatInfo info)
    {
        if (t_sizes is not { } sizes || !ReferenceEquals(t_sizesOf, info))
        {
            // NumberGroupSizes clones its array on every read.
            sizes = t_sizes = info.NumberGroupSizes;
            t_sizesOf = info;
        }
        return sizes;
    }

    static int Copy(ref char[]? buffer, string text)
    {
        SharedArrays<char>.Grow(ref buffer, text.Length, 0);
        text.CopyTo(buffer);
        return text.Length;
    }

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
