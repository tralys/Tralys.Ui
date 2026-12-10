using Tralys.Ui.Components;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class SplitButtonTests
{
    static UiDriver Render(Reports reports, Callback onClick) =>
        UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
                {
                    ui.Button(text: "Before", id: "before");
                    ui.SplitButton(
                        text: "Sell",
                        onClick: onClick,
                        menu: MenuButtons.Rows,
                        onOpenChange: reports.OnOpenChange,
                        id: "split"
                    );
                    ui.Button(text: "After", id: "after");
                }
            },
            context: TestIcons.Use
        );

    static (Node Primary, Node Chevron) Parts(UiDriver driver)
    {
        var parts = driver.All<SplitButtonPart>();
        return (parts[0], parts[1]);
    }

    [Test]
    public async Task Its_primary_part_runs_the_primary_action_and_its_chevron_toggles_the_menu_against_the_whole_button()
    {
        var log = new Log();
        var reports = new Reports();
        using var driver = Render(reports, Callback.Of(log, static l => l.Add("click")));
        var split = driver.Get("split");
        var (primary, chevron) = Parts(driver);

        driver.Click(primary);
        var ran = (log.ToString(), driver.View.Layers.Length);
        driver.Click(chevron);
        var layer = driver.View.Layers[0].ViewBounds;
        var opened = (
            driver.View.Layers.Length,
            layer.X == split.ViewBounds.X,
            layer.Y >= split.ViewBounds.Bottom,
            MenuButtons.Chevron(split)
        );
        driver.Click(chevron);

        await Assert.That(ran).IsEqualTo(("click", 0));
        await Assert.That(opened).IsEqualTo((1, true, true, Transform.Scale(1f, -1f)));
        await Assert
            .That((driver.View.Layers.Length, MenuButtons.Chevron(split)))
            .IsEqualTo((0, default(Transform)));
        await Assert.That(reports.Opens).IsEquivalentTo([true, false]);
        await Assert.That(log.ToString()).IsEqualTo("click");
    }

    [Test]
    public async Task It_is_one_tab_stop_with_one_ring_whose_enter_and_space_run_the_primary_action_and_whose_down_opens_the_menu()
    {
        var log = new Log();
        var reports = new Reports();
        using var driver = Render(reports, Callback.Of(log, static l => l.Add("click")));
        var split = driver.Get("split");

        driver.Focus(driver.Get("before"));
        driver.Tab();
        var tabbed = (driver.Focused == split, ButtonLooks.HasRing(split));
        driver.Tab();
        var past = driver.Focused == driver.Get("after");
        driver.Tab(shift: true);
        driver.KeyDown(Key.Enter);
        driver.KeyUp(Key.Enter);
        driver.KeyDown(Key.Space);
        driver.KeyDown(Key.Space, repeat: true);
        driver.KeyUp(Key.Space);
        driver.Press(Key.Enter, ModifierKeys.Control);
        driver.Press(Key.Space, ModifierKeys.Shift);
        var keyed = log.ToString();
        driver.Press(Key.Down);
        var opened = (driver.View.Layers.Length, driver.Focused == Menus.Panel(driver));
        driver.Press(Key.Enter);

        await Assert.That((tabbed, past)).IsEqualTo(((true, true), true));
        await Assert.That(keyed).IsEqualTo("click click");
        await Assert.That(opened).IsEqualTo((1, true));
        await Assert.That(log.ToString()).IsEqualTo("click click");
        await Assert.That(reports.Opens).IsEquivalentTo([true]);
    }

    [Test]
    public async Task A_command_that_cant_run_dims_the_primary_part_and_runs_nothing_while_the_chevron_still_opens()
    {
        var log = new Log();
        var reports = new Reports();
        using var driver = Render(
            reports,
            new Command(
                Callback.Of(log, static l => l.Add("command")),
                Query<bool>.Of(static () => false)
            )
        );
        var split = driver.Get("split");
        var (primary, chevron) = Parts(driver);
        var primaryRoot = Nodes.Find(primary, NodeKind.Box);

        driver.Click(primary);
        driver.Focus(split);
        driver.Press(Key.Enter);
        driver.Click(chevron);

        await Assert
            .That(
                (
                    ButtonLooks.IsDisabled(primaryRoot),
                    primaryRoot.Visual.Opacity,
                    split.Visual.Opacity
                )
            )
            .IsEqualTo((true, (float?)0.5f, (float?)null));
        await Assert.That(log.ToString()).IsEqualTo("");
        await Assert.That(reports.Opens).IsEquivalentTo([true]);
    }

    [Test]
    public async Task Its_parts_leave_out_the_border_between_them_and_never_wear_the_skins_art()
    {
        using var driver = UiDriver.Render(
            ui => ui.SplitButton(text: "Sell", id: "split"),
            context: c =>
                c.Skin = new Skin([
                    new(
                        SkinPart.ButtonPrimary,
                        new SkinPartImage(new TestTexture(24, 24), new Thickness(8))
                    ),
                ])
        );
        var (primary, chevron) = Parts(driver);

        await Assert
            .That(
                (
                    Nodes.Find(primary, NodeKind.Box).Layout.Border,
                    Nodes.Find(chevron, NodeKind.Box).Layout.Border
                )
            )
            .IsEqualTo((new Thickness(1f, 1f, 0f, 1f), new Thickness(0f, 1f, 1f, 1f)));
        await Assert.That(ButtonLooks.Images(driver.Get("split"))).IsEqualTo(0);
    }
}
