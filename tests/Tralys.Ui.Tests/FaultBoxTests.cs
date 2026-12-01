#if DEBUG
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class FaultBoxTests
{
    [Test]
    public async Task A_faulted_component_draws_an_error_box_over_its_space_instead_of_its_content()
    {
        var model = new Model();
        using var driver = UiDriver.Render(
            ui => ui.Thrower(model: model),
            onFault: static _ => { }
        );
        var drawn = driver.Draw().Lines;

        model.Count = 1;
        driver.Settle();
        var faulted = driver.Draw().Lines;

        await Assert.That(drawn.Any(l => l.Contains("Ticker", StringComparison.Ordinal))).IsTrue();
        await Assert
            .That(faulted.Any(l => l.Contains("Ticker", StringComparison.Ordinal)))
            .IsFalse();
        await Assert
            .That(faulted.Count(l => l.Contains("Thrower[0]: line", StringComparison.Ordinal)))
            .IsEqualTo(2);
    }

    [Test]
    public async Task A_faulted_components_error_box_takes_the_colour_of_a_theme_set_while_it_is_faulted()
    {
        var model = new Model();
        using var driver = UiDriver.Render(
            ui => ui.Thrower(model: model),
            onFault: static _ => { }
        );
        model.Count = 1;
        driver.Settle();
        var dark = BoxLines(driver);

        driver.View.Context.Theme = Themes.Light;
        driver.Settle();

        await Assert.That(BoxLines(driver)).IsNotEqualTo(dark);
    }

    static string BoxLines(UiDriver driver) =>
        string.Join(
            '\n',
            driver.Draw().Lines.Where(l => l.Contains("Thrower[0]: ", StringComparison.Ordinal))
        );
}
#endif
