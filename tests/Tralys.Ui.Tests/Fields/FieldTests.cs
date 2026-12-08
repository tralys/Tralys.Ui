using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;
using Tralys.Ui.Theming;
using static Tralys.Ui.Tests.Paints;

namespace Tralys.Ui.Tests;

public sealed class FieldTests
{
    [Test]
    public async Task Fields_given_one_label_width_line_their_controls_up_and_one_without_a_label_starts_at_its_edge()
    {
        var blank = new ObservableText();
        using var driver = UiDriver.Render(ui =>
        {
            using (ui.Box(direction: Direction.Column, align: Align.Start, padding: 10, width: 320))
            {
                using (ui.Field(label: "A", labelWidth: 120))
                    ui.Input(text: blank, id: "short");
                using (ui.Field(label: "A much longer label", labelWidth: 120))
                    ui.Input(text: blank, id: "long");
                using (ui.Field())
                    ui.Input(text: blank, id: "bare");
            }
        });

        await Assert
            .That((driver.BoxOf("short").ViewBounds.X, driver.BoxOf("long").ViewBounds.X))
            .IsEqualTo((130f, 130f));
        await Assert.That(driver.BoxOf("bare").ViewBounds.X).IsEqualTo(10f);
    }

    [Test]
    public async Task A_field_marks_its_label_shows_an_info_icon_and_a_line_under_its_control_in_muted_or_danger_or_no_line_at_all()
    {
        var blank = new ObservableText();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Column, align: Align.Start, width: 320))
                {
                    using (
                        ui.Field(
                            label: "Name",
                            required: true,
                            infoTip: "Shown to all",
                            id: "tipped"
                        )
                    )
                        ui.Input(text: blank, id: "plain");
                    using (ui.Field(label: "Motto", description: "A hint", id: "hint"))
                        ui.Input(text: blank);
                    using (
                        ui.Field(
                            label: "Project",
                            description: "A hint",
                            error: "Taken",
                            id: "error"
                        )
                    )
                        ui.Input(text: blank);
                }
            },
            context: TestIcons.Use
        );
        var tipped = driver.Get("tipped");
        var label = driver.GetText("Name").ViewBounds;

        await Assert.That(driver.GetText("*").Inherit.Color).IsEqualTo(Dark(ColorToken.FgDanger));
        await Assert.That(Nodes.Glyph(tipped).ViewBounds.X).IsGreaterThan(label.Right);
        await Assert.That(tipped.Bounds.Height).IsEqualTo(driver.BoxOf("plain").Bounds.Height);
        await Assert
            .That((driver.GetText("A hint").Inherit.Color, driver.GetText("Taken").Inherit.Color))
            .IsEqualTo((Dark(ColorToken.FgMuted), Dark(ColorToken.FgDanger)));
        await Assert
            .That(driver.GetText("Taken").ViewBounds.Y)
            .IsGreaterThan(driver.Get("error").ViewBounds.Y + 20f);
    }

    [Test]
    public async Task A_pointer_resting_on_a_fields_label_shows_its_info_tip_or_its_tips_content()
    {
        var blank = new ObservableText();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (
                    ui.Box(direction: Direction.Column, align: Align.Start, padding: 60, gap: 80)
                )
                {
                    using (ui.Field(label: "Weekly commits", infoTip: "Counts every commit"))
                        ui.Input(text: blank);
                    using (
                        ui.Field(
                            label: "Attack",
                            infoTipContent: Slot.Of(static ui => ui.Text("Base 40 + gear 12"))
                        )
                    )
                        ui.Input(text: blank);
                }
            },
            context: TestIcons.Use
        );

        driver.Hover(driver.GetText("Weekly commits"), settle: false);
        driver.Frame(0.35f);
        var tip = OverlayProbes.ShownTip(driver);
        driver.Hover(driver.GetText("Attack"), settle: false);
        driver.Frame(0.35f);

        await Assert.That(tip).IsEqualTo("Counts every commit");
        await Assert.That(OverlayProbes.ShownTip(driver)).IsEqualTo("Base 40 + gear 12");
    }
}
