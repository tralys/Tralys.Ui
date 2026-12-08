using System.Numerics;
using Tralys.Ui.Components;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Tests;

public sealed class MenuButtonTests
{
    [Test]
    public async Task A_menu_button_is_one_stop_that_opens_on_a_click_or_down_focusing_its_menu_and_closes_for_good_on_a_press_on_it()
    {
        var reports = new Reports();
        using var driver = UiDriver.Render(
            ui =>
            {
                using (ui.Box(direction: Direction.Column, align: Align.Start, gap: 8))
                {
                    ui.Button(text: "Before", id: "before");
                    ui.MenuButton(
                        text: "Actions",
                        chevron: true,
                        menu: MenuButtons.Rows,
                        onOpenChange: reports.OnOpenChange,
                        id: "menu"
                    );
                    ui.Button(text: "After", id: "after");
                }
            },
            context: TestIcons.Use
        );
        var menu = driver.Get("menu");
        driver.Tab();
        driver.Tab();
        var tabbed = driver.Focused == menu;
        driver.Tab();
        var tabbedPast = driver.Focused == driver.Get("after");

        driver.Click(menu);
        var clicked = (
            driver.View.Layers.Length,
            driver.Focused == Menus.Panel(driver),
            MenuButtons.Chevron(menu),
            driver.View.Layers[0].ViewBounds.X == menu.ViewBounds.X,
            driver.View.Layers[0].ViewBounds.Y >= menu.ViewBounds.Bottom
        );
        driver.Click(menu);
        var pressedShut = (
            driver.View.Layers.Length,
            driver.Focused == menu,
            MenuButtons.Chevron(menu)
        );
        driver.Press(Key.Down);
        var downed = (driver.View.Layers.Length, driver.Focused == Menus.Panel(driver));
        driver.Press(Key.Escape);
        var escaped = (driver.View.Layers.Length, driver.Focused == menu);
        driver.Press(Key.Down, ModifierKeys.Control);
        var controlDown = driver.View.Layers.Length;
        driver.Click(menu);
        driver.Click(new Vector2(700f, 500f));

        await Assert.That((tabbed, tabbedPast)).IsEqualTo((true, true));
        await Assert.That(clicked).IsEqualTo((1, true, Transform.Scale(1f, -1f), true, true));
        await Assert.That(pressedShut).IsEqualTo((0, true, default(Transform)));
        await Assert.That(downed).IsEqualTo((1, true));
        await Assert.That(escaped).IsEqualTo((0, true));
        await Assert.That(controlDown).IsEqualTo(0);
        await Assert.That(driver.View.Layers.Length).IsEqualTo(0);
        await Assert.That(reports.Opens).IsEquivalentTo([true, false, true, false, true, false]);
    }

    [Test]
    public async Task A_controlled_menu_button_reports_a_click_and_shows_its_menu_only_while_open_is_true()
    {
        var reports = new Reports();
        var open = false;
        using var driver = UiDriver.Render(ui =>
            ui.MenuButton(
                text: "Actions",
                open: open,
                menu: MenuButtons.Rows,
                onOpenChange: reports.OnOpenChange,
                id: "menu"
            )
        );

        driver.Click(driver.Get("menu"));
        var refused = driver.View.Layers.Length;
        open = true;
        driver.Rerender();

        await Assert.That(reports.Opens).IsEquivalentTo([true]);
        await Assert.That((refused, driver.View.Layers.Length)).IsEqualTo((0, 1));
    }

    [Test]
    public async Task Keys_and_presses_inside_the_menu_never_click_or_close_its_menu_button()
    {
        var reports = new Reports();
        var pins = new Counter();
        var menu = Slot.Of(
            pins,
            static (ui, pins) =>
            {
                ui.Button(
                    text: "Pin",
                    onClick: Callback.Of(pins, static p => p.Value++),
                    id: "pin"
                );
                using (ui.Box(width: 80, height: 24, focusable: true, id: "row")) { }
            }
        );
        using var driver = UiDriver.Render(ui =>
            ui.MenuButton(
                text: "Person",
                menu: menu,
                onOpenChange: reports.OnOpenChange,
                id: "person"
            )
        );

        driver.Click(driver.Get("person"));
        driver.Click(driver.Get("row"));
        driver.Press(Key.Enter);
        driver.Press(Key.Down);
        driver.Click(driver.Get("pin"));

        await Assert.That(pins.Value).IsEqualTo(1);
        await Assert.That(reports.Opens).IsEquivalentTo([true]);
        await Assert.That(driver.View.Layers.Length).IsEqualTo(1);
    }
}
