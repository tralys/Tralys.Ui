using Tralys.Ui.Components;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Tests;

public sealed class CooldownTests
{
    [Test]
    public async Task A_cooldown_past_its_duration_shades_all_under_tabular_digits_and_one_without_a_duration_shades_nothing()
    {
        var model = new CooldownModel { Duration = 8f, Remaining = 20f };
        using var driver = Render(model, new Counter());
        var over = Shown(driver);
        var tabular = Nodes.Find(driver.Get("slot"), NodeKind.Text).Env.TabularDigits;
        model.Duration = 0f;
        driver.Rerender();

        await Assert.That((over, tabular)).IsEqualTo((("20", true), true));
        await Assert.That(Shown(driver)).IsEqualTo(("20", false));
    }

    [Test]
    public async Task A_click_on_a_cooling_slot_reaches_what_it_holds_beneath_the_shade_and_digits()
    {
        var clicks = new Counter();
        using var driver = Render(new CooldownModel { Duration = 8f, Remaining = 5f }, clicks);

        driver.Click(driver.Get("slot"));

        await Assert.That(clicks.Value).IsEqualTo(1);
    }

    static UiDriver Render(CooldownModel model, Counter clicks) =>
        UiDriver.Render(ui =>
        {
            using (
                ui.Cooldown(
                    duration: model.Duration,
                    remaining: model.Remaining,
                    width: 48,
                    height: 48,
                    id: "slot"
                )
            )
            using (
                ui.Box(
                    grow: 1,
                    background: Themes.Dark.Color(ColorToken.BgAccent),
                    onClick: Callback.Of(clicks, static c => c.Value++)
                )
            ) { }
        });

    static (string Digits, bool Shaded) Shown(UiDriver driver) =>
        (
            driver.Get("slot").All(static n => n.Kind == NodeKind.Text) is [var digits, ..]
                ? digits.Text.ToString()
                : "",
            driver
                .Draw()
                .Commands.Any(static c =>
                    c.Path.Contains("Shade[", StringComparison.Ordinal)
                    && c.Path.Contains("Canvas[", StringComparison.Ordinal)
                )
        );

    sealed class CooldownModel
    {
        public float Duration;
        public float Remaining;
    }
}
