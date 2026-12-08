using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class SwitchTests
{
    [Test]
    public async Task A_controlled_switch_reports_once_and_stays_unchecked()
    {
        var reports = new List<bool>();
        await UiDriver.Run(
            ui =>
                ui.Switch(
                    value: false,
                    onValueChange: Callback<bool>.Of(reports, static (r, v) => r.Add(v))
                ),
            static async driver =>
            {
                var before = driver.Draw();
                driver.Click(driver.Get<Switch>());
                driver.Unhover();
                await Assert.That(driver.Draw()).IsEqualTo(before);
            }
        );
        await Assert.That(reports).IsEquivalentTo([true]);
    }

    [Test]
    public async Task A_press_on_a_switchs_content_flips_it()
    {
        var reports = new List<bool>();
        using var driver = UiDriver.Render(ui =>
            ui.Switch(
                value: false,
                onValueChange: Callback<bool>.Of(reports, static (r, v) => r.Add(v)),
                content: Slot.Of(static ui => ui.Text("Wireframe"))
            )
        );

        driver.Click(driver.GetText("Wireframe"));

        await Assert.That(reports).IsEquivalentTo([true]);
    }

    [Test]
    public async Task A_disabled_switch_ignores_a_press()
    {
        var reports = new List<bool>();
        using var driver = UiDriver.Render(ui =>
            ui.Switch(
                disabled: true,
                onValueChange: Callback<bool>.Of(reports, static (r, v) => r.Add(v))
            )
        );

        driver.Click(driver.Get<Switch>());

        await Assert.That(reports).IsEmpty();
    }

    [Test]
    public async Task A_switch_shown_again_rests_where_its_value_puts_the_knob_and_one_flipped_while_shown_slides_it_over_a_fifth_slowing_down()
    {
        var choices = new Choices { Open = true };
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(collapsed: !choices.Open))
                ui.Switch(value: choices.On, id: "switch");
        });
        float Knob() => ToggleLooks.Knob(driver.Get("switch")).Bounds.X;
        var off = Knob();

        choices.Open = false;
        driver.Settle();
        choices.On = true;
        driver.Frame(1f);
        choices.Open = true;
        driver.Frame(0f);
        var shown = Knob();
        choices.On = false;
        driver.Frame(0f);
        driver.Frame(0.05f);
        var early = Knob();
        driver.Frame(0.05f);
        var halfway = Knob();
        driver.Frame(0.11f);

        await Assert.That(shown - off).IsEqualTo(22f);
        await Assert.That(early).IsGreaterThan(off).And.IsLessThan(shown);
        await Assert.That(halfway).IsLessThan(off + 11f);
        await Assert.That(Knob()).IsEqualTo(off);
    }

    [Test]
    public async Task A_skins_off_track_and_thumb_replace_the_switch_track_and_knob_and_its_on_track_shows_while_on()
    {
        var on = false;
        using var driver = UiDriver.Render(
            ui => ui.Switch(value: on, id: "switch"),
            context: c =>
                c.Skin = new Skin([
                    new(SkinPart.ToggleTrackOff, new SkinPartImage(Art, new Thickness(4))),
                    new(SkinPart.ToggleTrackOn, new SkinPartImage(Art, new Thickness(4))),
                    new(SkinPart.ToggleThumb, new SkinPartImage(Art, new Thickness(0))),
                ])
        );
        var root = driver.Get("switch");
        float OnArt() => Images(root)[1].Visual.Opacity ?? 1f;

        var offShown = OnArt();
        on = true;
        driver.Rerender();

        await Assert
            .That(driver.View.HitTest(root.ViewBounds.Centre())?.Kind)
            .IsNotEqualTo(NodeKind.Image);
        await Assert.That(Images(root).Count).IsEqualTo(3);
        await Assert.That(root.Any(static n => n.Layout.Border.Left > 0f)).IsFalse();
        await Assert.That(root.Any(static n => n.Visual.Background.IsVisible)).IsFalse();
        await Assert.That((offShown, OnArt())).IsEqualTo((0f, 1f));
    }

    static readonly TestTexture Art = new(40, 20);

    static IReadOnlyList<Node> Images(Node root) => root.All(static n => n.Kind == NodeKind.Image);
}
