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
        var drawn = driver.Draw().Commands;

        model.Count = 1;
        driver.Settle();
        var faulted = driver.Draw().Commands;

        await Assert
            .That(drawn.Any(static c => c.Path.Contains("Ticker", StringComparison.Ordinal)))
            .IsTrue();
        await Assert
            .That(faulted.Any(static c => c.Path.Contains("Ticker", StringComparison.Ordinal)))
            .IsFalse();
        await Assert
            .That(
                faulted.Count(static c =>
                    c.Path.EndsWith("Thrower[0]", StringComparison.Ordinal) && c.Name == "line"
                )
            )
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
            driver
                .Draw()
                .Commands.Where(static c => c.Path.EndsWith("Thrower[0]", StringComparison.Ordinal))
        );
}
#endif
