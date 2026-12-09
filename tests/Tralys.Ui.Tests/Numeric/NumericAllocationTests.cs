using System.Diagnostics.Tracing;
using System.Globalization;
using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

public sealed class NumericAllocationTests
{
    static readonly string[] Digits = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0"];

    [Test]
    public async Task Typing_a_digit_a_frame_into_a_number_input_reporting_and_regrouping_each_past_its_undo_cap_allocates_nothing()
    {
        var owner = new FieldOwner<double>();
        using var driver = owner.Render(
            5.0,
            static (ui, o) =>
                ui.NumberInput(
                    value: o.Shown,
                    onValueChange: o.Value.Setter,
                    width: 200,
                    id: "field"
                )
        );
        driver.Focus(driver.TextOf());
        var typing = new Counter();
        for (var i = 0; i < 1000; i++)
            TypeDigit(driver, typing);

        var bytes = driver.WorstFrameBytes(typing, TypeDigit);
        driver.Press(Key.A, ModifierKeys.Control);
        driver.Type("1234");

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert
            .That(driver.Shown())
            .IsEqualTo(1234.ToString("N0", CultureInfo.CurrentCulture));
    }

    [Test]
    public async Task Typing_a_digit_or_a_letter_it_refuses_alone_or_between_an_undo_and_its_redo_a_frame_into_a_money_input_reporting_and_regrouping_each_allocates_nothing()
    {
        var owner = new FieldOwner<long>();
        using var driver = owner.Render(
            5,
            static (ui, o) =>
                ui.MoneyInput(
                    value: o.Shown,
                    onValueChange: o.Value.Setter,
                    width: 200,
                    id: "field"
                )
        );
        driver.Focus(driver.TextOf());
        var typing = new Counter();
        for (var i = 0; i < 1000; i++)
            TypeDigitOrLetter(driver, typing);

        var bytes = driver.WorstFrameBytes(typing, TypeDigitOrLetter);
        driver.Press(Key.A, ModifierKeys.Control);
        driver.Type("1234");

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert
            .That(driver.Shown())
            .IsEqualTo(1234L.ToString("N0", CultureInfo.CurrentCulture));
    }

    [Test]
    public async Task Typing_a_negative_amount_a_key_a_frame_into_a_money_input_below_zero_allocates_nothing()
    {
        var owner = new FieldOwner<long> { Min = -1_000_000_000 };
        using var driver = owner.Render(
            0,
            static (ui, o) =>
                ui.MoneyInput(
                    value: o.Shown,
                    onValueChange: o.Value.Setter,
                    min: o.Min,
                    width: 200,
                    id: "field"
                )
        );
        driver.Focus(driver.TextOf());
        var typing = new Counter();
        for (var i = 0; i < 1000; i++)
            TypeSigned(driver, typing);

        var bytes = driver.WorstFrameBytes(typing, TypeSigned);
        driver.Press(Key.A, ModifierKeys.Control);
        driver.Type("-");
        driver.Type("1234");

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(owner.Value.Value).IsEqualTo(-1234L);
    }

    static void TypeSigned(UiDriver d, Counter c)
    {
        switch (c.Value++ % 8)
        {
            case 0:
                d.Press(Key.A, ModifierKeys.Control, settle: false);
                d.Press(Key.BackSpace, settle: false);
                break;
            case 1:
                d.Type("-", settle: false);
                break;
            default:
                d.Type(Digits[c.Value % Digits.Length], settle: false);
                break;
        }
        d.Frame();
    }

    static void TypeDigit(UiDriver d, Counter c)
    {
        if (c.Value++ % 8 == 0)
        {
            d.Press(Key.A, ModifierKeys.Control, settle: false);
            d.Press(Key.BackSpace, settle: false);
        }
        else
            d.Type(Digits[c.Value % Digits.Length], settle: false);
        d.Frame();
    }

    static void TypeDigitOrLetter(UiDriver d, Counter c)
    {
        if (c.Value % 3 != 0)
        {
            TypeDigit(d, c);
            return;
        }
        var redone = c.Value++ % 2 == 0;
        if (redone)
            d.Press(Key.Z, ModifierKeys.Control, settle: false);
        d.Type("x", settle: false);
        if (redone)
            d.Press(Key.Z, ModifierKeys.Control | ModifierKeys.Shift, settle: false);
        d.Frame();
    }

