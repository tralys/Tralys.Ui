using System.Globalization;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;
using TUnit.Assertions.Enums;

namespace Tralys.Ui.Tests;

public sealed class NumberPadTests
{
    [Test]
    public async Task Its_keys_clear_append_step_within_bounds_and_drop_a_digit_reporting_each_and_its_tick_lets_the_focus_go()
    {
        var owner = new FieldOwner<double> { Max = 500 };
        using var driver = owner.Render(
            7.0,
            static (ui, o) =>
                ui.NumberInput(
                    value: o.Shown,
                    onValueChange: o.Set,
                    max: o.Max,
                    width: 200,
                    id: "field"
                ),
            Density.Touch
        );
        driver.Tap(driver.TextOf());

        foreach (
            var key in (NumberPadKeyKind[])
                [
                    NumberPadKeyKind.Clear,
                    NumberPadKeyKind.Down,
                    NumberPadKeyKind.Digit4,
                    NumberPadKeyKind.Digit2,
                    NumberPadKeyKind.Up,
                    NumberPadKeyKind.Back,
                    NumberPadKeyKind.Digit9,
                    NumberPadKeyKind.Digit9,
                ]
        )
            driver.Tap(Pads.Key(driver, key));
        var open = (driver.All<NumberPad>().Count, driver.Focused == driver.TextOf());
        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Done));

        await Assert.That(owner.Reports).IsEquivalentTo([0.0, 4.0, 42.0, 43.0, 4.0, 49.0, 499.0]);
        await Assert.That(open).IsEqualTo((1, true));
        await Assert.That(driver.Focused).IsNull();
        await Assert.That(driver.All<NumberPad>().Count).IsEqualTo(0);
    }

    [Test]
    public async Task Digits_append_to_what_the_pad_typed_not_to_a_value_the_app_clamped_and_a_step_stays_within_bounds()
    {
        var owner = new FieldOwner<double> { Min = 85, Max = 90 };
        using var driver = owner.Render(
            85.0,
            static (ui, o) =>
                ui.NumberInput(
                    value: o.Shown,
                    onValueChange: Callback<double>.Of(
                        o,
                        static (o, v) =>
                        {
                            o.Reports.Add(v);
                            if (o.Max is not { } max)
                                throw new InvalidOperationException("Clamping needs a maximum.");
                            o.Value.Value = Math.Clamp(v, o.Min, max);
                        }
                    ),
                    max: o.Max,
                    width: 200,
                    id: "field"
                ),
            Density.Touch
        );
        driver.Tap(driver.TextOf());

        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Clear));
        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Digit8));
        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Digit8));
        var typed = owner.Value.Peek;
        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Digit7));

        await Assert.That(typed).IsEqualTo(88.0);
        await Assert.That(owner.Reports).IsEquivalentTo([0.0, 8.0, 88.0, 90.0]);
    }

    [Test]
    public async Task A_value_past_a_whole_numbers_range_stays_as_a_step_cannot_move_it()
    {
        var owner = new FieldOwner<double>();
        using var driver = owner.Render(
            1e30,
            static (ui, o) =>
                ui.NumberInput(value: o.Shown, onValueChange: o.Set, width: 200, id: "field"),
            Density.Touch
        );
        driver.Tap(driver.TextOf());

        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Up));

        await Assert.That(owner.Reports).IsEmpty();
        await Assert.That(owner.Value.Peek).IsEqualTo(1e30);
    }

    [Test]
    public async Task A_signed_fields_pad_flips_the_sign_and_lengthens_a_negative_amount_within_its_bounds()
    {
        var owner = new FieldOwner<long> { Min = -1_000, Max = 500 };
        using var driver = owner.Render(
            0,
            static (ui, o) =>
                ui.MoneyInput(
                    value: o.Shown,
                    onValueChange: o.Set,
                    min: o.Min,
                    max: o.Max,
                    width: 200,
                    id: "field"
                ),
            Density.Touch
        );
        driver.Tap(driver.TextOf());

        foreach (
            var key in (NumberPadKeyKind[])
                [
                    NumberPadKeyKind.Digit4,
                    NumberPadKeyKind.Negate,
                    NumberPadKeyKind.Digit2,
                    NumberPadKeyKind.K,
                    NumberPadKeyKind.Negate,
                    NumberPadKeyKind.Back,
                ]
        )
            driver.Tap(Pads.Key(driver, key));

        await Assert
            .That(owner.Reports)
            .IsEquivalentTo([4L, -4L, -42L, -1_000L, 500L, 50L], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Sign_on_an_empty_field_shows_a_minus_the_next_digit_types_negative_and_a_second_sign_or_the_back_key_drops_it()
    {
        var owner = new FieldOwner<double> { Min = -1_000, Max = 1_000 };
        using var driver = owner.Render(
            0.0,
            static (ui, o) =>
                ui.NumberInput(
                    value: o.Shown,
                    onValueChange: o.Set,
                    min: o.Min,
                    max: o.Max,
                    width: 200,
                    id: "field"
                ),
            Density.Touch
        );
        driver.Tap(driver.TextOf());

        var shown = new List<string>();
        foreach (
            var key in (NumberPadKeyKind[])
                [
                    NumberPadKeyKind.Negate,
                    NumberPadKeyKind.Negate,
                    NumberPadKeyKind.Negate,
                    NumberPadKeyKind.Digit4,
                    NumberPadKeyKind.Back,
                    NumberPadKeyKind.Back,
                    NumberPadKeyKind.Digit2,
                ]
        )
        {
            driver.Tap(Pads.Key(driver, key));
            shown.Add(driver.Shown());
        }

        var culture = CultureInfo.CurrentCulture;
        var minus = culture.NumberFormat.NegativeSign;
        await Assert
            .That(shown)
            .IsEquivalentTo(
                [minus, "", minus, (-4.0).ToString("N0", culture), minus, "", "2"],
                CollectionOrdering.Matching
            );
        await Assert
            .That(owner.Reports)
            .IsEquivalentTo([-4.0, 0.0, 2.0], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_field_with_nothing_above_zero_types_its_digits_negative_takes_its_own_bound_for_max_and_shows_no_sign()
    {
        var owner = new FieldOwner<double> { Min = -500, Max = -10 };
        using var driver = owner.Render(
            -10.0,
            static (ui, o) =>
                ui.NumberInput(
                    value: o.Shown,
                    onValueChange: o.Set,
                    min: o.Min,
                    max: o.Max,
                    width: 200,
                    id: "field"
                ),
            Density.Touch
        );
        driver.Tap(driver.TextOf());
        var keys = Pads.Shown(driver);

        foreach (
            var key in (NumberPadKeyKind[])
                [
                    NumberPadKeyKind.Clear,
                    NumberPadKeyKind.Digit4,
                    NumberPadKeyKind.Digit2,
                    NumberPadKeyKind.Max,
                ]
        )
            driver.Tap(Pads.Key(driver, key));

        await Assert.That(keys).DoesNotContain(NumberPadKeyKind.Negate);
        await Assert
            .That(owner.Reports)
            .IsEquivalentTo([0.0, -4.0, -42.0, -10.0], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Its_keys_build_on_a_keyboard_edit_a_lone_minus_typing_negative_and_a_minus_the_text_lost_dropped()
    {
        var owner = new FieldOwner<long> { Min = -1_000, Max = 1_000 };
        using var driver = owner.Render(
            0,
            static (ui, o) =>
                ui.MoneyInput(
                    value: o.Shown,
                    onValueChange: o.Set,
                    min: o.Min,
                    max: o.Max,
                    width: 200,
                    id: "field"
                ),
            Density.Touch
        );
        driver.Tap(driver.TextOf());

        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Digit5));
        driver.Press(Key.BackSpace);
        driver.Type(CultureInfo.CurrentCulture.NumberFormat.NegativeSign);
        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Digit3));
        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Clear));
        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Negate));
        driver.Press(Key.BackSpace);
        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Digit4));

        await Assert
            .That(owner.Reports)
            .IsEquivalentTo([5L, 0L, -3L, 0L, 4L], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Its_steps_stay_within_the_fields_own_range_as_the_keyboards_do()
    {
        var owner = new FieldOwner<double> { Min = 85, Max = 90 };
        using var driver = owner.Render(
            87.0,
            static (ui, o) =>
                ui.NumberInput(
                    value: o.Shown,
                    onValueChange: o.Set,
                    min: o.Min,
                    max: o.Max,
                    width: 200,
                    id: "field"
                ),
            Density.Touch
        );
        driver.Tap(driver.TextOf());

        for (var i = 0; i < 3; i++)
            driver.Tap(Pads.Key(driver, NumberPadKeyKind.Down));

        await Assert.That(owner.Reports).IsEquivalentTo([86.0, 85.0], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_number_field_shows_its_steps_a_money_field_its_scales_max_only_for_a_bound_of_its_own_and_the_sign_for_a_minimum_below_zero()
    {
        static List<NumberPadKeyKind> Keys(Action<Ui> field)
        {
            using var driver = UiDriver.Render(
                ui =>
                {
                    using (ui.Box(direction: Direction.Column, align: Align.Start))
                        field(ui);
                },
                density: Density.Touch
            );
            driver.Tap(Nodes.Find(driver.Get("field"), NodeKind.EditableText));
            return Pads.Shown(driver);
        }

        var number = Keys(static ui =>
            ui.NumberInput(value: 1, max: 5_000_000_000, width: 200, id: "field")
        );
        var unbounded = Keys(static ui => ui.NumberInput(value: 1, width: 200, id: "field"));
        var money = Keys(static ui => ui.MoneyInput(value: 1, width: 200, id: "field"));
        var signed = Keys(static ui => ui.NumberInput(value: 1, min: -5, width: 200, id: "field"));

        await Assert
            .That(number)
            .Contains(NumberPadKeyKind.Down)
            .And.Contains(NumberPadKeyKind.Up)
            .And.Contains(NumberPadKeyKind.Max)
            .And.DoesNotContain(NumberPadKeyKind.K)
            .And.DoesNotContain(NumberPadKeyKind.Negate);
        await Assert.That(unbounded).DoesNotContain(NumberPadKeyKind.Max);
        await Assert
            .That(money)
            .Contains(NumberPadKeyKind.K)
            .And.Contains(NumberPadKeyKind.M)
            .And.Contains(NumberPadKeyKind.B)
            .And.DoesNotContain(NumberPadKeyKind.Up)
            .And.DoesNotContain(NumberPadKeyKind.Max)
            .And.DoesNotContain(NumberPadKeyKind.Negate);
        await Assert.That(signed).Contains(NumberPadKeyKind.Negate);
    }

    [Test]
    public async Task A_money_fields_pad_scales_an_amount_to_its_bound_and_opens_right_of_the_field()
    {
        var owner = new FieldOwner<long> { Max = 10_000 };
        using var driver = owner.Render(
            0,
            static (ui, o) =>
                ui.MoneyInput(
                    value: o.Shown,
                    onValueChange: o.Set,
                    max: o.Max,
                    width: 200,
                    id: "field"
                ),
            Density.Touch
        );
        driver.Tap(driver.TextOf());
        var keyboard = driver.TextInput;

        driver.Tap(Pads.Key(driver, NumberPadKeyKind.Digit5));
        driver.Tap(Pads.Key(driver, NumberPadKeyKind.K));
        driver.Tap(Pads.Key(driver, NumberPadKeyKind.K));
        var field = driver.Get("field").ViewBounds;
        var pad = Nodes.Find(driver.Get<NumberPad>(), NodeKind.Box).ViewBounds;

        await Assert.That(keyboard).IsNull();
        await Assert.That(owner.Reports).IsEquivalentTo([5L, 5000L, 10_000L]);
        await Assert.That(driver.All<NumberPad>().Count).IsEqualTo(1);
        await Assert.That(pad.X).IsEqualTo(field.Right);
    }
}
