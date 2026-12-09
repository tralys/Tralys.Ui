using System.Globalization;
using Tralys.Ui.Components;

namespace Tralys.Ui.Tests;

public sealed class MoneyInputTests
{
    static string Grouped(long amount) => amount.ToString("N0", CultureInfo.CurrentCulture);

    [Test]
    public async Task A_pasted_grouped_amount_or_one_past_the_largest_settles_and_emptied_it_reads_as_zero_shown_empty()
    {
        var owner = new FieldOwner<long>();
        using var driver = owner.Render(
            0,
            static (ui, o) =>
                ui.MoneyInput(value: o.Shown, onValueChange: o.Set, width: 200, id: "field")
        );

        driver.Retype(Grouped(5678), Key.Tab, paste: true);
        driver.Retype("-9223372036854775808", Key.Tab);
        driver.Retype("", Key.Tab);
        var emptied = driver.Shown();
        owner.Value.Value = 9876543;
        driver.Settle();

        await Assert.That(owner.Reports).IsEquivalentTo([5678L, long.MaxValue, 0L]);
        await Assert.That(emptied).IsEqualTo("");
        await Assert.That(driver.Shown()).IsEqualTo(Grouped(9876543));
    }

    [Test]
    public async Task Each_edit_reports_the_amount_regrouped_as_typed_the_caret_kept_from_the_end_and_no_number_puts_it_back()
    {
        var owner = new FieldOwner<long>();
        using var driver = owner.Render(
            0,
            static (ui, o) =>
                ui.MoneyInput(value: o.Shown, onValueChange: o.Set, width: 200, id: "field")
        );
        driver.Focus(driver.TextOf());

        driver.Type("-1234");
        var unsigned = driver.Shown();
        driver.Type("x");
        var putBack = driver.Shown();
        driver.Press(Key.Home);
        driver.Press(Key.Right);
        driver.Type("9");
        var regrouped = (driver.Shown(), driver.Selection().Caret);
        driver.Press(Key.End);
        driver.Press(Key.BackSpace);

        await Assert.That(owner.Reports).IsEquivalentTo([1234L, 19234L, 1923L]);
        await Assert.That((unsigned, putBack)).IsEqualTo((Grouped(1234), Grouped(1234)));
        await Assert.That(regrouped).IsEqualTo((Grouped(19234), 2));
        await Assert.That(driver.Shown()).IsEqualTo(Grouped(1923));
    }

    [Test]
    public async Task It_asks_for_the_number_keyboard_and_settles_into_its_range_as_the_focus_leaves_or_on_enter()
    {
        var owner = new FieldOwner<long> { Min = 100, Max = 1000 };
        using var driver = owner.Render(
            500,
            static (ui, o) =>
                ui.MoneyInput(
                    value: o.Shown,
                    onValueChange: o.Set,
                    min: o.Min,
                    max: o.Max,
                    onSubmit: o.Submit,
                    width: 200,
                    id: "field"
                )
        );

        driver.Focus(driver.TextOf());
        var keyboard = driver.TextInput?.Kind;
        driver.Press(Key.A, ModifierKeys.Control);
        driver.Type("5000");
        driver.Tab();
        var left = driver.Shown();
        driver.Retype("5", Key.Enter);

        await Assert.That(keyboard).IsEqualTo(TextInputKind.Number);
        await Assert.That(left).IsEqualTo(Grouped(1000));
        await Assert.That(owner.Reports).IsEquivalentTo([5000L, 1000L, 5L, 100L]);
        await Assert.That(owner.Submits).IsEquivalentTo([100L]);
        await Assert.That(driver.Shown()).IsEqualTo("100");
    }

    [Test]
    public async Task With_a_minimum_below_zero_a_typed_minus_sign_stays_and_the_amount_reads_and_settles_negative()
    {
        var owner = new FieldOwner<long> { Min = -1000 };
        using var driver = owner.Render(
            0,
            static (ui, o) =>
                ui.MoneyInput(
                    value: o.Shown,
                    onValueChange: o.Set,
                    min: o.Min,
                    width: 200,
                    id: "field"
                )
        );
        driver.Focus(driver.TextOf());

        driver.Type("-");
        var sign = driver.Shown();
        driver.Type("1500");
        var typed = driver.Shown();
        driver.Tab();

        await Assert.That((sign, typed)).IsEqualTo(("-", Grouped(-1500)));
        await Assert.That(owner.Reports).IsEquivalentTo([-1500L, -1000L]);
        await Assert.That(driver.Shown()).IsEqualTo(Grouped(-1000));
    }
}