    [Test]
    public async Task A_number_input_given_a_value_too_long_for_its_buffer_every_frame_allocates_nothing()
    {
        var value = new Boxed<double[]>([1e120]);
        using var driver = UiDriver.Render(ui =>
            ui.NumberInput(value: value.Value[0], width: 200, id: "field")
        );

        var bytes = driver.WorstFrameBytes(
            value,
            static (d, v) =>
            {
                v.Value[0] = v.Value[0] == 1e120 ? 2e120 : 1e120;
                d.Rerender();
                d.Frame();
            }
        );

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(driver.Shown().Length).IsGreaterThan(128);
    }

    [Test]
    [NotInParallel]
    public async Task A_number_input_shown_again_with_a_value_whose_text_runs_past_net_s_stack_buffer_rents_nothing_from_the_array_pool()
    {
        var value = 1e120;
        using var driver = UiDriver.Render(ui =>
            ui.NumberInput(value: value, width: 200, id: "field")
        );
        using var rents = new PoolRents();

        for (var i = 0; i < 4; i++)
        {
            value = value == 1e120 ? 2e120 : 1e120;
            driver.Rerender();
            driver.Frame();
        }

        await Assert.That(rents.Count).IsEqualTo(0);
        await Assert.That(driver.Shown().Length).IsGreaterThan(128);
    }

    sealed class PoolRents : EventListener
    {
        readonly int _thread = Environment.CurrentManagedThreadId;
        int _count;

        public int Count => Volatile.Read(ref _count);

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "System.Buffers.ArrayPoolEventSource")
                EnableEvents(source, EventLevel.Verbose);
        }

        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            if (e.EventName == "BufferRented" && Environment.CurrentManagedThreadId == _thread)
                Interlocked.Increment(ref _count);
        }
    }

    [Test]
    public async Task A_pad_key_tapped_a_frame_under_touch_allocates_nothing()
    {
        var owner = new FieldOwner<double> { Min = -999_999, Max = 999_999 };
        using var driver = owner.Render(
            0.0,
            static (ui, o) =>
                ui.NumberInput(
                    value: o.Shown,
                    onValueChange: o.Value.Setter,
                    min: o.Min,
                    max: o.Max,
                    width: 200,
                    id: "field"
                ),
            Density.Touch
        );
        driver.Tap(driver.TextOf());
        var keys = new PadTaps([
            Pads.Key(driver, NumberPadKeyKind.Clear),
            Pads.Key(driver, NumberPadKeyKind.Negate),
            Pads.Key(driver, NumberPadKeyKind.Digit1),
            Pads.Key(driver, NumberPadKeyKind.Digit2),
            Pads.Key(driver, NumberPadKeyKind.Negate),
            Pads.Key(driver, NumberPadKeyKind.Digit3),
            Pads.Key(driver, NumberPadKeyKind.Up),
            Pads.Key(driver, NumberPadKeyKind.Back),
        ]);

        var bytes = driver.WorstFrameBytes(keys, PadTaps.Frame);

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(driver.All<NumberPad>().Count).IsEqualTo(1);
    }

    sealed class PadTaps(Node[] keys)
    {
        readonly Node[] _keys = keys;
        int _tick;

        public static void Frame(UiDriver d, PadTaps t)
        {
            d.Tap(t._keys[t._tick++ % t._keys.Length], settle: false);
            d.Frame();
        }
    }

    [Test]
    public async Task A_slider_fields_thumb_dragged_back_and_forth_a_step_a_frame_allocates_nothing()
    {
        var owner = new FieldOwner<double>();
        using var driver = owner.Render(
            0.0,
            static (ui, o) =>
                ui.SliderField(label: "Volume", value: o.Shown, onValueChange: o.Value.Setter),
            width: 360f
        );
        var drag = new Dragging(driver.Hold(Sliders.Thumb(driver)));

        var bytes = driver.WorstFrameBytes(drag, Dragging.Frame);
        drag.Held.Release();

        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(owner.Value.Peek).IsGreaterThan(0.0);
    }

    sealed class Dragging(HeldPointer held)
    {
        public readonly HeldPointer Held = held;
        int _tick;

        public static void Frame(UiDriver d, Dragging g)
        {
            var step = g._tick++ % 18 < 9 ? 9f : -9f;
            g.Held.MoveBy(new Vector2(step, 0f), settle: false);
            d.Frame();
        }
    }
}
